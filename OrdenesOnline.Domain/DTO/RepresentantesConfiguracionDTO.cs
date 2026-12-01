using System.ComponentModel.DataAnnotations;
using OrdenesOnline.Domain.entities;

namespace OrdenesOnline.Domain.DTO;

public sealed record UsuarioRepresentanteInfo(int RepresentanteId, string Nombre, string CorreoCorporativo,
    string Dni, string? CodigoTrabajador, bool Activo, bool EsAdmin,
    bool EsExterno);

public sealed class ConfiguracionRepresentantes
{
    public List<UsuarioRepresentanteInfo> Usuarios { get; set; } = [];
    public List<RepresentanteGestor> Gestores { get; set; } = [];
    public List<GrupoRepresentante> Grupos { get; set; } = [];
    public List<GrupoRepresentanteMiembro> Miembros { get; set; } = [];
    public List<RepresentantePerfilRenta> Perfiles { get; set; } = [];
    public List<ReglaResponsable> Reglas { get; set; } = [];
    public List<ReglaResponsableOpcion> Opciones { get; set; } = [];
    public List<MotivoAusencia> Motivos { get; set; } = [];
    public List<RepresentanteAusencia> Ausencias { get; set; } = [];
    public string Revision { get; set; } = "";
}

// Una operacion administrativa por solicitud, validada en el servicio y auditada atomicamente.
public sealed class CambioRepresentante
{
    [Required, StringLength(15)] public string Tipo { get; set; } = "";
    [Required, StringLength(64)] public string Revision { get; set; } = "";
    public int Id { get; set; }
    public int RepresentanteId { get; set; }
    [StringLength(100)] public string Nombre { get; set; } = "";
    [StringLength(100)] public string? CorreoCorporativo { get; set; }
    [StringLength(8)] public string? Dni { get; set; }
    [StringLength(4)] public string? CodigoTrabajador { get; set; }
    [StringLength(6)] public string CodigoGestor { get; set; } = "";
    public string[]? CodigosGestor { get; set; }
    public int? GrupoPadreId { get; set; }
    public bool? PuedeConsultarTodosClientes { get; set; }
    public bool Activo { get; set; } = true;
    public bool IncluyeDescendientes { get; set; }
    [StringLength(2)] public string TipoRenta { get; set; } = "";
    public bool EsAsesor { get; set; }
    public bool EsOperador { get; set; }
    [StringLength(20)] public string Accion { get; set; } = "";
    [StringLength(7)] public string ModoResolucion { get; set; } = "";
    [MaxLength(200)] public int[] Opciones { get; set; } = [];
    public int MotivoAusenciaId { get; set; }
    [StringLength(500)] public string? Detalle { get; set; }
    public DateTimeOffset? Desde { get; set; }
    public DateTimeOffset? Hasta { get; set; }
}
public sealed record ResponsableOpcionDTO(int RepresentanteId, string Nombre, string CorreoCorporativo,
    bool Disponible = true, string? MotivoNoDisponible = null);
public sealed record TitularResponsablesDTO(int RepresentanteId, string Nombre, bool PuedeCrear,
    int? ReglaOrdenId, int? ReglaOperacionId, IReadOnlyList<ResponsableOpcionDTO> Orden,
    IReadOnlyList<ResponsableOpcionDTO> Operacion, string? Error);
public sealed record ResponsablesPropuestaDTO(string TipoRenta, string Revision, IReadOnlyList<TitularResponsablesDTO> Titulares);
public sealed record SeleccionResponsables(int? TitularRepresentanteId, int? ResponsableOrdenRepresentanteId,
    int? ResponsableOperacionRepresentanteId, string? ModalidadReferencia, string? RevisionResponsables);
public sealed record GestorCatalogoDTO(string Codigo, string Nombre);
public sealed record CarteraClienteDTO(string? Gestor);
public sealed record DisponibilidadRepresentanteDTO(int RepresentanteId,string Nombre,bool Activo,bool Disponible);
public sealed record InstrumentoRentaDTO(string Mnemo, string Tival, string? Renta);
public sealed class RepresentantesBusinessException(string message, int statusCode = 409) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}
