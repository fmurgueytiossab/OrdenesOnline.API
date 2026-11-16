using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using OrdenesOnline.Domain.entities;
using OrdenesOnline.Domain.interfaces;
using OrdenesOnline.Infrastructure.Persistence;
using OrdenesOnline.Infrastructure.Repositories;
using OrdenesOnline.Tests.TestDoubles;

namespace OrdenesOnline.Tests;

public sealed class PropuestaSolicitudPersistenceTests
{
    [LocalDbFact]
    public async Task UniqueRequestSurvivesConcurrentConnectionsAndIsScopedToCreator()
    {
        await RepresentantesPersistenceTests.WithDatabase(async connection =>
        {
            await Execute(connection, await DatabaseTestScripts.ReadCreate());
            await Execute(connection, """
                INSERT dbo.UserRepresentante(Correo_Corporativo,Password,Nombre,Dni)
                VALUES('uno@seminariosab.com.pe',0x01,'Uno','12345678'),('dos@seminariosab.com.pe',0x01,'Dos','23456789');
                """);
            var id = Guid.NewGuid();
            async Task<bool> Insert(int actor)
            {
                await using var context = Context(connection.ConnectionString);
                try { await new PropuestaRepository(context).AddAsync(Proposal(actor,id)); return true; }
                catch (PropuestaSolicitudDuplicadaException) { return false; }
            }
            var results = await Task.WhenAll(Insert(1), Insert(1));
            Assert.Single(results, x => x); Assert.Single(results, x => !x);
            await using var readContext = Context(connection.ConnectionString);
            var found = await new PropuestaSolicitudRepository(readContext).FindAsync(1,id,default);
            Assert.NotNull(found); Assert.False(found.EnvioConfirmado); Assert.Null(found.EnvelopeId);
            Assert.Null(await new PropuestaSolicitudRepository(readContext).FindAsync(2,id,default));
            Assert.True(await Insert(2));
            Assert.Equal(2, await readContext.Propuestas.CountAsync());
            // Propuestas anteriores sin solicitud y nuevas ordenes intencionales siguen siendo validas.
            var legacy = Proposal(1,Guid.NewGuid()); legacy.SolicitudId = null; legacy.SolicitudHuella = null;
            await new PropuestaRepository(readContext).AddAsync(legacy);
            Assert.False(await Insert(1)); // Mismo id para actor 1 sigue ocupado.
            Assert.Equal(3, await readContext.Propuestas.CountAsync());
        });
    }

    [LocalDbFact]
    public async Task ConsolidatedSchemaIsRepeatableAndPreservesHistoricalProposals()
    {
        await RepresentantesPersistenceTests.WithDatabase(async connection =>
        {
            await Execute(connection, await DatabaseTestScripts.ReadCreate());
            await DatabaseTestScripts.InsertProposal(connection,1);
            await Execute(connection,"""
                ALTER TABLE dbo.Propuesta DROP CONSTRAINT CK_Propuesta_Solicitud;
                DROP INDEX UX_Propuesta_Solicitud ON dbo.Propuesta;
                ALTER TABLE dbo.Propuesta DROP COLUMN SolicitudId,SolicitudHuella;
                """);
            var script = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory,"Database","Update 20261109 Representantes.sql"));
            await Execute(connection,script); await Execute(connection,script);
            await using var context = Context(connection.ConnectionString);
            var historical = await context.Propuestas.SingleAsync();
            Assert.Equal(1,historical.PropuestaId); Assert.Null(historical.SolicitudId); Assert.Null(historical.SolicitudHuella);
        });
    }

    private static AppDbContext Context(string connection) => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection).Options);
    private static Propuesta Proposal(int actor, Guid request) => new() {
        NombreOperador="Prueba", CorreoCorporativo="prueba@seminariosab.com.pe", Cosabcli="C001", Tipo="Compra",
        TipoOrden="Mercado", Cantidad=1, Instrumento="ABC", Vigencia="Hoy", Mercado="BVL",
        CreadoPorRepresentanteId=actor, SolicitudId=request, SolicitudHuella=new string('A',64)
    };
    private static async Task Execute(SqlConnection connection,string sql)
    {
        await using var command = new SqlCommand(sql,connection) {CommandTimeout=30};
        await command.ExecuteNonQueryAsync();
    }
}
