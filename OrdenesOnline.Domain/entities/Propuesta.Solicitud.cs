namespace OrdenesOnline.Domain.entities;

// Extension del esquema SQL: una solicitud de creacion conserva su identidad al reintentarse.
public partial class Propuesta
{
    public Guid? SolicitudId { get; set; }
    public string? SolicitudHuella { get; set; }
}
