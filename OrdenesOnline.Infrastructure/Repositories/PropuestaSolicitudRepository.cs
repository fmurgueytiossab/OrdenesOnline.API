using System.Data;
using Microsoft.EntityFrameworkCore;
using OrdenesOnline.Domain.interfaces;
using OrdenesOnline.Infrastructure.Persistence;

namespace OrdenesOnline.Infrastructure.Repositories;

public sealed class PropuestaSolicitudRepository(AppDbContext context) : IPropuestaSolicitudRepository
{
    public async Task<PropuestaSolicitud?> FindAsync(int actorId, Guid solicitudId, CancellationToken ct)
    {
        var connection = context.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open) await context.Database.OpenConnectionAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT p.PropuestaId,p.SolicitudHuella,d.EnvelopeId,
                CONVERT(bit,CASE WHEN d.FechaEnvioUtc IS NOT NULL OR d.EstadoSobre IN ('sent','delivered','completed') THEN 1 ELSE 0 END)
            FROM dbo.Propuesta p
            LEFT JOIN dbo.PropuestaDocuSign d ON d.PropuestaId=p.PropuestaId AND d.EsVigente=1
            WHERE p.CreadoPorRepresentanteId=@actor AND p.SolicitudId=@solicitud;
            """;
        var actor = command.CreateParameter(); actor.ParameterName = "@actor"; actor.DbType = DbType.Int32; actor.Value = actorId;
        var solicitud = command.CreateParameter(); solicitud.ParameterName = "@solicitud"; solicitud.DbType = DbType.Guid; solicitud.Value = solicitudId;
        command.Parameters.Add(actor); command.Parameters.Add(solicitud);
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct)
            ? new(reader.GetInt32(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetGuid(2), reader.GetBoolean(3))
            : null;
    }
}
