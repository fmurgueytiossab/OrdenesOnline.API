using System.ComponentModel.DataAnnotations.Schema;

namespace OrdenesOnline.Domain.entities;

public sealed class ClienteApoderado
{
    [Column("cosabcli")]
    public string Cosabcli { get; set; } = string.Empty;

    [Column("item", TypeName = "numeric(2,0)")]
    public decimal Item { get; set; }

    [Column("tipo_apo")]
    public string? TipoApo { get; set; }

    [Column("nombres")]
    public string? Nombres { get; set; }

    [Column("apepat")]
    public string? Apepat { get; set; }

    [Column("apemat")]
    public string? Apemat { get; set; }

    [Column("nucel")]
    public string? Nucel { get; set; }
}
