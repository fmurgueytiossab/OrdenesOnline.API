using System.IdentityModel.Tokens.Jwt;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using OrdenesOnline.Application.Services;
using OrdenesOnline.Domain.DTO;
using OrdenesOnline.Domain.entities;

namespace OrdenesOnline_API.Features.Propuestas;

[ApiController]
[Authorize]
[Route("api/PropuestaCliente")]
public sealed class PropuestaClienteController : ControllerBase
{
    private readonly PropuestaClienteService _service;
    private readonly PropuestaSeguimientoService _seguimientoService;

    public PropuestaClienteController(
        PropuestaClienteService service,
        PropuestaSeguimientoService seguimientoService)
    {
        _service = service;
        _seguimientoService = seguimientoService;
    }

    [HttpGet("seguimiento")]
    [ProducesResponseType<PropuestaSeguimientoPage>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<PropuestaSeguimientoPage>> GetTracking(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = PropuestaSeguimientoService.DefaultPageSize,
        CancellationToken cancellationToken = default,
        [FromQuery] DateOnly? desde = null,
        [FromQuery] DateOnly? hasta = null)
    {
        var subject = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        if (!int.TryParse(subject, out var representanteId))
        {
            return Problem(
                title: "La identidad autenticada no contiene un usuario válido.",
                statusCode: StatusCodes.Status401Unauthorized);
        }

        var result = await _seguimientoService.Get(
            representanteId,
            page,
            pageSize,
            cancellationToken,
            desde,
            hasta);

        return result.Status switch
        {
            PropuestaSeguimientoStatus.InvalidPagination => Problem(
                title: "La paginación indicada no es válida.",
                detail: $"La página debe ser mayor que cero y pageSize debe estar entre 1 y {PropuestaSeguimientoService.MaximumPageSize}.",
                statusCode: StatusCodes.Status400BadRequest),
            PropuestaSeguimientoStatus.InvalidDates => Problem(
                title: "El período indicado no es válido.",
                detail: "Comprueba que las fechas sean válidas y que Hasta sea igual o posterior a Desde.",
                statusCode: StatusCodes.Status400BadRequest),
            PropuestaSeguimientoStatus.RepresentanteNotFound => Problem(
                title: "El usuario autenticado ya no existe.",
                statusCode: StatusCodes.Status401Unauthorized),
            _ => Ok(result.Page)
        };
    }

    [HttpPost("{propuestaId:int:min(1)}/ingresado")]
    [ProducesResponseType<PropuestaIngresadaResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PropuestaIngresadaResponse>> MarkEntered(
        int propuestaId, CancellationToken cancellationToken)
    {
        var subject = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        if (!int.TryParse(subject, out var representanteId))
            return Problem(title: "La identidad autenticada no contiene un usuario válido.",
                statusCode: StatusCodes.Status401Unauthorized);

        var result = await _seguimientoService.MarkEntered(representanteId, propuestaId, cancellationToken);
        return result switch
        {
            MarcarPropuestaIngresadaStatus.RepresentanteNotFound =>
                Problem(title: "El usuario autenticado ya no existe.", statusCode: StatusCodes.Status401Unauthorized),
            MarcarPropuestaIngresadaStatus.NotFound =>
                Problem(title: "La propuesta no está disponible para este usuario.", statusCode: StatusCodes.Status404NotFound),
            MarcarPropuestaIngresadaStatus.NotSigned =>
                Problem(title: "La propuesta aún no está firmada.",
                    detail: "Solo puedes marcar como ingresada una propuesta con todas las firmas confirmadas por DocuSign.",
                    statusCode: StatusCodes.Status409Conflict),
            _ => Ok(new PropuestaIngresadaResponse(propuestaId, "INGRESADO"))
        };
    }

    [HttpPost("{propuestaId:int:min(1)}/cancelar")]
    [ProducesResponseType<PropuestaCanceladaResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status502BadGateway)]
    public async Task<ActionResult<PropuestaCanceladaResponse>> Cancelar(
        int propuestaId, [FromServices] PropuestaCancelacionService cancelacion, CancellationToken cancellationToken)
    {
        if (!int.TryParse(User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var representanteId))
            return Problem(title: "La identidad autenticada no contiene un usuario válido.",
                statusCode: StatusCodes.Status401Unauthorized);

        var result = await cancelacion.Cancelar(representanteId, propuestaId, cancellationToken);
        return result switch
        {
            CancelarPropuestaStatus.Success => Ok(new PropuestaCanceladaResponse(propuestaId, "CANCELADO")),
            CancelarPropuestaStatus.NotFound => Problem(title: "La propuesta no está disponible para este usuario.",
                statusCode: StatusCodes.Status404NotFound),
            CancelarPropuestaStatus.DocuSignNoConfirmado => Problem(title: "No se pudo confirmar la anulación del sobre en DocuSign.",
                detail: "Actualiza el seguimiento antes de intentar cancelar nuevamente.", statusCode: StatusCodes.Status502BadGateway),
            _ => Problem(title: "El estado de la orden no permite cancelarla.", statusCode: StatusCodes.Status409Conflict),
        };
    }

    [HttpPost]
    [ProducesResponseType<CreatePropuestaClienteResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<CreatePropuestaClienteResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<CreatePropuestaClienteResponse>> Post(
        [FromBody] PropuestaClienteCreateRequest request,
        CancellationToken cancellationToken)
    {
        var subject = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        if (!int.TryParse(subject, out var representanteId))
        {
            return Problem(
                title: "La identidad autenticada no contiene un usuario válido.",
                statusCode: StatusCodes.Status401Unauthorized);
        }

        var result = await _service.Create(representanteId, request, cancellationToken);

        return result.Status switch
        {
            CreatePropuestaClienteStatus.SolicitudConflict => Problem(
                title: "Esta solicitud ya fue utilizada con otros datos.",
                detail: "Revise la propuesta original antes de crear una orden distinta.",
                statusCode: StatusCodes.Status409Conflict),
            CreatePropuestaClienteStatus.InvalidSigners => Problem(
                title: "No se puede enviar la propuesta para firma.", detail: result.Advertencia,
                statusCode: StatusCodes.Status400BadRequest),
            CreatePropuestaClienteStatus.InvalidValidity => Problem(
                title: "El horario o la vigencia cambió. Revisa la fecha y vuelve a enviar la orden.",
                statusCode: StatusCodes.Status409Conflict),
            CreatePropuestaClienteStatus.RepresentanteNotFound => Problem(
                title: "El usuario autenticado ya no existe.",
                statusCode: StatusCodes.Status401Unauthorized),
            CreatePropuestaClienteStatus.CosabcliForbidden => Problem(
                title: result.Advertencia ?? "El usuario no tiene permiso operativo para crear propuestas para este cliente.",
                statusCode: StatusCodes.Status403Forbidden),
            CreatePropuestaClienteStatus.InvalidMarket => Problem(
                title: "El mercado indicado no es válido.",
                detail: "Los valores permitidos son BVL, Canaccord y Euroclear.",
                statusCode: StatusCodes.Status400BadRequest),
            _ => StatusCode(
                result.Reutilizada ? StatusCodes.Status200OK : StatusCodes.Status201Created,
                new CreatePropuestaClienteResponse(
                    true,
                    result.PropuestaId!.Value,
                    false,
                    result.Reutilizada
                        ? $"La propuesta #{result.PropuestaId} ya estaba registrada. No se genero otra propuesta."
                        : result.DocuSignEnviado
                        ? "Propuesta creada y envio aceptado por DocuSign para firma por WhatsApp."
                        : "La propuesta fue guardada correctamente.",
                    result.Advertencia,
                    result.EnvelopeId,
                    result.DocuSignEnviado,
                    result.Reutilizada))
        };
    }

    [AllowAnonymous]
    [EnableRateLimiting("proposal-review")]
    [HttpPost("revision/validar")]
    [ProducesResponseType<PropuestaClienteReviewResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PropuestaClienteReviewResponse>> Review(
        [FromBody] PropuestaClienteReviewRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _service.GetReview(request.Token, cancellationToken);
        if (result.Status != PropuestaClienteReviewStatus.Valid || result.Propuesta is null)
        {
            return Problem(
                title: "El token es inválido, expiró o ya fue utilizado.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        var propuesta = result.Propuesta;
        return Ok(new PropuestaClienteReviewResponse(
            propuesta.PropuestaId,
            propuesta.Tipo,
            propuesta.Cantidad,
            propuesta.Instrumento,
            propuesta.TipoOrden,
            propuesta.Precio,
            propuesta.Monto,
            propuesta.Mercado,
            propuesta.Vigencia,
            propuesta.Estado));
    }

    [AllowAnonymous]
    [EnableRateLimiting("proposal-review")]
    [HttpPost("revision")]
    [ProducesResponseType<PropuestaClienteDecisionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PropuestaClienteDecisionResponse>> Decide(
        [FromBody] PropuestaClienteDecisionRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _service.Decide(request.Token, request.Estado, cancellationToken);

        return result.Status switch
        {
            PropuestaClienteDecisionStatus.InvalidToken => Problem(
                title: "El token es inválido, expiró o ya fue utilizado.",
                statusCode: StatusCodes.Status400BadRequest),
            PropuestaClienteDecisionStatus.InvalidDecision => Problem(
                title: "El estado indicado no es válido.",
                detail: "Los valores permitidos son Aceptado y Cancelado.",
                statusCode: StatusCodes.Status400BadRequest),
            PropuestaClienteDecisionStatus.AlreadyDecided => Problem(
                title: "La propuesta ya fue respondida.",
                detail: $"El estado actual es {result.Estado}.",
                statusCode: StatusCodes.Status409Conflict),
            _ => Ok(new PropuestaClienteDecisionResponse(
                true,
                result.PropuestaId!.Value,
                result.Estado!,
                "La respuesta de la propuesta fue registrada correctamente."))
        };
    }
}

public sealed record PropuestaIngresadaResponse(int PropuestaId, string Estado);
public sealed record PropuestaCanceladaResponse(int PropuestaId, string Estado);

public sealed record CreatePropuestaClienteResponse(
    bool Success,
    int PropuestaId,
    bool EmailDelivered,
    string Message,
    string? Warning,
    Guid? EnvelopeId = null,
    bool DocuSignEnviado = false,
    bool Reutilizada = false);

public sealed record PropuestaClienteReviewResponse(
    int PropuestaId,
    string Tipo,
    int Cantidad,
    string Instrumento,
    string TipoOrden,
    decimal? Precio,
    decimal? Monto,
    string Mercado,
    string Vigencia,
    string? Estado);

public sealed class PropuestaClienteReviewRequest
{
    [Required, StringLength(256)]
    public string Token { get; set; } = string.Empty;
}

public sealed class PropuestaClienteDecisionRequest
{
    [Required, StringLength(256)]
    public string Token { get; set; } = string.Empty;

    [Required, StringLength(20)]
    public string Estado { get; set; } = string.Empty;
}

public sealed record PropuestaClienteDecisionResponse(
    bool Success,
    int PropuestaId,
    string Estado,
    string Message);
