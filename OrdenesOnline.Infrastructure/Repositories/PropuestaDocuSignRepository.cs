using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using OrdenesOnline.Domain.entities;
using OrdenesOnline.Domain.interfaces;
using OrdenesOnline.Infrastructure.Persistence;

namespace OrdenesOnline.Infrastructure.Repositories;

// Acceso al SQL existente: no modifica entidades generadas ni AppDbContext.
public sealed class PropuestaDocuSignRepository(AppDbContext context) : IPropuestaDocuSignRepository
{
    private async Task<DbConnection> Connection(CancellationToken ct)
    {
        var connection = context.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open) await context.Database.OpenConnectionAsync(ct);
        return connection;
    }
    private static DbCommand Command(DbConnection connection, string sql, DbTransaction? transaction = null,
        params (string Name, object? Value)[] parameters)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Transaction = transaction;
        foreach (var (name, value) in parameters)
        {
            var p = command.CreateParameter(); p.ParameterName = name; p.Value = value ?? DBNull.Value;
            command.Parameters.Add(p);
        }
        return command;
    }

    public async Task<long> RegisterAsync(int propuestaId, Guid envelopeId, Guid accountId,
        Guid templateId, IReadOnlyList<DocuSignFirmante> firmantes, CancellationToken ct)
    {
        if (firmantes.Count is not (1 or 2 or 3)) throw new ArgumentException("Se requiere uno, dos o tres firmantes.");
        var connection = await Connection(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        if (await LockProposalState(connection, transaction, propuestaId, ct) is not (PropuestaEstados.Pendiente or PropuestaEstados.Aceptado))
            throw new InvalidOperationException("La propuesta no admite el registro de un sobre nuevo.");
        await using var insert = Command(connection, """
            INSERT dbo.PropuestaDocuSign(PropuestaId,EnvelopeId,AccountId,TemplateId,EstadoSobre,FirmasRequeridas)
            OUTPUT INSERTED.PropuestaDocuSignId VALUES(@propuesta,@envelope,@account,@template,'created',@count);
            """, transaction, ("@propuesta", propuestaId), ("@envelope", envelopeId), ("@account", accountId),
            ("@template", templateId), ("@count", firmantes.Count));
        var id = Convert.ToInt64(await insert.ExecuteScalarAsync(ct));
        await using var evento = Command(connection, """
            INSERT dbo.PropuestaDocuSignEvento(PropuestaDocuSignId,EstadoNuevo,Origen)
            VALUES(@id,'created','registro');
            """, transaction, ("@id", id));
        await evento.ExecuteNonQueryAsync(ct);
        foreach (var signer in firmantes)
        {
            await using var command = Command(connection, """
                INSERT dbo.PropuestaDocuSignFirmante(PropuestaDocuSignId,RecipientId,Funcion,Nombre,Celular,EstadoFirmante)
                VALUES(@id,@recipient,@role,@name,@phone,'created');
                """, transaction, ("@id", id), ("@recipient", signer.RecipientId), ("@role", signer.Funcion),
                ("@name", signer.Nombre), ("@phone", signer.Celular));
            await command.ExecuteNonQueryAsync(ct);
        }
        await transaction.CommitAsync(ct);
        return id;
    }

    public async Task<bool> SendIfPendingAsync(int propuestaId, Func<CancellationToken, Task> send, CancellationToken ct)
    {
        var connection = await Connection(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        if (await LockProposalState(connection, transaction, propuestaId, ct) != PropuestaEstados.Pendiente)
            return false;

        await send(ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    private static async Task<string?> LockProposalState(DbConnection connection, DbTransaction transaction, int propuestaId, CancellationToken ct)
    {
        await using var command = Command(connection, """
            SELECT Estado FROM dbo.Propuesta WITH (UPDLOCK,HOLDLOCK) WHERE PropuestaId=@id;
            """, transaction, ("@id", propuestaId));
        return (await command.ExecuteScalarAsync(ct)) as string;
    }

    public async Task ConfirmSentAsync(int propuestaId, Guid envelopeId, CancellationToken ct)
    {
        // Send ya fue aceptado por DocuSign. No sobrescribir un webhook mas avanzado
        // ni inventar FechaCambioEstadoUtc, que pertenece al estado informado por el proveedor.
        var connection = await Connection(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await using var command = Command(connection, """
            DECLARE @Cambios TABLE(Id bigint, Antes varchar(30), Despues varchar(30));
            UPDATE dbo.PropuestaDocuSign
            SET EstadoSobre=CASE WHEN EstadoSobre='created' THEN 'sent' ELSE EstadoSobre END,
                FechaEnvioUtc=COALESCE(FechaEnvioUtc,SYSUTCDATETIME())
            OUTPUT inserted.PropuestaDocuSignId,deleted.EstadoSobre,inserted.EstadoSobre INTO @Cambios
            WHERE PropuestaId=@id AND EnvelopeId=@envelope AND EsVigente=1;
            INSERT dbo.PropuestaDocuSignEvento(PropuestaDocuSignId,EstadoAnterior,EstadoNuevo,Origen)
            SELECT Id,Antes,Despues,'envio' FROM @Cambios WHERE Antes<>Despues;
            """, transaction, ("@id", propuestaId), ("@envelope", envelopeId));
        await command.ExecuteNonQueryAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task<bool> HasAsync(int propuestaId, CancellationToken ct)
    {
        await using var command = Command(await Connection(ct), "SELECT COUNT(*) FROM dbo.PropuestaDocuSign WHERE PropuestaId=@id;",
            null, ("@id", propuestaId));
        return Convert.ToInt32(await command.ExecuteScalarAsync(ct)) > 0;
    }

    public async Task<DocuSignSobre?> FindAsync(Guid envelopeId, Guid accountId, CancellationToken ct)
    {
        var connection = await Connection(ct);
        await using var command = Command(connection, """
            SELECT PropuestaDocuSignId,PropuestaId,EstadoSobre,FirmasRequeridas FROM dbo.PropuestaDocuSign
            WHERE EnvelopeId=@envelope AND AccountId=@account AND EsVigente=1;
            """, null, ("@envelope", envelopeId), ("@account", accountId));
        long id; int proposal; string state; int required;
        await using (var reader = await command.ExecuteReaderAsync(ct))
        {
            if (!await reader.ReadAsync(ct)) return null;
            id = reader.GetInt64(0); proposal = reader.GetInt32(1); state = reader.GetString(2); required = reader.GetByte(3);
        }
        await using var signers = Command(connection, """
            SELECT RecipientId,Funcion,Nombre,Celular,EstadoFirmante,FechaFirmaUtc
            FROM dbo.PropuestaDocuSignFirmante WHERE PropuestaDocuSignId=@id ORDER BY Funcion;
            """, null, ("@id", id));
        var list = new List<DocuSignFirmante>();
        await using var signerReader = await signers.ExecuteReaderAsync(ct);
        while (await signerReader.ReadAsync(ct))
            list.Add(new(signerReader.GetString(0), signerReader.GetString(1), signerReader.GetString(2),
                signerReader.GetString(3), signerReader.GetString(4), signerReader.IsDBNull(5) ? null : signerReader.GetDateTime(5)));
        return new(id, proposal, envelopeId, accountId, state, required, list);
    }

    public async Task ApplyAsync(DocuSignSobre sobre, DocuSignEstado estado, CancellationToken ct)
    {
        if (estado.Estado == "completed" && (estado.Firmantes.Count != sobre.FirmasRequeridas
            || estado.Firmantes.Any(s => s.Estado != "completed")
            || sobre.Firmantes.Any(s => estado.Firmantes.Count(a => a.RecipientId == s.RecipientId) != 1)))
            throw new InvalidOperationException("No se puede aceptar una propuesta sin todas las firmas.");
        var connection = await Connection(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await LockProposalState(connection, transaction, sobre.PropuestaId, ct);
        // Bloqueo por sobre, eventos duplicados y consultas concurrentes no hacen retroceder un estado terminal.
        await using var update = Command(connection, """
            DECLARE @Cambios TABLE(Antes varchar(30), Despues varchar(30));
            UPDATE dbo.PropuestaDocuSign WITH (UPDLOCK,HOLDLOCK)
            SET EstadoSobre=@state,FechaCambioEstadoUtc=@date,
                FechaEnvioUtc=COALESCE(FechaEnvioUtc,@sent),
                FechaCompletadoUtc=CASE WHEN @state='completed' THEN COALESCE(@completed,@date) ELSE FechaCompletadoUtc END
            OUTPUT deleted.EstadoSobre,inserted.EstadoSobre INTO @Cambios
            WHERE PropuestaDocuSignId=@id AND EsVigente=1
              AND (FechaCambioEstadoUtc IS NULL OR FechaCambioEstadoUtc<=@date)
              AND (EstadoSobre='created' OR @state<>'created')
              AND (EstadoSobre NOT IN ('completed','declined','voided') OR EstadoSobre=@state);
            INSERT dbo.PropuestaDocuSignEvento(PropuestaDocuSignId,EstadoAnterior,EstadoNuevo,Origen,FechaProveedorUtc)
            SELECT @id,Antes,Despues,'docusign',@providerDate FROM @Cambios WHERE Antes<>Despues;
            SELECT COUNT(*) FROM @Cambios;
            """, transaction, ("@id", sobre.Id), ("@state", estado.Estado), ("@date", estado.FechaCambioEstadoUtc),
            ("@completed", estado.CompletadoUtc), ("@sent", estado.FechaEnvioUtc),
            ("@providerDate", estado.FechaCambioEstadoInformada ? estado.FechaCambioEstadoUtc : null));
        if (Convert.ToInt32(await update.ExecuteScalarAsync(ct)) == 0) { await transaction.CommitAsync(ct); return; }
        foreach (var s in estado.Firmantes)
        {
            await using var signer = Command(connection, """
                DECLARE @Cambios TABLE(Funcion varchar(30),Antes varchar(30),Despues varchar(30));
                UPDATE dbo.PropuestaDocuSignFirmante
                SET EstadoFirmante=@state,FechaFirmaUtc=COALESCE(@signed,FechaFirmaUtc)
                OUTPUT inserted.Funcion,deleted.EstadoFirmante,inserted.EstadoFirmante INTO @Cambios
                WHERE PropuestaDocuSignId=@id AND RecipientId=@recipient
                  AND (EstadoFirmante NOT IN ('completed','declined') OR EstadoFirmante=@state);
                INSERT dbo.PropuestaDocuSignEvento
                    (PropuestaDocuSignId,RecipientId,Funcion,EstadoAnterior,EstadoNuevo,Origen,FechaProveedorUtc)
                SELECT @id,@recipient,Funcion,Antes,Despues,'docusign',@signed FROM @Cambios WHERE Antes<>Despues;
                """, transaction, ("@id", sobre.Id), ("@recipient", s.RecipientId), ("@state", s.Estado),
                ("@signed", s.FechaFirmaUtc));
            await signer.ExecuteNonQueryAsync(ct);
        }
        if (estado.Estado is "completed" or "declined" or "voided")
        {
            await using var proposal = Command(connection, """
                UPDATE p SET Estado=@state FROM dbo.propuesta p
                JOIN dbo.PropuestaDocuSign d ON d.PropuestaId=p.PropuestaId AND d.EsVigente=1
                WHERE d.PropuestaDocuSignId=@id
                  AND (p.Estado='Pendiente' OR (p.Estado='Aceptado' AND @state='Cancelado'))
                  AND (d.EstadoSobre<>'completed' OR
                    (SELECT COUNT(*) FROM dbo.PropuestaDocuSignFirmante f
                      WHERE f.PropuestaDocuSignId=d.PropuestaDocuSignId AND f.EstadoFirmante='completed')=d.FirmasRequeridas);
                """, transaction, ("@id", sobre.Id), ("@state", estado.Estado == "completed" ? "Aceptado" : "Cancelado"));
            await proposal.ExecuteNonQueryAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }

}
