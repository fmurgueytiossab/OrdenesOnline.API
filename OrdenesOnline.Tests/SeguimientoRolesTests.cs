using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using OrdenesOnline.Application.Services;
using OrdenesOnline.Domain.entities;
using OrdenesOnline.Infrastructure.Persistence;
using OrdenesOnline.Infrastructure.Repositories;
using OrdenesOnline.Tests.TestDoubles;

namespace OrdenesOnline.Tests;

public sealed class SeguimientoRolesTests
{
    [LocalDbFact]
    public async Task CreatorTracksFromCreationAndOnlyAssignedExecutorCanEnterOnceAllSignaturesAreComplete()
    {
        await RepresentantesPersistenceTests.WithDatabase(async connection=>
        {
            await Execute(connection,await DatabaseTestScripts.ReadCreate());
            await Execute(connection,"""
                INSERT dbo.UserRepresentante(Nombre,Dni,Correo_Corporativo,Password,EsAdmin) VALUES
                ('Fernando','10000001','fernando@seminariosab.com.pe',0x01,1),
                ('Lorena','10000002','lorena@seminariosab.com.pe',0x02,1),
                ('Miguel','10000003','miguel@seminariosab.com.pe',0x03,0),
                ('Compañero','10000004','compa@seminariosab.com.pe',0x04,0),
                ('Otro admin','10000005','otro@seminariosab.com.pe',0x05,1);
                INSERT dbo.ReglaResponsable(TitularRepresentanteId,TipoRenta,Accion,ModoResolucion,ModificadoPorId)
                VALUES(1,'RV','ENVIO_ORDEN','LISTA',1),(1,'RV','ENVIO_OPERACION','LISTA',1);
                """);
            await using var db=Context(connection);
            var proposal=new Propuesta{NombreOperador="Lorena",CorreoCorporativo="lorena@seminariosab.com.pe",Cosabcli="C001",
                Tipo="Compra",TipoOrden="Limite",Cantidad=10,Precio=11,Instrumento="AAPL",Vigencia="Hoy",Mercado="BVL",
                CreadoPorRepresentanteId=1,TitularRepresentanteId=1,ResponsableOrdenRepresentanteId=2,ResponsableOperacionRepresentanteId=3,
                ReglaOrdenId=1,ReglaOperacionId=2,TipoRenta="RV",ModalidadReferencia="Inmediata"};
            await new PropuestaRepository(db).AddAsync(proposal);
            var creator=Repository(db,[]); // Conserva el seguimiento aunque haya perdido el acceso a la cartera.
            var executor=Repository(db,[]); // El ejecutor no tiene cartera de ese cliente.
            var executorInSameGroup=Repository(db,["C001"]);
            Assert.Single((await new PropuestaSeguimientoService(creator).Get(1,1,20)).Page!.Items);
            Assert.Empty((await new PropuestaSeguimientoService(executor).Get(3,1,20)).Page!.Items);
            Assert.Empty((await new PropuestaSeguimientoService(executorInSameGroup).Get(3,1,20)).Page!.Items);
            Assert.Empty((await new PropuestaSeguimientoService(Repository(db,[])).Get(5,1,20)).Page!.Items);
            Assert.Equal(MarcarPropuestaIngresadaStatus.NotFound,await creator.MarkEnteredAsync(1,proposal.PropuestaId));
            Assert.Equal(MarcarPropuestaIngresadaStatus.NotSigned,await executor.MarkEnteredAsync(3,proposal.PropuestaId));
            var signing=new PropuestaDocuSignRepository(db);var account=Guid.NewGuid();var envelope=Guid.NewGuid();
            await signing.RegisterAsync(proposal.PropuestaId,envelope,account,Guid.NewGuid(),[
                new("1","Titular1","Cliente A","+51999999991","created"),new("2","Titular2","Cliente B","+51999999992","created")],default);
            var agreement=(await signing.FindAsync(envelope,account,default))!;
            await signing.ApplyAsync(agreement,new("sent",DateTime.UtcNow,null,agreement.Firmantes.Select((f,i)=>f with{Estado=i==0?"completed":"sent"}).ToArray()),default);
            Assert.Empty((await new PropuestaSeguimientoService(executor).Get(3,1,20)).Page!.Items);
            Assert.Equal(MarcarPropuestaIngresadaStatus.NotSigned,await executor.MarkEnteredAsync(3,proposal.PropuestaId));
            await signing.ApplyAsync(agreement,new("completed",DateTime.UtcNow,DateTime.UtcNow,
                agreement.Firmantes.Select(f=>f with{Estado="completed",FechaFirmaUtc=DateTime.UtcNow}).ToArray()),default);
            var ready=Assert.Single((await new PropuestaSeguimientoService(executor).Get(3,1,20)).Page!.Items);
            Assert.Equal("FIRMADO",ready.Estado);Assert.True(ready.PuedeMarcarIngresado);Assert.Equal("Miguel",ready.NombreResponsableOperacion);
            Assert.False(Assert.Single((await new PropuestaSeguimientoService(creator).Get(1,1,20)).Page!.Items).PuedeMarcarIngresado);
            foreach(var reader in new[]{1,2,4,5})
                Assert.Equal(MarcarPropuestaIngresadaStatus.NotFound,await Repository(db,["C001"]).MarkEnteredAsync(reader,proposal.PropuestaId));
            await using var secondDb=Context(connection);
            var results=await Task.WhenAll(executor.MarkEnteredAsync(3,proposal.PropuestaId),Repository(secondDb,[]).MarkEnteredAsync(3,proposal.PropuestaId));
            Assert.All(results,r=>Assert.Equal(MarcarPropuestaIngresadaStatus.Success,r));
            var saved=await db.Propuestas.AsNoTracking().SingleAsync();Assert.Equal(3,saved.IngresadoPorRepresentanteId);Assert.NotNull(saved.FechaIngresoUtc);
            await executor.MarkEnteredAsync(3,proposal.PropuestaId);
            Assert.Equal(saved.FechaIngresoUtc,(await db.Propuestas.AsNoTracking().SingleAsync()).FechaIngresoUtc);
            foreach(var actor in new[]{1,3})
            {
                var entered=Assert.Single((await new PropuestaSeguimientoService(Repository(db,[])).Get(actor,1,20)).Page!.Items);
                Assert.Equal("INGRESADO",entered.Estado);Assert.Equal("Miguel",entered.NombreIngresadoPor);Assert.False(entered.PuedeMarcarIngresado);
            }
            Assert.Equal(MarcarPropuestaIngresadaStatus.NotFound,await creator.MarkEnteredAsync(1,proposal.PropuestaId));
        });
    }

    private static AppDbContext Context(SqlConnection connection)=>new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection.ConnectionString).Options);
    private static PropuestaSeguimientoRepository Repository(AppDbContext context,string[] clients)=>
        new(context,new FakeRepresentanteClientScopeRepository(clientCodes:clients));
    private static async Task Execute(SqlConnection connection,string sql){await using var command=new SqlCommand(sql,connection);await command.ExecuteNonQueryAsync();}
}
