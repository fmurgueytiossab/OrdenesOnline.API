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
    public async Task HistoricalRangeInSqlIncludesTheLastPeruDayAndPreservesVisibility()
    {
        await RepresentantesPersistenceTests.WithDatabase(async connection =>
        {
            await Execute(connection, await DatabaseTestScripts.ReadCreate());
            await Execute(connection, """
                INSERT dbo.UserRepresentante(Nombre,Dni,Correo_Corporativo,Password,Activo) VALUES
                ('Creador','10000001','creador@example.com',0x01,1),
                ('Otro','10000002','otro@example.com',0x02,1);
                INSERT dbo.Propuesta(Fecha_Registro,Nombre_Operador,Correo_Corporativo,Cosabcli,Tipo,Instrumento,
                    Tipo_Orden,Cantidad,Vigencia,Mercado,Estado,CreadoPorRepresentanteId)
                SELECT tiempos.Fecha,'Creador','creador@example.com','C001','Compra','ABC','Mercado',10,'Hoy','BVL','Pendiente',tiempos.Actor
                FROM (VALUES ('2026-10-08T04:59:59',1), ('2026-10-08T05:00:00',1), ('2026-10-10T04:59:59',1),
                    ('2026-10-10T05:00:00',1), ('2026-10-09T14:00:00',2)) tiempos(Fecha,Actor);
                """);
            await using var db = Context(connection);
            var service = new PropuestaSeguimientoService(Repository(db, ["C001"]));
            var desde = new DateOnly(2026, 10, 8);
            var hasta = new DateOnly(2026, 10, 9);

            var page = (await service.Get(1, 1, 20, desde: desde, hasta: hasta)).Page!;
            Assert.Equal(2, page.TotalCount);
            Assert.Equal(new[] { hasta, desde }, page.Items.Select(order => order.FechaPropuesta));
            Assert.Equal(new TimeOnly(23, 59, 59), page.Items[0].HoraPropuesta);
            Assert.Equal(desde, Assert.Single((await service.Get(1, 1, 20, desde: desde)).Page!.Items).FechaPropuesta);
            var otraOrden = Assert.Single((await service.Get(2, 1, 20, desde: desde, hasta: hasta)).Page!.Items);
            Assert.Equal(2, otraOrden.CreadoPorRepresentanteId);
            Assert.Equal(new TimeOnly(9, 0), otraOrden.HoraPropuesta);
        });
    }

    [LocalDbTheory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(6)]
    public async Task CreatorOwnerAndExecutorTrackFromCreationAndCanCancelAfterEntry(int canceller)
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
                ('Otro admin','10000005','otro@seminariosab.com.pe',0x05,1),
                ('Titular de cartera','10000006','titular@seminariosab.com.pe',0x06,0);
                INSERT dbo.ReglaResponsable(TitularRepresentanteId,TipoRenta,Accion,ModoResolucion,ModificadoPorId)
                VALUES(6,'RV','ENVIO_ORDEN','LISTA',1),(6,'RV','ENVIO_OPERACION','LISTA',1);
                """);
            await using var db=Context(connection);
            var proposal=new Propuesta{NombreOperador="Lorena",CorreoCorporativo="lorena@seminariosab.com.pe",Cosabcli="C001",
                Tipo="Compra",TipoOrden="Limite",Cantidad=10,Precio=11,Instrumento="AAPL",Vigencia="Hoy",Mercado="BVL",
                CreadoPorRepresentanteId=1,TitularRepresentanteId=6,ResponsableOrdenRepresentanteId=2,ResponsableOperacionRepresentanteId=3,
                ReglaOrdenId=1,ReglaOperacionId=2,TipoRenta="RV",ModalidadReferencia="Inmediata"};
            await new PropuestaRepository(db).AddAsync(proposal);
            var creator=Repository(db,[]); // Conserva el seguimiento aunque haya perdido el acceso a la cartera.
            var executor=Repository(db,[]); // El ejecutor no tiene cartera de ese cliente.
            var executorInSameGroup=Repository(db,["C001"]);
            Assert.True(Assert.Single((await new PropuestaSeguimientoService(creator).Get(1,1,20)).Page!.Items).PuedeCancelar);
            foreach (var observer in new[] { executor, executorInSameGroup })
            {
                var pending = Assert.Single((await new PropuestaSeguimientoService(observer).Get(3,1,20)).Page!.Items);
                Assert.Equal("PENDIENTE", pending.Estado);
                Assert.Equal("Fernando", pending.NombreCreador);
                Assert.Equal("Lorena", pending.NombreResponsableOrden);
                Assert.Equal("Miguel", pending.NombreResponsableOperacion);
                Assert.True(pending.PuedeCancelar);
                Assert.False(pending.PuedeMarcarIngresado);
            }
            Assert.Empty((await new PropuestaSeguimientoService(Repository(db,[])).Get(5,1,20)).Page!.Items);
            Assert.True(Assert.Single((await new PropuestaSeguimientoService(Repository(db,[])).Get(6,1,20)).Page!.Items).PuedeCancelar);
            Assert.Equal(MarcarPropuestaIngresadaStatus.NotFound,await creator.MarkEnteredAsync(1,proposal.PropuestaId));
            Assert.Equal(MarcarPropuestaIngresadaStatus.NotSigned,await executor.MarkEnteredAsync(3,proposal.PropuestaId));
            var signing=new PropuestaDocuSignRepository(db);var account=Guid.NewGuid();var envelope=Guid.NewGuid();
            await signing.RegisterAsync(proposal.PropuestaId,envelope,account,Guid.NewGuid(),[
                new("1","Titular1","Cliente A","+51999999991","created"),new("2","Titular2","Cliente B","+51999999992","created")],default);
            var agreement=(await signing.FindAsync(envelope,account,default))!;
            await signing.ApplyAsync(agreement,new("sent",DateTime.UtcNow,null,agreement.Firmantes.Select((f,i)=>f with{Estado=i==0?"completed":"sent"}).ToArray()),default);
            var sent = Assert.Single((await new PropuestaSeguimientoService(executor).Get(3,1,20)).Page!.Items);
            Assert.Equal("ENVIADO", sent.Estado);
            Assert.True(sent.PuedeCancelar);
            Assert.False(sent.PuedeMarcarIngresado);
            Assert.Equal(MarcarPropuestaIngresadaStatus.NotSigned,await executor.MarkEnteredAsync(3,proposal.PropuestaId));
            await signing.ApplyAsync(agreement,new("completed",DateTime.UtcNow,DateTime.UtcNow,
                agreement.Firmantes.Select(f=>f with{Estado="completed",FechaFirmaUtc=DateTime.UtcNow}).ToArray()),default);
            var ready=Assert.Single((await new PropuestaSeguimientoService(executor).Get(3,1,20)).Page!.Items);
            Assert.Equal("FIRMADO",ready.Estado);Assert.True(ready.PuedeMarcarIngresado);Assert.Equal("Miguel",ready.NombreResponsableOperacion);
            Assert.True(ready.PuedeCancelar);
            Assert.False(Assert.Single((await new PropuestaSeguimientoService(creator).Get(1,1,20)).Page!.Items).PuedeMarcarIngresado);
            Assert.True(Assert.Single((await new PropuestaSeguimientoService(Repository(db,[])).Get(6,1,20)).Page!.Items).PuedeCancelar);
            foreach (var member in new[] {2, 4, 5})
                Assert.Empty((await new PropuestaSeguimientoService(Repository(db, ["C001"])).Get(member, 1, 20)).Page!.Items);
            foreach(var reader in new[]{1,2,4,5,6})
                Assert.Equal(MarcarPropuestaIngresadaStatus.NotFound,await Repository(db,["C001"]).MarkEnteredAsync(reader,proposal.PropuestaId));
            await using var secondDb=Context(connection);
            var results=await Task.WhenAll(executor.MarkEnteredAsync(3,proposal.PropuestaId),Repository(secondDb,[]).MarkEnteredAsync(3,proposal.PropuestaId));
            Assert.All(results,r=>Assert.Equal(MarcarPropuestaIngresadaStatus.Success,r));
            var saved=await db.Propuestas.AsNoTracking().SingleAsync();Assert.Equal(3,saved.IngresadoPorRepresentanteId);Assert.NotNull(saved.FechaIngresoUtc);
            await executor.MarkEnteredAsync(3,proposal.PropuestaId);
            Assert.Equal(saved.FechaIngresoUtc,(await db.Propuestas.AsNoTracking().SingleAsync()).FechaIngresoUtc);
            foreach(var actor in new[]{1,3,6})
            {
                var entered=Assert.Single((await new PropuestaSeguimientoService(Repository(db,[])).Get(actor,1,20)).Page!.Items);
                Assert.Equal("INGRESADO",entered.Estado);Assert.Equal("Miguel",entered.NombreIngresadoPor);Assert.False(entered.PuedeMarcarIngresado);
                Assert.True(entered.PuedeCancelar);
            }
            foreach (var member in new[] {2, 4, 5})
                Assert.Empty((await new PropuestaSeguimientoService(Repository(db, ["C001"])).Get(member, 1, 20)).Page!.Items);
            Assert.Equal(MarcarPropuestaIngresadaStatus.NotFound, await Repository(db, ["C001"]).MarkEnteredAsync(6, proposal.PropuestaId));
            Assert.Equal(MarcarPropuestaIngresadaStatus.NotFound,await creator.MarkEnteredAsync(1,proposal.PropuestaId));

            foreach (var member in new[] { 2, 4, 5 })
                Assert.Equal(CancelarPropuestaStatus.NotFound, await executorInSameGroup.CancelarAsync(member, proposal.PropuestaId,
                    (_, _) => throw new InvalidOperationException("La cartera compartida no concede permiso de cancelación."), default));
            Assert.Equal(CancelarPropuestaStatus.Success, await creator.CancelarAsync(canceller, proposal.PropuestaId, (current, _) =>
            {
                Assert.Equal(new SobreParaCancelar(envelope, account, "completed"), current);
                return Task.CompletedTask;
            }, default));
            Assert.Equal(CancelarPropuestaStatus.Success, await creator.CancelarAsync(canceller == 1 ? 3 : 1, proposal.PropuestaId,
                (_, _) => throw new InvalidOperationException("Un reintento no debe volver a consultar el sobre."), default));
            var cancellerName = await db.Representantes.Where(p => p.RepresentanteId == canceller)
                .Select(p => p.Nombre).SingleAsync();
            Assert.Equal(MarcarPropuestaIngresadaStatus.NotSigned, await executor.MarkEnteredAsync(3, proposal.PropuestaId));
            foreach (var actor in new[] { 1, 3, 6 })
            {
                var canceled = Assert.Single((await new PropuestaSeguimientoService(Repository(db, [])).Get(actor, 1, 20)).Page!.Items);
                Assert.Equal("CANCELADO", canceled.Estado);
                Assert.Equal(cancellerName, canceled.NombreCanceladoPor);
                Assert.Equal("Miguel", canceled.NombreIngresadoPor);
                Assert.Equal(saved.FechaIngresoUtc, canceled.FechaIngresoUtc);
                Assert.True(canceled.PuedeCancelar);
                Assert.False(canceled.PuedeMarcarIngresado);
            }
            Assert.Equal("completed", (await signing.FindAsync(envelope, account, default))!.Estado);
        });
    }

    [LocalDbFact]
    public async Task AssignedExecutorCanCancelSentOrderAndCancellationRemainsTerminal()
    {
        await RepresentantesPersistenceTests.WithDatabase(async connection =>
        {
            await Execute(connection, await DatabaseTestScripts.ReadCreate());
            await Execute(connection, """
                INSERT dbo.UserRepresentante(Nombre,Dni,Correo_Corporativo,Password) VALUES
                ('Creador','10000001','creador@example.com',0x01),
                ('Titular','10000002','titular@example.com',0x02),
                ('Ejecutor','10000003','ejecutor@example.com',0x03),
                ('Compañero','10000004','compa@example.com',0x04);
                INSERT dbo.ReglaResponsable(TitularRepresentanteId,TipoRenta,Accion,ModoResolucion,ModificadoPorId)
                VALUES(2,'RV','ENVIO_ORDEN','LISTA',1),(2,'RV','ENVIO_OPERACION','LISTA',1);
                """);
            await using var db = Context(connection);
            var proposal = new Propuesta
            {
                NombreOperador = "Creador", CorreoCorporativo = "creador@example.com", Cosabcli = "C001",
                Tipo = "Compra", TipoOrden = "Mercado", Cantidad = 10, Instrumento = "AAPL", Vigencia = "Hoy",
                Mercado = "BVL", CreadoPorRepresentanteId = 1, TitularRepresentanteId = 2,
                ResponsableOrdenRepresentanteId = 1, ResponsableOperacionRepresentanteId = 3,
                ReglaOrdenId = 1, ReglaOperacionId = 2, TipoRenta = "RV", ModalidadReferencia = "Inmediata"
            };
            await new PropuestaRepository(db).AddAsync(proposal);
            var repository = Repository(db, ["C001"]);
            var signing = new PropuestaDocuSignRepository(db);
            var envelope = Guid.NewGuid();
            var account = Guid.NewGuid();
            await signing.RegisterAsync(proposal.PropuestaId, envelope, account, Guid.NewGuid(),
                [new("1", "Cliente", "Cliente", "+51999999991", "created")], default);
            var agreement = (await signing.FindAsync(envelope, account, default))!;
            await signing.ApplyAsync(agreement, new("sent", DateTime.UtcNow, null, agreement.Firmantes), default);

            static Task UnexpectedEnvelope(SobreParaCancelar _, CancellationToken __) =>
                throw new InvalidOperationException("No debe consultar el sobre.");
            Assert.Equal(CancelarPropuestaStatus.NotFound,
                await repository.CancelarAsync(4, proposal.PropuestaId, UnexpectedEnvelope, default));
            await Assert.ThrowsAsync<HttpRequestException>(() =>
                repository.CancelarAsync(1, proposal.PropuestaId, (_, _) => throw new HttpRequestException(), default));
            var tracking = new PropuestaSeguimientoService(repository);
            Assert.Equal("ENVIADO", Assert.Single((await tracking.Get(1, 1, 20)).Page!.Items).Estado);

            Assert.Equal(CancelarPropuestaStatus.Success, await repository.CancelarAsync(3, proposal.PropuestaId, (current, _) =>
            {
                Assert.Equal(new SobreParaCancelar(envelope, account, "sent"), current);
                return Task.CompletedTask;
            }, default));
            Assert.Equal(CancelarPropuestaStatus.Success,
                await repository.CancelarAsync(1, proposal.PropuestaId, UnexpectedEnvelope, default));
            Assert.False(await signing.SendIfPendingAsync(proposal.PropuestaId,
                _ => throw new InvalidOperationException("La orden cancelada no debe enviarse."), default));
            var late = agreement.Firmantes.Select(s => s with { Estado = "completed", FechaFirmaUtc = DateTime.UtcNow }).ToArray();
            await signing.ApplyAsync(agreement, new("completed", DateTime.UtcNow.AddSeconds(1), DateTime.UtcNow, late), default);
            var canceled = Assert.Single((await tracking.Get(3, 1, 20)).Page!.Items);
            Assert.Equal("CANCELADO", canceled.Estado);
            Assert.True(canceled.PuedeCancelar);
            Assert.Equal(10m, canceled.CantidadAnulada);
            Assert.Equal(0m, canceled.CantidadPendiente);
        });
    }

    [LocalDbFact]
    public async Task LegacyTrackingRequiresTheCreatorsStoredNameAndEmail()
    {
        await RepresentantesPersistenceTests.WithDatabase(async connection =>
        {
            await Execute(connection, await DatabaseTestScripts.ReadCreate());
            await Execute(connection, """
                INSERT dbo.UserRepresentante(Nombre,Dni,Correo_Corporativo,Password) VALUES
                ('Creador','10000001','creador@example.com',0x01),
                ('Compañero','10000002','compa@example.com',0x02);
                INSERT dbo.Propuesta(Fecha_Registro,Nombre_Operador,Correo_Corporativo,Cosabcli,Tipo,Instrumento,
                    Tipo_Orden,Cantidad,Vigencia,Mercado,Estado)
                SELECT SYSUTCDATETIME(), autor.Nombre, autor.Correo, 'C001', 'Compra', 'AAPL',
                    'Mercado', 10, 'Hoy', 'BVL', 'Pendiente'
                FROM (VALUES ('Creador','creador@example.com'), ('Creador','anterior@example.com'),
                    ('Otro nombre','creador@example.com')) autor(Nombre,Correo);
                """);

            await using var db = Context(connection);
            var creatorRepository = Repository(db, []);
            var creator = new PropuestaSeguimientoService(creatorRepository);
            var member = new PropuestaSeguimientoService(Repository(db, ["C001"]));
            var order = Assert.Single((await creator.Get(1, 1, 20)).Page!.Items);
            Assert.Equal("Creador", order.NombreCreador);
            Assert.True(order.PuedeCancelar);
            Assert.Empty((await member.Get(2, 1, 20)).Page!.Items);
            Assert.Equal(CancelarPropuestaStatus.Success, await creatorRepository.CancelarAsync(1, order.CodigoOrden,
                (_, _) => throw new InvalidOperationException("La orden pendiente no tiene sobre."), default));
            Assert.Equal("CANCELADO", Assert.Single((await creator.Get(1, 1, 20)).Page!.Items).Estado);
        });
    }

    private static AppDbContext Context(SqlConnection connection)=>new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection.ConnectionString).Options);
    private static PropuestaSeguimientoRepository Repository(AppDbContext context,string[] clients)=>
        new(context,new FakeRepresentanteClientScopeRepository(clientCodes:clients));
    private static async Task Execute(SqlConnection connection,string sql){await using var command=new SqlCommand(sql,connection);await command.ExecuteNonQueryAsync();}
}
