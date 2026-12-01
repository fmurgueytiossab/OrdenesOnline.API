using OrdenesOnline.Domain.DTO;
using OrdenesOnline.Domain.entities;
using OrdenesOnline.Domain.interfaces;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

namespace OrdenesOnline.Application.Services;

public sealed class PropuestaClienteService
{
    private readonly IPropuestaRepository _propuestaRepository;
    private readonly IRepresentanteRepository _representanteRepository;
    private readonly IRepresentanteClientScopeRepository _clientScopeRepository;
    private readonly IDocuSignPropuestas _docuSign;
    private readonly IPropuestaDocuSignRepository _docuSignRepository;
    private readonly ActionTokenService _actionTokenService;
    private readonly MarketHoursService _marketHours;
    private readonly IRepresentantesConfiguracionRepository _configuration;
    private readonly ValorService _valores;
    private readonly IPropuestaResponsablesService? _responsables;
    private readonly IPropuestaSolicitudRepository? _solicitudes;

    public PropuestaClienteService(
        IPropuestaRepository propuestaRepository,
        IRepresentanteRepository representanteRepository,
        IRepresentanteClientScopeRepository clientScopeRepository,
        IDocuSignPropuestas docuSign,
        IPropuestaDocuSignRepository docuSignRepository,
        ActionTokenService actionTokenService,
        MarketHoursService marketHours,
        IRepresentantesConfiguracionRepository configuration,
        ValorService valores,
        IPropuestaResponsablesService? responsables = null,
        IPropuestaSolicitudRepository? solicitudes = null)
    {
        _propuestaRepository = propuestaRepository;
        _representanteRepository = representanteRepository;
        _clientScopeRepository = clientScopeRepository;
        _docuSign = docuSign;
        _docuSignRepository = docuSignRepository;
        _actionTokenService = actionTokenService;
        _marketHours = marketHours;
        _configuration = configuration;
        _valores = valores;
        _responsables = responsables;
        _solicitudes = solicitudes;
    }

    public async Task<CreatePropuestaClienteResult> Create(
        int representanteId,
        PropuestaClienteCreateRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!PropuestaClienteCreateRequest.TryGetCanonicalMarket(request.Mercado, out var mercado))
        {
            return new CreatePropuestaClienteResult(CreatePropuestaClienteStatus.InvalidMarket);
        }

        var representante = await _representanteRepository.GetByIdAsync(
            representanteId,
            cancellationToken);

        if (representante is null)
        {
            return new CreatePropuestaClienteResult(CreatePropuestaClienteStatus.RepresentanteNotFound);
        }

        var clientScope = await _clientScopeRepository.GetAsync(
            representanteId,
            cancellationToken);
        if (!clientScope.RepresentanteExiste)
        {
            return new CreatePropuestaClienteResult(CreatePropuestaClienteStatus.RepresentanteNotFound);
        }

        // Antes de revalidar vigencia/reglas: una propuesta aceptada no se vuelve a crear
        // aunque entre los intentos haya cambiado el horario o la revision de configuracion.
        var huella = Fingerprint(request, mercado);
        if (request.SolicitudId.HasValue)
        {
            if (request.SolicitudId == Guid.Empty) return new(CreatePropuestaClienteStatus.SolicitudConflict);
            if (_solicitudes is null) throw new InvalidOperationException("Repositorio de solicitudes no configurado.");
            var existing = await _solicitudes.FindAsync(representanteId, request.SolicitudId.Value, cancellationToken);
            if (existing is not null) return Replay(existing, huella);
        }

        if (!CarteraPolicy.Resolve(await _configuration.ReadAsync(cancellationToken),representanteId).TieneGrupoActivo)
            return new(CreatePropuestaClienteStatus.CosabcliForbidden,Advertencia:CarteraPolicy.GrupoRequerido);

        if (!clientScope.Cosabcli.Contains(request.Cosabcli.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            return new CreatePropuestaClienteResult(CreatePropuestaClienteStatus.CosabcliForbidden);
        }

        var hours = _marketHours.Get();
        if (!clientScope.PuedeCrear(request.Cosabcli))
            return new(CreatePropuestaClienteStatus.CosabcliForbidden);
        if (!_marketHours.TryResolveValidity(mercado, request.Vigencia, hours, out var validity))
            return new(CreatePropuestaClienteStatus.InvalidValidity);
        request.Vigencia = validity;

        await _valores.ValidarMonedaCompraPorMontoAsync(
            request.Tipo, request.Cantidad, request.Monto, request.Instrumento, request.Moneda, cancellationToken);

        DocuSignPreparacion preparation;
        try { preparation = await _docuSign.PrepareAsync(request.Cosabcli, cancellationToken); }
        catch (DocuSignContactException ex)
        {
            return new(CreatePropuestaClienteStatus.InvalidSigners, Advertencia: ex.Message);
        }

        var propuesta = new Propuesta
        {
            NombreOperador = representante.Nombre,
            CorreoCorporativo = representante.CorreoCorporativo,
            Cosabcli = request.Cosabcli.Trim(),
            Tipo = request.Tipo,
            Cantidad = request.Cantidad,
            Instrumento = request.Instrumento,
            TipoOrden = request.TipoOrden,
            Precio = request.Precio,
            Monto = request.Monto,
            Vigencia = request.Vigencia,
            Mercado = mercado,
            Estado = PropuestaEstados.Pendiente,
            CreadoPorRepresentanteId = representanteId,
            SolicitudId = request.SolicitudId,
            SolicitudHuella = request.SolicitudId.HasValue ? huella : null
        };

        try
        {
            if (_responsables?.Enabled == true)
                await _responsables.SaveAsync(representanteId, propuesta, new(request.TitularRepresentanteId,
                    request.ResponsableOrdenRepresentanteId, request.ResponsableOperacionRepresentanteId,
                    request.ModalidadReferencia, request.RevisionResponsables), cancellationToken);
            else
            {
                if (request.TitularRepresentanteId.HasValue || request.ResponsableOrdenRepresentanteId.HasValue
                    || request.ResponsableOperacionRepresentanteId.HasValue || request.ModalidadReferencia is not null)
                    throw new RepresentantesBusinessException("Los nuevos responsables aun no estan activados.");
                await _configuration.TransactionAsync(false,async token=>
                {
                    if(!CarteraPolicy.Resolve(await _configuration.ReadAsync(token),representanteId).TieneGrupoActivo)
                        throw new RepresentantesBusinessException(CarteraPolicy.GrupoRequerido,403);
                    await _propuestaRepository.AddAsync(propuesta, token);
                    return true;
                },cancellationToken);
            }
        }
        catch (PropuestaSolicitudDuplicadaException) when (request.SolicitudId.HasValue && _solicitudes is not null)
        {
            // El indice unico tambien arbitra solicitudes simultaneas en procesos distintos.
            // SaveAsync ya revirtio su transaccion; solo el ganador puede enviar a DocuSign.
            var existing = await _solicitudes.FindAsync(representanteId, request.SolicitudId.Value, cancellationToken);
            if (existing is null) throw;
            return Replay(existing, huella);
        }

        var envio = await _docuSign.SendAsync(propuesta, request, preparation, cancellationToken);
        return new(CreatePropuestaClienteStatus.Created, propuesta.PropuestaId,
            EnvelopeId: envio.EnvelopeId, DocuSignEnviado: envio.Enviado, Advertencia: envio.Advertencia);
    }

    private static CreatePropuestaClienteResult Replay(PropuestaSolicitud proposal, string huella) =>
        !string.Equals(proposal.Huella, huella, StringComparison.Ordinal)
            ? new(CreatePropuestaClienteStatus.SolicitudConflict)
            : new(CreatePropuestaClienteStatus.Created, proposal.PropuestaId,
                EnvelopeId: proposal.EnvelopeId, DocuSignEnviado: proposal.EnvioConfirmado, Reutilizada: true,
                Advertencia: proposal.EnvioConfirmado ? null
                    : "La propuesta ya esta registrada. El envio para firma aun no esta confirmado. Revise Mis ordenes; no cree otra propuesta para repetir este envio.");

    private static string Fingerprint(PropuestaClienteCreateRequest request, string mercado) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new {
            Cosabcli = request.Cosabcli.Trim(), request.Tipo, request.TipoOrden, request.Cantidad,
            request.Instrumento, Precio = request.Precio?.ToString("G29", CultureInfo.InvariantCulture),
            Monto = request.Monto?.ToString("G29", CultureInfo.InvariantCulture), Mercado = mercado,
            request.Moneda, request.Vigencia, request.TitularRepresentanteId,
            request.ResponsableOrdenRepresentanteId, request.ResponsableOperacionRepresentanteId,
            request.ModalidadReferencia
            // RevisionResponsables es una precondicion mutable, no una nueva orden.
        })));

    public async Task<PropuestaClienteReviewResult> GetReview(
        string rawToken,
        CancellationToken cancellationToken = default)
    {
        var token = await _actionTokenService.ValidateAsync(
            rawToken,
            ActionTokenService.ProposalReviewType,
            cancellationToken);

        if (token?.PropuestaId is not int propuestaId)
        {
            return new PropuestaClienteReviewResult(PropuestaClienteReviewStatus.InvalidToken);
        }

        if (await _docuSignRepository.HasAsync(propuestaId, cancellationToken))
            return new(PropuestaClienteReviewStatus.InvalidToken);

        var propuesta = await _propuestaRepository.GetByIdAsync(propuestaId, cancellationToken);
        return propuesta is null
            ? new PropuestaClienteReviewResult(PropuestaClienteReviewStatus.InvalidToken)
            : new PropuestaClienteReviewResult(PropuestaClienteReviewStatus.Valid, propuesta);
    }

    public async Task<PropuestaClienteDecisionResult> Decide(
        string rawToken,
        string requestedStatus,
        CancellationToken cancellationToken = default)
    {
        var estado = GetDecisionStatus(requestedStatus);
        if (estado is null)
        {
            return new PropuestaClienteDecisionResult(PropuestaClienteDecisionStatus.InvalidDecision);
        }

        var token = await _actionTokenService.ValidateAsync(
            rawToken,
            ActionTokenService.ProposalReviewType,
            cancellationToken);

        if (token?.PropuestaId is not int propuestaId)
        {
            return new PropuestaClienteDecisionResult(PropuestaClienteDecisionStatus.InvalidToken);
        }

        if (await _docuSignRepository.HasAsync(propuestaId, cancellationToken))
            return new(PropuestaClienteDecisionStatus.InvalidToken);

        var propuesta = await _propuestaRepository.GetByIdAsync(propuestaId, cancellationToken);
        if (propuesta is null)
        {
            return new PropuestaClienteDecisionResult(PropuestaClienteDecisionStatus.InvalidToken);
        }

        if (!string.Equals(
                propuesta.Estado,
                PropuestaEstados.Pendiente,
                StringComparison.OrdinalIgnoreCase))
        {
            return new PropuestaClienteDecisionResult(
                PropuestaClienteDecisionStatus.AlreadyDecided,
                propuesta.PropuestaId,
                propuesta.Estado);
        }

        var updated = await _actionTokenService.TryApplyProposalDecisionAsync(
            token.TokenId,
            propuestaId,
            estado,
            cancellationToken);

        return updated
            ? new PropuestaClienteDecisionResult(
                PropuestaClienteDecisionStatus.Updated,
                propuestaId,
                estado)
            : new PropuestaClienteDecisionResult(PropuestaClienteDecisionStatus.InvalidToken);
    }

    private static string? GetDecisionStatus(string requestedStatus)
    {
        if (string.Equals(requestedStatus?.Trim(), PropuestaEstados.Aceptado, StringComparison.OrdinalIgnoreCase))
        {
            return PropuestaEstados.Aceptado;
        }

        return string.Equals(requestedStatus?.Trim(), PropuestaEstados.Cancelado, StringComparison.OrdinalIgnoreCase)
            ? PropuestaEstados.Cancelado
            : null;
    }
}

public enum CreatePropuestaClienteStatus
{
    InvalidSigners,
    InvalidValidity,
    Created,
    RepresentanteNotFound,
    CosabcliForbidden,
    InvalidMarket,
    SolicitudConflict
}

public sealed record CreatePropuestaClienteResult(
    CreatePropuestaClienteStatus Status,
    int? PropuestaId = null,
    bool EmailDelivered = false,
    Guid? EnvelopeId = null,
    bool DocuSignEnviado = false,
    string? Advertencia = null,
    bool Reutilizada = false);

public enum PropuestaClienteReviewStatus
{
    Valid,
    InvalidToken
}

public sealed record PropuestaClienteReviewResult(
    PropuestaClienteReviewStatus Status,
    Propuesta? Propuesta = null);

public enum PropuestaClienteDecisionStatus
{
    Updated,
    InvalidToken,
    InvalidDecision,
    AlreadyDecided
}

public sealed record PropuestaClienteDecisionResult(
    PropuestaClienteDecisionStatus Status,
    int? PropuestaId = null,
    string? Estado = null);
