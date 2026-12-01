using OrdenesOnline.Domain.DTO;
using OrdenesOnline.Domain.entities;
using OrdenesOnline.Domain.interfaces;

namespace OrdenesOnline.Application.Services;

public sealed class PropuestaSeguimientoService
{
    public const int DefaultPageSize = 20;
    public const int MaximumPageSize = 100;
    private readonly IPropuestaSeguimientoRepository _repository;
    private readonly ValorService? _valores;

    public PropuestaSeguimientoService(IPropuestaSeguimientoRepository repository, ValorService? valores = null)
    {
        _repository = repository;
        _valores = valores;
    }

    public async Task<PropuestaSeguimientoResult> Get(
        int representanteId, int page, int pageSize, CancellationToken cancellationToken = default,
        DateOnly? desde = null, DateOnly? hasta = null)
    {
        if (page < 1 || pageSize < 1 || pageSize > MaximumPageSize)
            return new(PropuestaSeguimientoStatus.InvalidPagination);

        var hoy = DateOnly.FromDateTime(PropuestaTrackingDay.ToPeru(DateTime.UtcNow));
        var fechaInicial = desde ?? hasta ?? hoy;
        var fechaFinal = hasta ?? fechaInicial;
        // Fecha_Registro usa datetime de SQL Server. El extremo superior es el inicio del día siguiente.
        if (fechaInicial < new DateOnly(1753, 1, 1) || fechaFinal < fechaInicial || fechaFinal == DateOnly.MaxValue)
            return new(PropuestaSeguimientoStatus.InvalidDates);

        var (start, end) = PropuestaTrackingDay.GetUtcRange(fechaInicial, fechaFinal);
        var snapshot = await _repository.GetAsync(representanteId, start, end, cancellationToken);
        if (!snapshot.RepresentanteExiste)
            return new(PropuestaSeguimientoStatus.RepresentanteNotFound);

        var proposals = snapshot.Propuestas
            .Where(p => p.FechaRegistro >= start && p.FechaRegistro < end)
            .OrderBy(p => GetStatusPriority(GetStatus(p.Estado, snapshot.Firmas?.GetValueOrDefault(p.PropuestaId))))
            .ThenByDescending(p => p.FechaRegistro)
            .ThenByDescending(p => p.PropuestaId)
            .ToList();
        var offset = (int)Math.Min((long)(page - 1) * pageSize, proposals.Count);
        var visible = proposals.Skip(offset).Take(pageSize).ToList();
        var monedas = _valores is null ? null : await _valores.MonedasPorTickerAsync(
            visible.Where(p => p.Cantidad == 0 && p.Monto is > 0).Select(p => p.Instrumento), cancellationToken);
        var items = visible.Select(p =>
        {
            var local = PropuestaTrackingDay.ToPeru(p.FechaRegistro);
            var firma = snapshot.Firmas?.GetValueOrDefault(p.PropuestaId);
            var estado = GetStatus(p.Estado, firma);
            var cancelada = estado == "CANCELADO";
            var esPropuestaHistorica = p.CreadoPorRepresentanteId is null && p.TitularRepresentanteId is null
                && p.ResponsableOrdenRepresentanteId is null && p.ResponsableOperacionRepresentanteId is null;
            var nombreCreador = esPropuestaHistorica ? p.NombreOperador
                : p.CreadoPorRepresentanteId is int creatorId ? snapshot.NombresRepresentantes?.GetValueOrDefault(creatorId) : null;
            return new PropuestaSeguimientoItem(
                p.PropuestaId, p.Cosabcli.Trim(), DateOnly.FromDateTime(local),
                TimeOnly.FromDateTime(local), string.Empty, p.Instrumento.Trim(),
                p.Tipo.Trim().ToUpperInvariant() is "V" or "VENTA" ? "V" : "C",
                p.Cantidad, 0m, cancelada ? p.Cantidad : 0m, cancelada ? 0m : p.Cantidad,
                p.Precio, estado, GetChannel(p.Mercado),
                p.ResponsableOperacionRepresentanteId==representanteId && PropuestaIngresoPolicy.Lista(p,firma),
                p.CreadoPorRepresentanteId,p.TitularRepresentanteId,p.ResponsableOrdenRepresentanteId,
                p.ResponsableOperacionRepresentanteId,p.NombreOperador,
                p.ResponsableOperacionRepresentanteId is int executorId ? snapshot.NombresRepresentantes?.GetValueOrDefault(executorId) : null,
                p.ModalidadReferencia,p.TipoRenta,p.IngresadoPorRepresentanteId,
                p.IngresadoPorRepresentanteId is int enteredBy ? snapshot.NombresRepresentantes?.GetValueOrDefault(enteredBy) : null,
                p.FechaIngresoUtc.HasValue?DateTime.SpecifyKind(p.FechaIngresoUtc.Value,DateTimeKind.Utc):null,
                PuedeCancelar: true, NombreCreador: nombreCreador,
                NombreCanceladoPor: cancelada && p.CanceladoPorRepresentanteId is int canceledBy
                    ? snapshot.NombresRepresentantes?.GetValueOrDefault(canceledBy) : null,
                Monto: p.Cantidad == 0 && p.Monto is > 0 ? p.Monto : null,
                Moneda: p.Cantidad == 0 && p.Monto is > 0 ? monedas?.GetValueOrDefault(p.Instrumento.Trim()) : null);
        }).ToList();

        return new(PropuestaSeguimientoStatus.Success,
            new PropuestaSeguimientoPage(items, page, pageSize, proposals.Count, DateTimeOffset.UtcNow));
    }

    public Task<MarcarPropuestaIngresadaStatus> MarkEntered(
        int representanteId, int propuestaId, CancellationToken cancellationToken = default) =>
        _repository.MarkEnteredAsync(representanteId, propuestaId, cancellationToken);

    private static string GetStatus(string? status, PropuestaFirmaSeguimiento? firma)
    {
        if (status == PropuestaEstados.Ingresado) return "INGRESADO";
        if (status == PropuestaEstados.Cancelado || firma?.EstadoSobre is "declined" or "voided") return "CANCELADO";
        if (status == PropuestaEstados.Aceptado)
            return firma?.Completa == true ? "FIRMADO" : "PENDIENTE";
        if (firma?.EstadoSobre is "sent" or "delivered" or "signed") return "ENVIADO";
        return status == PropuestaEstados.Pendiente ? "PENDIENTE" : "DESCONOCIDO";
    }

    private static int GetStatusPriority(string status) => status switch
    {
        "ENVIADO" => 0,
        "FIRMADO" => 1,
        "CANCELADO" => 2,
        "INGRESADO" => 4,
        _ => 3
    };

    private static string GetChannel(string market) => market.Trim().ToUpperInvariant() switch
    {
        "01" or "BVL" or "LOCAL" => "BVL",
        "98" or "CANACCORD" or "CANACCORD RENTA4" => "CANACCORD",
        "16" or "EUROCLEAR" => "EUROCLEAR",
        _ => market.Trim().ToUpperInvariant()
    };
}

public enum PropuestaSeguimientoStatus { Success, InvalidPagination, RepresentanteNotFound, InvalidDates }
public sealed record PropuestaSeguimientoResult(
    PropuestaSeguimientoStatus Status, PropuestaSeguimientoPage? Page = null);
