using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrdenesOnline.Domain.entities;

namespace OrdenesOnline.Infrastructure.Persistence;

public partial class AppDbContext
{
    public DbSet<RepresentanteGestor> RepresentanteGestores => Set<RepresentanteGestor>();
    public DbSet<GrupoRepresentante> GruposRepresentante => Set<GrupoRepresentante>();
    public DbSet<GrupoRepresentanteMiembro> GrupoMiembros => Set<GrupoRepresentanteMiembro>();
    public DbSet<RepresentantePerfilRenta> PerfilesRenta => Set<RepresentantePerfilRenta>();
    public DbSet<ReglaResponsable> ReglasResponsable => Set<ReglaResponsable>();
    public DbSet<ReglaResponsableOpcion> OpcionesResponsable => Set<ReglaResponsableOpcion>();
    public DbSet<MotivoAusencia> MotivosAusencia => Set<MotivoAusencia>();
    public DbSet<RepresentanteAusencia> AusenciasRepresentante => Set<RepresentanteAusencia>();
    public DbSet<RepresentanteConfiguracionAuditoria> AuditoriaRepresentantes => Set<RepresentanteConfiguracionAuditoria>();

    private static void Audited<T>(EntityTypeBuilder<T> e, string table) where T : ConfiguracionAuditada
    {
        e.HasBaseType((Type?)null); e.ToTable(table);
        e.Property(x => x.FechaModificacionUtc).HasPrecision(3);
        e.HasOne<Representante>().WithMany().HasForeignKey(x => x.ModificadoPorId).OnDelete(DeleteBehavior.Restrict);
    }
    private static void ConfigureRepresentantes(ModelBuilder b)
    {
        b.Entity<Representante>().Property(x => x.CodigoTrabajador).HasMaxLength(4).IsUnicode(false);
        var rg=b.Entity<RepresentanteGestor>(); Audited(rg,"RepresentanteGestor");
        rg.HasKey(x => new { x.RepresentanteId,x.CodigoGestor }); rg.Property(x=>x.CodigoGestor).HasMaxLength(6).IsUnicode(false);
        rg.HasOne<Representante>().WithMany().HasForeignKey(x=>x.RepresentanteId).OnDelete(DeleteBehavior.Restrict);
        var g=b.Entity<GrupoRepresentante>(); Audited(g,"GrupoRepresentante"); g.HasKey(x=>x.GrupoId);
        // La tabla tiene TR_GrupoRepresentante_SinCiclos; SQL Server no admite OUTPUT directo con triggers.
        g.ToTable("GrupoRepresentante",table=>table.UseSqlOutputClause(false));
        g.Property(x=>x.Nombre).HasMaxLength(100);
        g.HasOne<GrupoRepresentante>().WithMany().HasForeignKey(x=>x.GrupoPadreId).OnDelete(DeleteBehavior.Restrict);
        var m=b.Entity<GrupoRepresentanteMiembro>(); Audited(m,"GrupoRepresentanteMiembro"); m.HasKey(x=>new{x.GrupoId,x.RepresentanteId});
        m.HasOne<Representante>().WithMany().HasForeignKey(x=>x.RepresentanteId).OnDelete(DeleteBehavior.Restrict);
        m.HasOne<GrupoRepresentante>().WithMany().HasForeignKey(x=>x.GrupoId).OnDelete(DeleteBehavior.Restrict);
        var p=b.Entity<RepresentantePerfilRenta>(); Audited(p,"RepresentantePerfilRenta"); p.HasKey(x=>new{x.RepresentanteId,x.TipoRenta});
        p.Property(x=>x.TipoRenta).HasColumnType("char(2)");
        p.HasOne<Representante>().WithMany().HasForeignKey(x=>x.RepresentanteId).OnDelete(DeleteBehavior.Restrict);
        var r=b.Entity<ReglaResponsable>(); Audited(r,"ReglaResponsable"); r.HasKey(x=>x.ReglaId);
        r.Property(x=>x.TipoRenta).HasColumnType("char(2)"); r.Property(x=>x.Accion).HasMaxLength(20).IsUnicode(false);
        r.Property(x=>x.ModoResolucion).HasMaxLength(7).IsUnicode(false);
        r.HasOne<Representante>().WithMany().HasForeignKey(x=>x.TitularRepresentanteId).OnDelete(DeleteBehavior.Restrict);
        var o=b.Entity<ReglaResponsableOpcion>(); o.ToTable("ReglaResponsableOpcion"); o.HasKey(x=>new{x.ReglaId,x.ResponsableRepresentanteId});
        o.HasOne<ReglaResponsable>().WithMany().HasForeignKey(x=>x.ReglaId).OnDelete(DeleteBehavior.Restrict);
        o.HasOne<Representante>().WithMany().HasForeignKey(x=>x.ResponsableRepresentanteId).OnDelete(DeleteBehavior.Restrict);
        var a=b.Entity<RepresentanteAusencia>(); Audited(a,"RepresentanteAusencia"); a.HasKey(x=>x.AusenciaId);
        a.Property(x=>x.DesdeUtc).HasPrecision(3); a.Property(x=>x.HastaUtc).HasPrecision(3);
        a.Property(x=>x.Detalle).HasMaxLength(500);
        a.HasOne<Representante>().WithMany().HasForeignKey(x=>x.RepresentanteId).OnDelete(DeleteBehavior.Restrict);
        a.HasOne<MotivoAusencia>().WithMany().HasForeignKey(x=>x.MotivoAusenciaId).OnDelete(DeleteBehavior.Restrict);
        var motivo=b.Entity<MotivoAusencia>(); motivo.ToTable("MotivoAusencia"); motivo.HasKey(x=>x.MotivoAusenciaId);
        motivo.Property(x=>x.Codigo).HasMaxLength(20).IsUnicode(false); motivo.Property(x=>x.Nombre).HasMaxLength(80);
        var audit=b.Entity<RepresentanteConfiguracionAuditoria>(); audit.ToTable("RepresentanteConfiguracionAuditoria"); audit.HasKey(x=>x.AuditoriaId);
        audit.Property(x=>x.Entidad).HasMaxLength(40).IsUnicode(false); audit.Property(x=>x.Clave).HasMaxLength(80).IsUnicode(false);
        audit.Property(x=>x.FechaUtc).HasPrecision(3);
        var prop=b.Entity<Propuesta>(); prop.Property(x=>x.TipoRenta).HasColumnType("char(2)");
        prop.Property(x=>x.ModalidadReferencia).HasMaxLength(9).IsUnicode(false);
        prop.Property(x=>x.FechaIngresoUtc).HasPrecision(3);
        prop.HasOne<Representante>().WithMany().HasForeignKey(x=>x.CreadoPorRepresentanteId).OnDelete(DeleteBehavior.Restrict);
        prop.HasOne<Representante>().WithMany().HasForeignKey(x=>x.TitularRepresentanteId).OnDelete(DeleteBehavior.Restrict);
        prop.HasOne<Representante>().WithMany().HasForeignKey(x=>x.ResponsableOrdenRepresentanteId).OnDelete(DeleteBehavior.Restrict);
        prop.HasOne<Representante>().WithMany().HasForeignKey(x=>x.ResponsableOperacionRepresentanteId).OnDelete(DeleteBehavior.Restrict);
        prop.HasOne<Representante>().WithMany().HasForeignKey(x=>x.IngresadoPorRepresentanteId).OnDelete(DeleteBehavior.Restrict);
        prop.HasOne<Representante>().WithMany().HasForeignKey(x=>x.CanceladoPorRepresentanteId).OnDelete(DeleteBehavior.Restrict);
        prop.HasOne<ReglaResponsable>().WithMany().HasForeignKey(x=>x.ReglaOrdenId).OnDelete(DeleteBehavior.Restrict);
        prop.HasOne<ReglaResponsable>().WithMany().HasForeignKey(x=>x.ReglaOperacionId).OnDelete(DeleteBehavior.Restrict);
    }
}
