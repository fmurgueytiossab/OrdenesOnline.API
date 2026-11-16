using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrdenesOnline.Application.Services;
using OrdenesOnline.Domain.DTO;

namespace OrdenesOnline_API.Features.Authentication;

[ApiController,Authorize,Route("api/Representantes/ausencias")]
public sealed class RepresentanteAusenciasController(RepresentanteAusenciasService service):ControllerBase
{
    private int Actor=>int.TryParse(User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value,out var id)?id:
        throw new RepresentantesBusinessException("Identidad autenticada invalida.",401);
    [HttpGet,Authorize(Policy="AdministrarRepresentantes")]
    public async Task<ActionResult<RepresentanteAusenciasDTO>> Register([FromQuery]int? representanteId,[FromQuery]DateOnly? desde,
        [FromQuery]DateOnly? hasta,[FromQuery]string? estado,CancellationToken ct)=>
        Ok(await service.RegisterAsync(Actor,representanteId,desde,hasta,estado,ct));
    [HttpGet("mias")]
    public async Task<ActionResult<RepresentanteAusenciasDTO>> Mine(CancellationToken ct)=>Ok(await service.MineAsync(Actor,ct));
    [HttpPost("mias")]
    public async Task<ActionResult<RepresentanteAusenciasDTO>> Create([FromBody]RegistrarMiAusenciaRequest request,CancellationToken ct)=>
        Ok(await service.CreateMineAsync(Actor,request,ct));
    [HttpPost("mias/{ausenciaId:int}/cancelar")]
    public async Task<ActionResult<RepresentanteAusenciasDTO>> Cancel(int ausenciaId,[FromBody]CancelarMiAusenciaRequest request,CancellationToken ct)=>
        Ok(await service.CancelMineAsync(Actor,ausenciaId,request,ct));
}
