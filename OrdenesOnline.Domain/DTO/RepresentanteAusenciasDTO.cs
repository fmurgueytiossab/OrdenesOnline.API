using System.ComponentModel.DataAnnotations;

namespace OrdenesOnline.Domain.DTO;

public sealed class RegistrarMiAusenciaRequest
{
    [Required, StringLength(64, MinimumLength=64)] public string Revision { get; set; } = "";
    [Range(1,int.MaxValue)] public int MotivoAusenciaId { get; set; }
    [Required, RegularExpression("^(HOY|FECHAS)$")] public string Periodo { get; set; } = "HOY";
    public DateOnly? Desde { get; set; }
    public DateOnly? Hasta { get; set; }
    [StringLength(500)] public string? Detalle { get; set; }
}
public sealed class CancelarMiAusenciaRequest
{
    [Required, StringLength(64, MinimumLength=64)] public string Revision { get; set; } = "";
}
public sealed record MotivoAusenciaDTO(int MotivoAusenciaId,string Nombre,string Codigo);
public sealed record RepresentanteAusenciaPersonaDTO(int RepresentanteId,string Nombre);
public sealed record RepresentanteAusenciaRegistroDTO(int AusenciaId,int RepresentanteId,string Nombre,
    string Motivo,DateTimeOffset DesdeUtc,DateTimeOffset HastaUtc,string Estado,bool PuedeCancelar,
    int ModificadoPorId,DateTimeOffset FechaModificacionUtc,string? Detalle);
public sealed record RepresentanteAusenciasDTO(string Revision,DateOnly HoyLima,int RepresentanteId,
    string Nombre,bool Disponible,IReadOnlyList<MotivoAusenciaDTO> Motivos,
    IReadOnlyList<RepresentanteAusenciaPersonaDTO> Representantes,IReadOnlyList<RepresentanteAusenciaRegistroDTO> Ausencias);
