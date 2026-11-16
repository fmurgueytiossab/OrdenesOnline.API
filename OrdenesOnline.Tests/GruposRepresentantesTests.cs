using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using OrdenesOnline.Application.Services;
using OrdenesOnline.Domain.DTO;
using OrdenesOnline.Domain.entities;
using OrdenesOnline.Infrastructure.Persistence;
using OrdenesOnline.Infrastructure.Repositories;
using OrdenesOnline.Tests.TestDoubles;
using System.Text.Json;

namespace OrdenesOnline.Tests;

public sealed class GruposRepresentantesTests
{
    private static GruposRepresentantesService Service(AppDbContext db)=>new(new(new RepresentantesConfiguracionRepository(db,TimeProvider.System),
        new RepresentantesConfiguracionTests.OpersabFake(),new RepresentantesConfiguracionTests.ProposalFake(),new ConfigurationBuilder().Build(),TimeProvider.System));
    private static AppDbContext Context(SqlConnection c)=>new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(c.ConnectionString).Options);
    private static async Task Setup(SqlConnection c)
    {
        await Execute(c,await DatabaseTestScripts.ReadCreate());
        await Execute(c,"""
            INSERT dbo.UserRepresentante(Nombre,Dni,Correo_Corporativo,Password,EsAdmin) VALUES('Admin','10000001','admin@seminariosab.com.pe',0x01,1),('Persona dos','10000002','dos@seminariosab.com.pe',0x02,0),('Persona tres','10000003','tres@seminariosab.com.pe',0x03,0);
            INSERT dbo.RepresentanteGestor(RepresentanteId,CodigoGestor,ModificadoPorId) VALUES(2,'000003',1),(3,'000005',1);
            """);
    }
    [LocalDbFact] public async Task AdminCreatesHierarchyAssignsMembersAndChangesRevokeScopeWithAudit()
    {
        await RepresentantesPersistenceTests.WithDatabase(async c=>
        {
            await Setup(c);await using var db=Context(c);var service=Service(db);
            var state=await service.ReadAsync(1,default);
            state=await service.CreateAsync(1,new(){Revision=state.Revision,Nombre="Equipo"},default);
            var parent=Assert.Single(state.Grupos).GrupoId;
            state=await service.CreateAsync(1,new(){Revision=state.Revision,Nombre="Equipo RV",GrupoPadreId=parent},default);
            var child=state.Grupos.Single(x=>x.Nombre=="Equipo RV").GrupoId;
            state=await service.SaveMemberAsync(1,parent,1,new(){Revision=state.Revision,IncluyeDescendientes=true},default);
            state=await service.SaveMemberAsync(1,child,2,new(){Revision=state.Revision},default);
            state=await service.SaveMemberAsync(1,child,3,new(){Revision=state.Revision},default);
            Assert.Single(state.Grupos.Single(x=>x.GrupoId==parent).Miembros);
            Assert.Equal(2,state.Grupos.Single(x=>x.GrupoId==child).Miembros.Count);
            var store=new RepresentantesConfiguracionRepository(db,TimeProvider.System);var config=await store.ReadAsync(default);
            Assert.Equal(new[]{2,3},CarteraPolicy.Resolve(config,2).Consulta.Order());
            Assert.Equal(new[]{1,2,3},CarteraPolicy.Resolve(config,1).Consulta.Order());
            Assert.DoesNotContain("Dni",JsonSerializer.Serialize(state));Assert.DoesNotContain("Password",JsonSerializer.Serialize(state));
            state=await service.SaveMemberAsync(1,child,3,new(){Revision=state.Revision,Activo=false},default);
            Assert.False(state.Grupos.Single(x=>x.GrupoId==child).Miembros.Single(x=>x.RepresentanteId==3).TieneAcceso);
            Assert.Equal(new[]{2},CarteraPolicy.Resolve(await store.ReadAsync(default),2).Crear.Order());
            state=await service.UpdateAsync(1,parent,new(){Revision=state.Revision,Nombre="Equipo",Activo=false},default);
            Assert.False(state.Grupos.Single(x=>x.GrupoId==child).HabilitadoEnJerarquia);
            Assert.All(state.Grupos.Single(x=>x.GrupoId==child).Miembros,x=>Assert.False(x.TieneAcceso));
            var audit=await store.AuditAsync(default);Assert.Equal(7,audit.Count);Assert.All(audit,x=>Assert.Equal(1,x.ActorRepresentanteId));
        });
    }
    [LocalDbFact] public async Task OnlyCurrentAdminsCanReadOrWriteAndDuplicateCyclesAndStaleRevisionsAreRejected()
    {
        await RepresentantesPersistenceTests.WithDatabase(async c=>
        {
            await Setup(c);await using var db=Context(c);var service=Service(db);var initial=await service.ReadAsync(1,default);
            Assert.Equal(403,(await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>service.ReadAsync(2,default))).StatusCode);
            Assert.Equal(403,(await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>service.CreateAsync(2,new(){Revision=initial.Revision,Nombre="No"},default))).StatusCode);
            var state=await service.CreateAsync(1,new(){Revision=initial.Revision,Nombre="Equipo"},default);var parent=state.Grupos[0].GrupoId;
            Assert.Equal(409,(await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>service.CreateAsync(1,new(){Revision=initial.Revision,Nombre="Obsoleto"},default))).StatusCode);
            Assert.Equal(409,(await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>service.CreateAsync(1,new(){Revision=state.Revision,Nombre=" equipo "},default))).StatusCode);
            state=await service.CreateAsync(1,new(){Revision=state.Revision,Nombre="Subgrupo",GrupoPadreId=parent},default);var child=state.Grupos.Single(x=>x.Nombre=="Subgrupo").GrupoId;
            await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>service.UpdateAsync(1,parent,new(){Revision=state.Revision,Nombre="Equipo",GrupoPadreId=child},default));
            Assert.Equal(403,(await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>service.SaveMemberAsync(2,child,2,new(){Revision=state.Revision},default))).StatusCode);
            await Execute(c,"UPDATE dbo.UserRepresentante SET EsAdmin=0 WHERE RepresentanteId=1");
            Assert.Equal(403,(await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>service.ReadAsync(1,default))).StatusCode);
            await Execute(c,"UPDATE dbo.UserRepresentante SET EsAdmin=1,Activo=0 WHERE RepresentanteId=1");
            Assert.Equal(403,(await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>service.ReadAsync(1,default))).StatusCode);
            Assert.Equal(2,await db.GruposRepresentante.CountAsync());
        });
    }
    [LocalDbFact] public async Task EditingMasterPreservesGlobalConsultationAndDoesNotGrantGlobalOperations()
    {
        await RepresentantesPersistenceTests.WithDatabase(async c=>
        {
            await Setup(c);await using var db=Context(c);var service=Service(db);var state=await service.ReadAsync(1,default);
            state=await service.CreateAsync(1,new(){Revision=state.Revision,Nombre="Master",PuedeConsultarTodosClientes=true},default);
            var group=state.Grupos[0].GrupoId;
            state=await service.SaveMemberAsync(1,group,1,new(){Revision=state.Revision,IncluyeDescendientes=true},default);
            state=await service.UpdateAsync(1,group,new(){Revision=state.Revision,Nombre="Master central"},default);
            Assert.True(Assert.Single(state.Grupos).PuedeConsultarTodosClientes);
            var config=await new RepresentantesConfiguracionRepository(db,TimeProvider.System).ReadAsync(default);
            var scope=CarteraPolicy.Resolve(config,1);Assert.True(scope.ConsultaGlobalClientes);
            Assert.Equal(new[]{1,2,3},scope.Consulta.Order());Assert.Equal(new[]{1},scope.Crear.Order());
            state=await service.SaveMemberAsync(1,group,1,new(){Revision=state.Revision,Activo=false},default);
            Assert.Single(Assert.Single(state.Grupos).Miembros);
            Assert.False(CarteraPolicy.Resolve(await new RepresentantesConfiguracionRepository(db,TimeProvider.System).ReadAsync(default),1).ConsultaGlobalClientes);
        });
    }
    private static async Task Execute(SqlConnection c,string sql){await using var cmd=new SqlCommand(sql,c){CommandTimeout=60};await cmd.ExecuteNonQueryAsync();}
}
