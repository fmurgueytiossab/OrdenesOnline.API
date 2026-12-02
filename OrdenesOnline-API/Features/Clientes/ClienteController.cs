using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrdenesOnline.Application.Services;
using OrdenesOnline.Domain.DTO;
using System.IdentityModel.Tokens.Jwt;

namespace OrdenesOnline_API.Features.Clientes;

[ApiController]
[Authorize]
[Route("api/Cliente")]
public sealed class ClienteController : ControllerBase
{
    private readonly ClienteService _service;

    public ClienteController(ClienteService service)
    {
        _service = service;
    }

    [HttpGet("{cosabcli}/saldo-bvl")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public Task<SaldoClienteBvlDTO> SaldoBvl(string cosabcli, [FromQuery] string moneda,
        [FromServices] SaldoClienteBvlService saldos, CancellationToken ct) =>
        saldos.ConsultarAsync(Actor, cosabcli, moneda, ct);

    [HttpGet("{cosabcli}/saldos-bvl")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public Task<SaldosClienteBvlDTO> SaldosBvl(string cosabcli, [FromServices] SaldoClienteBvlService saldos,
        CancellationToken ct) => saldos.ConsultarSaldosAsync(Actor, cosabcli, ct);

    [HttpGet("{cosabcli}/tenencia-bvl")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public Task<TenenciaClienteBvlDTO> TenenciaBvl(string cosabcli, [FromQuery] string instrumento,
        [FromServices] SaldoClienteBvlService saldos, CancellationToken ct) =>
        saldos.ConsultarTenenciaAsync(Actor, cosabcli, instrumento, ct);

    private int Actor => int.TryParse(User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var id) ? id
        : throw new RepresentantesBusinessException("La identidad autenticada no contiene un usuario válido.", 401);

    [HttpGet("buscar")]
    [ProducesResponseType<IReadOnlyList<ClienteSearchResult>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<ClienteSearchResult>>> Search(
        [FromQuery(Name = "q")] string? search,
        [FromQuery] int limit = ClienteService.DefaultResultLimit,
        CancellationToken cancellationToken = default)
    {
        var subject = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        if (!int.TryParse(subject, out var representanteId))
        {
            return Problem(
                title: "La identidad autenticada no contiene un usuario válido.",
                statusCode: StatusCodes.Status401Unauthorized);
        }

        var result = await _service.Search(
            representanteId,
            search,
            limit,
            cancellationToken);

        return result.Status switch
        {
            ClienteSearchStatus.InvalidSearch => Problem(
                title: "El texto de búsqueda no es válido.",
                detail: $"Ingrese entre {ClienteService.MinimumSearchLength} y {ClienteService.MaximumSearchLength} caracteres.",
                statusCode: StatusCodes.Status400BadRequest),
            ClienteSearchStatus.RepresentanteNotFound => Problem(
                title: "El usuario autenticado ya no existe.",
                statusCode: StatusCodes.Status401Unauthorized),
            _ => Ok(result.Items ?? [])
        };
    }
}
