using System.ComponentModel.DataAnnotations;

namespace OrdenesOnline.Domain.DTO;

public sealed class GuardarGrupoRepresentantesRequest
{
    [Required,StringLength(64,MinimumLength=64)] public string Revision { get; set; } = "";
    [Required,StringLength(100)] public string Nombre { get; set; } = "";
    [Range(1,int.MaxValue)] public int? GrupoPadreId { get; set; }
    public bool Activo { get; set; } = true;
    public bool? PuedeConsultarTodosClientes { get; set; }
}
public sealed class GuardarMiembroGrupoRequest
{
    [Required,StringLength(64,MinimumLength=64)] public string Revision { get; set; } = "";
    public bool Activo { get; set; } = true;
    public bool IncluyeDescendientes { get; set; }
}
public sealed record GrupoRepresentantePersonaDTO(int RepresentanteId,string Nombre,string CorreoCorporativo,bool Activo);
public sealed record GrupoRepresentanteMiembroDTO(int RepresentanteId,string Nombre,string CorreoCorporativo,
    bool UsuarioActivo,bool Activo,bool IncluyeDescendientes,bool TieneAcceso);
public sealed record GrupoRepresentantesDetalleDTO(int GrupoId,string Nombre,int? GrupoPadreId,bool Activo,
    bool HabilitadoEnJerarquia,bool PuedeConsultarTodosClientes,IReadOnlyList<GrupoRepresentanteMiembroDTO> Miembros);
public sealed record GruposRepresentantesDTO(string Revision,IReadOnlyList<GrupoRepresentantesDetalleDTO> Grupos,
    IReadOnlyList<GrupoRepresentantePersonaDTO> Representantes);
