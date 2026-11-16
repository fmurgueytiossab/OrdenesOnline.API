using Microsoft.EntityFrameworkCore;
using OrdenesOnline.Domain.entities;

namespace OrdenesOnline.Infrastructure.Persistence;

public partial class AppDbContext
{
    private static void ConfigurePropuestaSolicitud(ModelBuilder builder)
    {
        var proposal = builder.Entity<Propuesta>();
        proposal.Property(x => x.SolicitudHuella).HasColumnType("char(64)");
        proposal.HasIndex(x => new {x.CreadoPorRepresentanteId, x.SolicitudId})
            .HasDatabaseName("UX_Propuesta_Solicitud").IsUnique().HasFilter("[SolicitudId] IS NOT NULL");
    }
}
