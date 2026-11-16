using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrdenesOnline.Application.Services;
using OrdenesOnline.Domain.DTO;

namespace OrdenesOnline_API.Features.Authentication;

[ApiController,Authorize(Policy="AdministrarRepresentantes"),Route("api/Representantes/reglas-responsables")]
public sealed class ReglasResponsablesAdministracionController(ReglasResponsablesAdministracionService service):ControllerBase
{
    private int Actor=>int.TryParse(User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value,out var id)?id:
        throw new RepresentantesBusinessException("Identidad autenticada invalida.",401);
    [HttpGet]
    public async Task<ActionResult<ReglasResponsablesAdministracionDTO>> Read(CancellationToken ct)=>Ok(await service.ReadAsync(Actor,ct));
    [HttpPut("{titularId:int}/{renta}/{accion}")]
    [HttpPost("{titularId:int}/{renta}/{accion}")]
    public async Task<ActionResult<ReglasResponsablesAdministracionDTO>> Save(int titularId,string renta,string accion,
        [FromBody]GuardarReglaResponsableRequest request,CancellationToken ct)=>Ok(await service.SaveAsync(Actor,titularId,renta,accion,request,ct));
}
