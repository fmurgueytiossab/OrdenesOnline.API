using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using OrdenesOnline.Application.Services;
using OrdenesOnline.Domain.DTO;
using OrdenesOnline.Domain.entities;
using OrdenesOnline.Infrastructure.Persistence;
using OrdenesOnline.Infrastructure.Repositories;
using OrdenesOnline.Tests.TestDoubles;

namespace OrdenesOnline.Tests;

public sealed class ReglasResponsablesAdministracionTests
{
    private static readonly TimeProvider Clock=new FixedTimeProvider("2026-11-11T14:00:00Z");
    private static RepresentantesConfiguracionService Configuration(AppDbContext db)=>new(new RepresentantesConfiguracionRepository(db,Clock),
        new RepresentantesConfiguracionTests.OpersabFake(),new PropuestaRepository(db),new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string,string?>{{"Representantes:UsarGestoresExplicitos","true"}}).Build(),Clock);
    private static AppDbContext Context(SqlConnection c)=>new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(c.ConnectionString).Options);
    private static async Task Setup(SqlConnection c)
    {
        await Execute(c,await DatabaseTestScripts.ReadCreate());
        await Execute(c,"""
            INSERT dbo.UserRepresentante(Nombre,Dni,Correo_Corporativo,Password,EsAdmin) VALUES('Admin','10000001','admin@seminariosab.com.pe',0x01,1),('Titular','10000002','titular@seminariosab.com.pe',0x02,0),('Ejecutor A','10000003','a@seminariosab.com.pe',0x03,0),('Ejecutor B','10000004','b@seminariosab.com.pe',0x04,0);
            INSERT dbo.RepresentanteGestor(RepresentanteId,CodigoGestor,ModificadoPorId) VALUES(2,'000003',1);
            INSERT dbo.GrupoRepresentante(Nombre,ModificadoPorId) VALUES('Grupo del titular',1);
            DECLARE @groupId int=CONVERT(int,SCOPE_IDENTITY());
            INSERT dbo.GrupoRepresentanteMiembro(GrupoId,RepresentanteId,ModificadoPorId) VALUES(@groupId,2,1);
            """);
    }
    [LocalDbFact] public async Task ListToOwnerAndListChangesKeepOldOptionsAndProposalReferencesAndDoNotChangeOtherRentActions()
    {
        await RepresentantesPersistenceTests.WithDatabase(async c=>
        {
            await Setup(c);await using var db=Context(c);var configuration=Configuration(db);var service=new ReglasResponsablesAdministracionService(configuration,Clock);
            var state=await service.ReadAsync(1,default);
            foreach(var renta in new[]{"RF","RV"})
            {
                state=await service.SaveAsync(1,2,renta,"ENVIO_ORDEN",new(){Revision=state.Revision},default);
                state=await service.SaveAsync(1,2,renta,"ENVIO_OPERACION",new(){Revision=state.Revision,ModoResolucion="LISTA",Opciones=[3,4]},default);
            }
            var rf=state.Reglas.Single(x=>x.Activo&&x.TipoRenta=="RF"&&x.Accion=="ENVIO_OPERACION");
            var oldOptions=await configuration.GetAsync(2,"000123","BONO",default);
            var proposal=new Propuesta{Cosabcli="000123",Instrumento="BONO",Tipo="Compra",TipoOrden="Limite",Cantidad=1,Vigencia="Hoy",Mercado="BVL"};
            await configuration.SaveAsync(2,proposal,new(2,2,3,"Manual",oldOptions.Revision),default);
            Assert.Equal(rf.ReglaId,proposal.ReglaOperacionId);
            state=await service.SaveAsync(1,2,"RF","ENVIO_OPERACION",new(){Revision=state.Revision,ModoResolucion="TITULAR"},default);
            var current=state.Reglas.Single(x=>x.Activo&&x.TipoRenta=="RF"&&x.Accion=="ENVIO_OPERACION");
            Assert.NotEqual(rf.ReglaId,current.ReglaId);Assert.Empty(current.Opciones);
            var history=state.Reglas.Single(x=>x.ReglaId==rf.ReglaId);Assert.False(history.Activo);Assert.Equal(new[]{3,4},history.Opciones.Select(x=>x.RepresentanteId));
            Assert.Equal(2,Assert.Single((await configuration.GetAsync(2,"000123","BONO",default)).Titulares[0].Operacion).RepresentanteId);
            await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>configuration.SaveAsync(2,new(){Cosabcli="000123",Instrumento="BONO"},new(2,2,3,"Manual",oldOptions.Revision),default));
            state=await service.SaveAsync(1,2,"RF","ENVIO_OPERACION",new(){Revision=state.Revision,ModoResolucion="LISTA",Opciones=[4]},default);
            Assert.Equal(4,Assert.Single((await configuration.GetAsync(2,"000123","BONO",default)).Titulares[0].Operacion).RepresentanteId);
            state=await service.SaveAsync(1,2,"RF","ENVIO_OPERACION",new(){Revision=state.Revision,ModoResolucion="LISTA",Opciones=[3,4]},default);
            Assert.Equal(2,(await configuration.GetAsync(2,"000123","BONO",default)).Titulares[0].Operacion.Count);
            Assert.Equal(4,state.Reglas.Count(x=>x.Activo));
            Assert.Equal(2,state.Reglas.Single(x=>x.Activo&&x.TipoRenta=="RV"&&x.Accion=="ENVIO_OPERACION").Opciones.Count);
            db.ChangeTracker.Clear();var saved=await db.Propuestas.SingleAsync();Assert.Equal(rf.ReglaId,saved.ReglaOperacionId);Assert.Equal(3,saved.ResponsableOperacionRepresentanteId);
            Assert.Equal(2,await db.OpcionesResponsable.CountAsync(x=>x.ReglaId==rf.ReglaId));
            Assert.Equal(7,(await new RepresentantesConfiguracionRepository(db,Clock).AuditAsync(default)).Count);
        });
    }
    [LocalDbFact] public async Task CurrentAdminIsRequiredAndInvalidOrStaleListsNeverWritePartialVersions()
    {
        await RepresentantesPersistenceTests.WithDatabase(async c=>
        {
            await Setup(c);await using var db=Context(c);var service=new ReglasResponsablesAdministracionService(Configuration(db),Clock);
            var state=await service.ReadAsync(1,default);
            Assert.Equal(403,(await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>service.ReadAsync(2,default))).StatusCode);
            Assert.Equal(403,(await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>service.SaveAsync(2,2,"RF","ENVIO_OPERACION",new(){Revision=state.Revision},default))).StatusCode);
            foreach(var invalid in new GuardarReglaResponsableRequest[]{new(){Revision=state.Revision,ModoResolucion="LISTA"},new(){Revision=state.Revision,ModoResolucion="LISTA",Opciones=[3,3]},new(){Revision=state.Revision,Opciones=[3]},new(){Revision=state.Revision,ModoResolucion="LISTA",Opciones=[999]}})
                await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>service.SaveAsync(1,2,"RF","ENVIO_OPERACION",invalid,default));
            Assert.Equal(0,await db.ReglasResponsable.CountAsync());
            var original=state.Revision;
            state=await service.SaveAsync(1,2,"RF","ENVIO_OPERACION",new(){Revision=state.Revision,ModoResolucion="LISTA",Opciones=[3]},default);
            Assert.Equal(409,(await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>service.SaveAsync(1,2,"RF","ENVIO_OPERACION",new(){Revision=original},default))).StatusCode);
            await Execute(c,"UPDATE dbo.UserRepresentante SET Activo=0 WHERE RepresentanteId=4");
            state=await service.ReadAsync(1,default);
            await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>service.SaveAsync(1,2,"RF","ENVIO_OPERACION",new(){Revision=state.Revision,ModoResolucion="LISTA",Opciones=[3,4]},default));
            Assert.Equal(1,await db.ReglasResponsable.CountAsync());Assert.Equal(1,await db.OpcionesResponsable.CountAsync());
            await Execute(c,"UPDATE dbo.UserRepresentante SET EsAdmin=0 WHERE RepresentanteId=1");
            Assert.Equal(403,(await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>service.ReadAsync(1,default))).StatusCode);
        });
    }
    [LocalDbFact] public async Task AnAbsentExecutorRemainsVisibleButUnavailableAndDisablingTheRuleKeepsHistory()
    {
        await RepresentantesPersistenceTests.WithDatabase(async c=>
        {
            await Setup(c);await using var db=Context(c);var configuration=Configuration(db);var service=new ReglasResponsablesAdministracionService(configuration,Clock);
            var state=await service.ReadAsync(1,default);
            state=await service.SaveAsync(1,2,"RF","ENVIO_ORDEN",new(){Revision=state.Revision},default);
            state=await service.SaveAsync(1,2,"RF","ENVIO_OPERACION",new(){Revision=state.Revision,ModoResolucion="LISTA",Opciones=[3,4]},default);
            await configuration.ChangeAsync(1,new(){Tipo="ausencia",Revision=state.Revision,RepresentanteId=3,MotivoAusenciaId=1,Desde=Clock.GetUtcNow().AddHours(-1),Hasta=Clock.GetUtcNow().AddHours(1)},default);
            state=await service.ReadAsync(1,default);
            var rule=state.Reglas.Single(x=>x.Activo&&x.Accion=="ENVIO_OPERACION");Assert.Equal(2,rule.Opciones.Count);
            Assert.False(rule.Opciones.Single(x=>x.RepresentanteId==3).DisponibleEjecutar);
            var executors=(await configuration.GetAsync(2,"000123","BONO",default)).Titulares[0].Operacion;
            Assert.Equal(4,Assert.Single(executors,x=>x.Disponible).RepresentanteId);
            Assert.Equal("Vacaciones",executors.Single(x=>x.RepresentanteId==3).MotivoNoDisponible);
            state=await service.SaveAsync(1,2,"RF","ENVIO_OPERACION",new(){Revision=state.Revision,ModoResolucion="LISTA",Opciones=[3,4],Activo=false},default);
            Assert.DoesNotContain(state.Reglas,x=>x.Activo&&x.Accion=="ENVIO_OPERACION");
            Assert.Equal(2,state.Reglas.Single(x=>x.ReglaId==rule.ReglaId).Opciones.Count);
        });
    }
    private static async Task Execute(SqlConnection c,string sql){await using var cmd=new SqlCommand(sql,c){CommandTimeout=60};await cmd.ExecuteNonQueryAsync();}
}
