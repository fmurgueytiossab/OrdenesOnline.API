using System.ComponentModel.DataAnnotations;

namespace OrdenesOnline.Domain.DTO;

public sealed record AdministracionRepresentantesDTO(string Revision, int AdministradorId,
    IReadOnlyList<UsuarioRepresentanteInfo> Representantes);

public class RevisionRepresentantesRequest
{
    [Required, StringLength(64)] public string Revision { get; set; } = "";
}

public sealed class GuardarRepresentanteRequest : RevisionRepresentantesRequest
{
    [Required, StringLength(100)] public string Nombre { get; set; } = "";
    [Required, StringLength(100)] public string CorreoCorporativo { get; set; } = "";
    [Required, StringLength(8)] public string Dni { get; set; } = "";
    [StringLength(4)] public string? CodigoTrabajador { get; set; }
}
