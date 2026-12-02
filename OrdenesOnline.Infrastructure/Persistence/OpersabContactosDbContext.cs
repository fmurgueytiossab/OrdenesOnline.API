using Microsoft.EntityFrameworkCore;

namespace OrdenesOnline.Infrastructure.Persistence;

public sealed class OpersabContactosDbContext(DbContextOptions<OpersabContactosDbContext> options) : DbContext(options)
{
    internal DbSet<ClienteContacto> Clientes => Set<ClienteContacto>();
    internal DbSet<FirmanteContacto> Firmantes => Set<FirmanteContacto>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var cliente = modelBuilder.Entity<ClienteContacto>();
        cliente.ToTable("clientes", "dbo");
        cliente.HasKey(x => x.Cosabcli);
        cliente.Property(x => x.Cosabcli).HasColumnName("cosabcli").HasColumnType("varchar(6)");
        cliente.Property(x => x.Nombres).HasColumnName("nombres").HasColumnType("varchar(60)");
        cliente.Property(x => x.ApellidoPaterno).HasColumnName("apepat").HasColumnType("varchar(30)");
        cliente.Property(x => x.ApellidoMaterno).HasColumnName("apemat").HasColumnType("varchar(30)");
        cliente.Property(x => x.Descripcion).HasColumnName("descli").HasColumnType("varchar(60)");
        cliente.Property(x => x.TipoPersona).HasColumnName("tipercli").HasColumnType("char(1)");
        cliente.Property(x => x.Mancomunado).HasColumnName("fg_mancomunado").HasColumnType("char(1)");
        cliente.Property(x => x.Estado).HasColumnName("estado").HasColumnType("char(1)");
        cliente.Property(x => x.Gestor).HasColumnName("gestor").HasColumnType("varchar(6)");
        cliente.Property(x => x.Emailcli).HasColumnName("emailcli").HasColumnType("varchar(400)");
        cliente.Property(x => x.Nucel).HasColumnName("nucel").HasColumnType("varchar(15)");

        var firmante = modelBuilder.Entity<FirmanteContacto>();
        firmante.ToTable("clientes_apoderados", "dbo");
        firmante.HasKey(x => new { x.Cosabcli, x.Item, x.TipoApo });
        firmante.Property(x => x.Cosabcli).HasColumnName("cosabcli").HasColumnType("varchar(6)");
        firmante.Property(x => x.Item).HasColumnName("item").HasColumnType("numeric(2,0)");
        firmante.Property(x => x.TipoApo).HasColumnName("tipo_apo").HasColumnType("char(2)");
        firmante.Property(x => x.Nombres).HasColumnName("nombres").HasColumnType("varchar(60)");
        firmante.Property(x => x.ApellidoPaterno).HasColumnName("apepat").HasColumnType("varchar(30)");
        firmante.Property(x => x.ApellidoMaterno).HasColumnName("apemat").HasColumnType("varchar(30)");
        firmante.Property(x => x.Nucel).HasColumnName("nucel").HasColumnType("varchar(15)");
    }
}

internal sealed class ClienteContacto
{
    public string Cosabcli { get; set; } = "";
    public string Nombres { get; set; } = "";
    public string ApellidoPaterno { get; set; } = "";
    public string ApellidoMaterno { get; set; } = "";
    public string Descripcion { get; set; } = "";
    public string TipoPersona { get; set; } = "";
    public string Mancomunado { get; set; } = "";
    public string Estado { get; set; } = "";
    public string Gestor { get; set; } = "";
    public string Emailcli { get; set; } = "";
    public string Nucel { get; set; } = "";
}

internal sealed class FirmanteContacto
{
    public string Cosabcli { get; set; } = "";
    public decimal Item { get; set; }
    public string TipoApo { get; set; } = "";
    public string Nombres { get; set; } = "";
    public string ApellidoPaterno { get; set; } = "";
    public string ApellidoMaterno { get; set; } = "";
    public string Nucel { get; set; } = "";
}
