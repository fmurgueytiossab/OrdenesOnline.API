using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrdenesOnline.Application.Services;
using OrdenesOnline.Domain.DTO;
using OrdenesOnline.Domain.interfaces;

namespace OrdenesOnline_API.Features.Authentication;

[ApiController,Authorize,Route("api/Representantes/configuracion")]
public sealed class RepresentantesConfiguracionController(RepresentantesConfiguracionService service,
    IRepresentanteClientScopeRepository scope) : ControllerBase
{
    private int Actor=>int.TryParse(User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value,out var id)?id:
        throw new RepresentantesBusinessException("Identidad autenticada invalida.",401);
    [HttpGet("sesion")]
    public async Task<IActionResult> Session(CancellationToken ct)=>Ok(new {Enabled=service.Enabled,EsAdmin=await service.IsAdminAsync(Actor,ct)});
    [HttpGet("cartera")]
    public async Task<IActionResult> Scope(CancellationToken ct)
    {
        var result=await scope.GetAsync(Actor,ct);return result.RepresentanteExiste?Ok(result):Unauthorized();
    }
    [HttpGet("responsables")]
    public async Task<ActionResult<ResponsablesPropuestaDTO>> Candidates(
        [FromQuery,Required,StringLength(6)]string cosabcli,[FromQuery,Required,StringLength(50)]string instrumento,CancellationToken ct)=>
        Ok(await service.GetAsync(Actor,cosabcli,instrumento,ct));
    [HttpGet,Authorize(Policy="AdministrarRepresentantes")]
    public async Task<ActionResult<ConfiguracionRepresentantes>> Read(CancellationToken ct)=>Ok(await service.AdminReadAsync(Actor,ct));
    [HttpGet("gestores"),Authorize(Policy="AdministrarRepresentantes")]
    public async Task<IActionResult> Catalog(CancellationToken ct)=>Ok(await service.CatalogAsync(Actor,ct));
    [HttpGet("auditoria"),Authorize(Policy="AdministrarRepresentantes")]
    public async Task<IActionResult> Audit(CancellationToken ct)=>Ok(await service.AuditAsync(Actor,ct));
    [HttpGet("disponibilidad"),Authorize(Policy="AdministrarRepresentantes")]
    public async Task<IActionResult> Availability(CancellationToken ct)=>Ok(await service.AvailabilityAsync(Actor,ct));
    [HttpPost("cambios"),Authorize(Policy="AdministrarRepresentantes")]
    public async Task<ActionResult<ConfiguracionRepresentantes>> Change([FromBody]CambioRepresentante request,CancellationToken ct)=>
        Ok(await service.ChangeAsync(Actor,request,ct));
}
