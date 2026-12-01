using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrdenesOnline.Application.Services;
using OrdenesOnline.Domain.DTO;

namespace OrdenesOnline_API.Features.Authentication;

[ApiController]
[Authorize(Policy = "AdministrarRepresentantes")]
[Route("api/Representantes/administracion")]
[Tags("Gestión de representantes")]
public sealed class AdministracionRepresentantesController(RepresentantesConfiguracionService service) : ControllerBase
{
    private int Actor => int.TryParse(User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var id) ? id
        : throw new RepresentantesBusinessException("Identidad autenticada inválida.", 401);

    [HttpGet]
    public async Task<AdministracionRepresentantesDTO> Listar(CancellationToken ct) =>
        Project(Actor, await service.AdminReadAsync(Actor, ct));

    [HttpPost]
    public Task<AdministracionRepresentantesDTO> Crear([FromBody] GuardarRepresentanteRequest request, CancellationToken ct) =>
        Guardar("alta-usuario", 0, request, ct);

    [HttpPost("{representanteId:int}")]
    [HttpPut("{representanteId:int}")]
    public Task<AdministracionRepresentantesDTO> Editar(int representanteId, [FromBody] GuardarRepresentanteRequest request,
        CancellationToken ct) => Guardar("editar-usuario", representanteId, request, ct);

    [HttpPost("{representanteId:int}/baja")]
    public Task<AdministracionRepresentantesDTO> DarDeBaja(int representanteId, [FromBody] RevisionRepresentantesRequest request,
        CancellationToken ct) => CambiarEstado(representanteId, request.Revision, false, ct);

    [HttpPost("{representanteId:int}/reactivar")]
    public Task<AdministracionRepresentantesDTO> Reactivar(int representanteId, [FromBody] RevisionRepresentantesRequest request,
        CancellationToken ct) => CambiarEstado(representanteId, request.Revision, true, ct);

    private async Task<AdministracionRepresentantesDTO> CambiarEstado(int representanteId, string revision, bool activo,
        CancellationToken ct) => Project(Actor, await service.ChangeAsync(Actor, new CambioRepresentante
        {
            Tipo = "usuario", RepresentanteId = representanteId, Revision = revision, Activo = activo
        }, ct));

    private async Task<AdministracionRepresentantesDTO> Guardar(string tipo, int representanteId, GuardarRepresentanteRequest request,
        CancellationToken ct) => Project(Actor, await service.ChangeAsync(Actor, new CambioRepresentante
        {
            Tipo = tipo, RepresentanteId = representanteId, Revision = request.Revision,
            Nombre = request.Nombre, CorreoCorporativo = request.CorreoCorporativo, Dni = request.Dni,
            CodigoTrabajador = request.CodigoTrabajador, CodigosGestor = request.CodigosGestor
        }, ct));

    private static AdministracionRepresentantesDTO Project(int actor, ConfiguracionRepresentantes config)
    {
        var gestores = config.Gestores.Where(g => g.Activo).ToLookup(g => g.RepresentanteId, g => g.CodigoGestor.Trim());
        return new(config.Revision, actor, config.Usuarios.OrderBy(u => u.Nombre).ThenBy(u => u.RepresentanteId)
            .Select(u => new RepresentanteAdministradoDTO(u.RepresentanteId, u.Nombre, u.CorreoCorporativo,
                u.Dni, u.CodigoTrabajador, u.Activo, u.EsAdmin, u.EsExterno,
                gestores[u.RepresentanteId].Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToArray()))
            .ToArray());
    }
}
