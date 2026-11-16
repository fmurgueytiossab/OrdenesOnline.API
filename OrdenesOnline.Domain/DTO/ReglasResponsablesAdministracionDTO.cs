using System.ComponentModel.DataAnnotations;

namespace OrdenesOnline.Domain.DTO;

public sealed class GuardarReglaResponsableRequest
{
    [Required,StringLength(64,MinimumLength=64)] public string Revision { get; set; } = "";
    [Required,RegularExpression("^(TITULAR|LISTA)$")] public string ModoResolucion { get; set; } = "TITULAR";
    [Required,MaxLength(200)] public int[] Opciones { get; set; } = [];
    public bool Activo { get; set; } = true;
}
public sealed record ResponsableAdministracionDTO(int RepresentanteId,string Nombre,string CorreoCorporativo,bool Activo,bool DisponibleEjecutar);
public sealed record ReglaResponsableAdministracionDTO(int ReglaId,int TitularRepresentanteId,string Titular,
    string TipoRenta,string Accion,string ModoResolucion,bool Activo,
    IReadOnlyList<ResponsableAdministracionDTO> Opciones,int ModificadoPorId,string ModificadoPor,DateTimeOffset FechaModificacionUtc);
public sealed record ReglasResponsablesAdministracionDTO(string Revision,IReadOnlyList<ResponsableAdministracionDTO> Representantes,
    IReadOnlyList<ReglaResponsableAdministracionDTO> Reglas);
