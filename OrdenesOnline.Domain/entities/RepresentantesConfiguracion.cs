namespace OrdenesOnline.Domain.entities;

// Modelos del esquema consolidado en Database/Update OrdenesOnline.Api.sql. Sin logica de negocio.
public abstract class ConfiguracionAuditada
{
    public int ModificadoPorId { get; set; }
    public DateTime FechaModificacionUtc { get; set; }
}
public sealed class RepresentanteGestor : ConfiguracionAuditada
{
    public int RepresentanteId { get; set; }
    public string CodigoGestor { get; set; } = "";
    public bool Activo { get; set; } = true;
}
public sealed class GrupoRepresentante : ConfiguracionAuditada
{
    public int GrupoId { get; set; }
    public string Nombre { get; set; } = "";
    public int? GrupoPadreId { get; set; }
    public bool Activo { get; set; } = true;
    public bool PuedeConsultarTodosClientes { get; set; }
}
public sealed class GrupoRepresentanteMiembro : ConfiguracionAuditada
{
    public int GrupoId { get; set; }
    public int RepresentanteId { get; set; }
    public bool IncluyeDescendientes { get; set; }
    public bool Activo { get; set; } = true;
}
public sealed class RepresentantePerfilRenta : ConfiguracionAuditada
{
    public int RepresentanteId { get; set; }
    public string TipoRenta { get; set; } = "";
    public bool EsAsesor { get; set; }
    public bool EsOperador { get; set; }
}
public sealed class ReglaResponsable : ConfiguracionAuditada
{
    public int ReglaId { get; set; }
    public int TitularRepresentanteId { get; set; }
    public string TipoRenta { get; set; } = "";
    public string Accion { get; set; } = "";
    public string ModoResolucion { get; set; } = "";
    public bool Activo { get; set; } = true;
}
public sealed class ReglaResponsableOpcion
{
    public int ReglaId { get; set; }
    public int ResponsableRepresentanteId { get; set; }
}
public sealed class MotivoAusencia
{
    public int MotivoAusenciaId { get; set; }
    public string Codigo { get; set; } = "";
    public string Nombre { get; set; } = "";
    public bool Activo { get; set; } = true;
}
public sealed class RepresentanteAusencia : ConfiguracionAuditada
{
    public int AusenciaId { get; set; }
    public int RepresentanteId { get; set; }
    public int MotivoAusenciaId { get; set; }
    public string? Detalle { get; set; }
    public DateTime DesdeUtc { get; set; }
    public DateTime HastaUtc { get; set; }
    public bool Cancelada { get; set; }
}
public sealed class RepresentanteConfiguracionAuditoria
{
    public long AuditoriaId { get; set; }
    public int ActorRepresentanteId { get; set; }
    public string Entidad { get; set; } = "";
    public string Clave { get; set; } = "";
    public string? AntesJson { get; set; }
    public string DespuesJson { get; set; } = "";
    public DateTime FechaUtc { get; set; }
}
