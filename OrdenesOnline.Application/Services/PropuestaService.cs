using Microsoft.Extensions.Logging;
using OrdenesOnline.Domain.DTO;
using OrdenesOnline.Domain.entities;
using OrdenesOnline.Domain.interfaces;

namespace OrdenesOnline.Application.Services;

public sealed class PropuestaService
{
    private readonly IPropuestaRepository _propuestaRepository;
    private readonly IRepresentanteRepository _representanteRepository;
    private readonly ZapierService _zapierService;
    private readonly ILogger<PropuestaService> _logger;
    private readonly MarketHoursService _marketHours;
    private readonly IRepresentantesConfiguracionRepository _configuration;
    private readonly ValorService _valores;

    public PropuestaService(
        IPropuestaRepository propuestaRepository,
        IRepresentanteRepository representanteRepository,
        ZapierService zapierService,
        ILogger<PropuestaService> logger,
        MarketHoursService marketHours,
        IRepresentantesConfiguracionRepository configuration,
        ValorService valores)
    {
        _propuestaRepository = propuestaRepository;
        _representanteRepository = representanteRepository;
        _zapierService = zapierService;
        _logger = logger;
        _marketHours = marketHours;
        _configuration = configuration;
        _valores = valores;
    }

    public async Task<CreatePropuestaResult> Create(
        int representanteId,
        PropuestaCreateRequest request,
        CancellationToken cancellationToken = default)
    {
        var representante = await _representanteRepository.GetByIdAsync(representanteId, cancellationToken);

        if (representante is null)
        {
            return new CreatePropuestaResult(CreatePropuestaStatus.RepresentanteNotFound);
        }

        var hours = _marketHours.Get();
        if (_marketHours.AppliesTo(request.Mercado) && !hours.IsOpen)
            return new(CreatePropuestaStatus.MarketClosed, Message: _marketHours.ClosedMessage(hours));
        if (!_marketHours.TryResolveValidity(request.Mercado, request.Vigencia, hours, out var validity))
            return new(CreatePropuestaStatus.InvalidValidity, Message: "El horario o la vigencia cambió. Revisa la fecha y vuelve a enviar la orden.");

        await _valores.ValidarMonedaCompraPorMontoAsync(
            request.Tipo, request.Cantidad, request.Monto, request.Instrumento, request.Moneda, cancellationToken);
        var propuesta = new Propuesta
        {
            NombreOperador = representante.Nombre,
            CreadoPorRepresentanteId = representanteId,
            CorreoCorporativo = representante.CorreoCorporativo,
            Cosabcli = request.Cosabcli,
            Tipo = request.Tipo,
            Cantidad = request.Cantidad,
            Instrumento = request.Instrumento,
            TipoOrden = request.TipoOrden,
            Precio = request.Precio,
            Monto = request.Monto,
            Vigencia = validity,
            Mercado = request.Mercado,
            Estado = PropuestaEstados.Pendiente
        };

        var permitted=await _configuration.TransactionAsync(false,async token=>
        {
            if(!CarteraPolicy.Resolve(await _configuration.ReadAsync(token),representanteId).TieneGrupoActivo)return false;
            await _propuestaRepository.AddAsync(propuesta,token);
            return true;
        },cancellationToken);
        if(!permitted)return new(CreatePropuestaStatus.Forbidden,Message:CarteraPolicy.GrupoRequerido);

        var notificationDelivered = true;
        try
        {
            await _zapierService.EnviarPropuestaCreada(
                propuesta,
                representante.Dni,
                request.Moneda,
                cancellationToken);
        }
        catch (Exception exception) when (
            exception is ZapierConfigurationException ||
            exception is HttpRequestException ||
            exception is TimeoutException ||
            exception is TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            notificationDelivered = false;
            _logger.LogError(
                exception,
                "La propuesta {PropuestaId} fue guardada, pero no se pudo notificar a Zapier.",
                propuesta.PropuestaId);
        }

        return new CreatePropuestaResult(
            CreatePropuestaStatus.Created,
            propuesta.PropuestaId,
            notificationDelivered);
    }
}

public enum CreatePropuestaStatus
{
    Created,
    RepresentanteNotFound,
    MarketClosed,
    InvalidValidity,
    Forbidden
}

public sealed record CreatePropuestaResult(
    CreatePropuestaStatus Status,
    int? PropuestaId = null,
    bool NotificationDelivered = false,
    string? Message = null);
