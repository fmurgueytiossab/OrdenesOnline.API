using OrdenesOnline.Domain.DTO;
using OrdenesOnline.Domain.entities;
using OrdenesOnline.Domain.interfaces;

namespace OrdenesOnline.Application.Services;

public sealed class SaldoClienteBvlService(
    IRepresentanteClientScopeRepository cartera, ISaldoClienteBvlRepository saldos, TimeProvider clock)
{
    public async Task<SaldoClienteBvlDTO> ConsultarAsync(int representanteId, string cosabcli, string moneda, CancellationToken ct)
    {
        var monedaIso = moneda.Trim().ToUpperInvariant();
        if (monedaIso is not ("PEN" or "USD"))
            throw new RepresentantesBusinessException("Indique PEN o USD como moneda.", 400);

        var resultado = await ConsultarSaldosAsync(representanteId, cosabcli, ct);
        return new(monedaIso, monedaIso == "PEN" ? resultado.Soles : resultado.Dolares, resultado.FechaCorte);
    }

    public async Task<SaldosClienteBvlDTO> ConsultarSaldosAsync(int representanteId, string cosabcli, CancellationToken ct)
    {
        var codigo = await AutorizarClienteAsync(representanteId, cosabcli, ct);
        return await saldos.ConsultarSaldosAsync(codigo, FechaLima(), ct)
            ?? throw new RepresentantesBusinessException("El saldo de la cuenta no está disponible.", 503);
    }

    public async Task<TenenciaClienteBvlDTO> ConsultarTenenciaAsync(int representanteId, string cosabcli,
        string instrumento, CancellationToken ct)
    {
        var ticker = instrumento.Trim().ToUpperInvariant();
        if (ticker.Length is < 1 or > 15)
            throw new RepresentantesBusinessException("Indique un instrumento válido.", 400);
        var codigo = await AutorizarClienteAsync(representanteId, cosabcli, ct);
        var fecha = FechaLima();
        var tenencia = await saldos.ConsultarTenenciaAsync(codigo, ticker, fecha, ct)
            ?? throw new RepresentantesBusinessException("El instrumento no está disponible en BVL o su ticker es ambiguo.", 404);
        return new(ticker, tenencia.EsBono, tenencia.TenenciaBase + tenencia.ComprasPendientes - tenencia.VentasPendientes, fecha);
    }

    private async Task<string> AutorizarClienteAsync(int representanteId, string cosabcli, CancellationToken ct)
    {
        var codigo = cosabcli.Trim();
        if (codigo.Length is < 1 or > 6)
            throw new RepresentantesBusinessException("El código de cliente no es válido.", 400);

        var scope = await cartera.GetAsync(representanteId, ct);
        if (!scope.RepresentanteExiste)
            throw new RepresentantesBusinessException("El usuario autenticado ya no está activo.", 401);
        if (!scope.Cosabcli.Contains(codigo, StringComparer.OrdinalIgnoreCase))
            throw new RepresentantesBusinessException("El cliente no está disponible dentro de su cartera.", 404);

        return codigo;
    }

    private DateOnly FechaLima() => DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(PropuestaTrackingDay.PeruOffset).DateTime);
}
