using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrdenesOnline.Application.Services;
using OrdenesOnline.Domain.DTO;

namespace OrdenesOnline_API.Features.Authentication;

[ApiController,Authorize(Policy="AdministrarRepresentantes"),Route("api/Representantes/grupos")]
public sealed class GruposRepresentantesController(GruposRepresentantesService service):ControllerBase
{
    private int Actor=>int.TryParse(User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value,out var id)?id:
        throw new RepresentantesBusinessException("Identidad autenticada invalida.",401);
    [HttpGet]
    public async Task<ActionResult<GruposRepresentantesDTO>> Read(CancellationToken ct)=>Ok(await service.ReadAsync(Actor,ct));
    [HttpPost]
    public async Task<ActionResult<GruposRepresentantesDTO>> Create([FromBody]GuardarGrupoRepresentantesRequest request,CancellationToken ct)=>
        Ok(await service.CreateAsync(Actor,request,ct));
    [HttpPut("{grupoId:int}")]
    [HttpPost("{grupoId:int}")]
    public async Task<ActionResult<GruposRepresentantesDTO>> Update(int grupoId,[FromBody]GuardarGrupoRepresentantesRequest request,CancellationToken ct)=>
        Ok(await service.UpdateAsync(Actor,grupoId,request,ct));
    [HttpPut("{grupoId:int}/miembros/{representanteId:int}")]
    [HttpPost("{grupoId:int}/miembros/{representanteId:int}")]
    public async Task<ActionResult<GruposRepresentantesDTO>> Member(int grupoId,int representanteId,[FromBody]GuardarMiembroGrupoRequest request,CancellationToken ct)=>
        Ok(await service.SaveMemberAsync(Actor,grupoId,representanteId,request,ct));
}
