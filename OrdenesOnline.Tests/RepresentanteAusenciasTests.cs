using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using OrdenesOnline.Application.Services;
using OrdenesOnline.Domain.DTO;
using OrdenesOnline.Domain.entities;
using OrdenesOnline.Domain.interfaces;
using OrdenesOnline.Infrastructure.Persistence;
using OrdenesOnline.Infrastructure.Repositories;
using OrdenesOnline.Tests.TestDoubles;
using System.Text.Json;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using OrdenesOnline_API.Features.Authentication;

namespace OrdenesOnline.Tests;

public sealed class RepresentanteAusenciasTests
{
    private const string Revision="AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";
    private sealed class Clock(string utc):TimeProvider
    { public DateTimeOffset Now=DateTimeOffset.Parse(utc);public override DateTimeOffset GetUtcNow()=>Now; }
    private sealed class Store: IRepresentantesConfiguracionRepository
    {
        public ConfiguracionRepresentantes Config=RepresentantesConfiguracionTests.Configuration();
        public List<CambioRepresentante> Saved=[];
        public Store(){Config.Revision=Revision;Config.Motivos=[new(){MotivoAusenciaId=1,Nombre="Vacaciones"}];Config.Usuarios[0]=Config.Usuarios[0] with{EsAdmin=true};}
        public Task<ConfiguracionRepresentantes> ReadAsync(CancellationToken ct)=>Task.FromResult(Config);
        public Task<T> TransactionAsync<T>(bool admin,Func<CancellationToken,Task<T>> action,CancellationToken ct){Assert.True(admin);return action(ct);}
        public Task SaveAsync(int actor,CambioRepresentante c,CancellationToken ct)
        {
            Saved.Add(c);Assert.Equal(actor,c.RepresentanteId);
            if(c.Id==0)Config.Ausencias.Add(new(){AusenciaId=Config.Ausencias.Count+1,RepresentanteId=actor,MotivoAusenciaId=c.MotivoAusenciaId,
                DesdeUtc=c.Desde!.Value.UtcDateTime,HastaUtc=c.Hasta!.Value.UtcDateTime,Detalle=c.Detalle,ModificadoPorId=actor,FechaModificacionUtc=DateTime.UtcNow});
            else Config.Ausencias.Single(x=>x.AusenciaId==c.Id).Cancelada=true;
            Config.Revision=new string('B',64);return Task.CompletedTask;
        }
        public Task<IReadOnlyList<RepresentanteConfiguracionAuditoria>> AuditAsync(CancellationToken ct)=>throw new NotSupportedException();
    }
    [Fact] public async Task TodayUsesLimasDateEvenWhenUtcHasAlreadyChangedDayAndDoesNotDisableTheAccount()
    {
        var store=new Store();var service=new RepresentanteAusenciasService(store,new Clock("2026-11-11T04:30:00Z"));
        var result=await service.CreateMineAsync(2,new(){Revision=Revision,MotivoAusenciaId=1,Periodo="HOY"},default);
        var saved=Assert.Single(store.Saved);Assert.Equal(DateTimeOffset.Parse("2026-11-11T04:30:00Z"),saved.Desde);
        Assert.Equal(DateTimeOffset.Parse("2026-11-11T05:00:00Z"),saved.Hasta);
        Assert.Equal(new DateOnly(2026,11,10),result.HoyLima);Assert.False(result.Disponible);
        Assert.True(store.Config.Usuarios.Single(x=>x.RepresentanteId==2).Activo);
        Assert.Equal("VIGENTE",Assert.Single(result.Ausencias).Estado);
    }
    [Fact] public async Task RangeStartingTodayBeginsAtRegistrationAndDoesNotOverlapAnEarlierAbsenceThatAlreadyEnded()
    {
        var store=new Store();var clock=new Clock("2026-11-16T17:42:13.4567890Z");
        store.Config.Ausencias.Add(new(){AusenciaId=1,RepresentanteId=2,MotivoAusenciaId=1,
            DesdeUtc=new(2026,11,16,5,0,0),HastaUtc=new(2026,11,16,16,0,0)});
        var service=new RepresentanteAusenciasService(store,clock);
        var result=await service.CreateMineAsync(2,new(){Revision=Revision,MotivoAusenciaId=1,Periodo="FECHAS",Desde=new(2026,11,16),Hasta=new(2026,11,18)},default);
        var saved=Assert.Single(store.Saved);
        Assert.Equal(DateTimeOffset.Parse("2026-11-16T17:42:13.456Z"),saved.Desde);
        Assert.Equal(DateTimeOffset.Parse("2026-11-19T05:00:00Z"),saved.Hasta);
        Assert.False(result.Disponible);Assert.Single(result.Ausencias,x=>x.Estado=="VIGENTE");
    }
    [Fact] public async Task LastMillisecondOfLimasDayRemainsAValidNonEmptyInterval()
    {
        var store=new Store();var service=new RepresentanteAusenciasService(store,new Clock("2026-11-17T04:59:59.9999999Z"));
        await service.CreateMineAsync(2,new(){Revision=Revision,MotivoAusenciaId=1,Periodo="HOY"},default);
        var saved=Assert.Single(store.Saved);
        Assert.Equal(DateTimeOffset.Parse("2026-11-17T04:59:59.999Z"),saved.Desde);
        Assert.Equal(DateTimeOffset.Parse("2026-11-17T05:00:00Z"),saved.Hasta);
    }
    [Fact] public async Task SelfServiceUsesTheAuthenticatedIdentityAndIgnoresAForgedRepresentativeId()
    {
        var store=new Store();var service=new RepresentanteAusenciasService(store,new Clock("2026-11-11T14:00:00Z"));
        var controller=new RepresentanteAusenciasController(service){ControllerContext=new ControllerContext{HttpContext=new DefaultHttpContext{
            User=new ClaimsPrincipal(new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub,"2")],"test"))}}};
        var request=JsonSerializer.Deserialize<RegistrarMiAusenciaRequest>($$"""{"Revision":"{{Revision}}","MotivoAusenciaId":1,"Periodo":"HOY","RepresentanteId":3}""")!;
        var response=await controller.Create(request,default);
        Assert.IsType<OkObjectResult>(response.Result);
        Assert.Equal(2,Assert.Single(store.Saved).RepresentanteId);
        Assert.DoesNotContain(store.Config.Ausencias,x=>x.RepresentanteId==3);
    }
    [Fact] public async Task DateRangesIncludeBothDaysAndAdjacentDaysDoNotOverlap()
    {
        var store=new Store();var clock=new Clock("2026-11-11T14:00:00Z");var service=new RepresentanteAusenciasService(store,clock);
        var result=await service.CreateMineAsync(2,new(){Revision=Revision,MotivoAusenciaId=1,Periodo="FECHAS",Desde=new(2026,11,12),Hasta=new(2026,11,14)},default);
        Assert.True(result.Disponible);Assert.Equal("PROGRAMADA",Assert.Single(result.Ausencias).Estado);
        Assert.Equal(DateTimeOffset.Parse("2026-11-15T05:00:00Z"),store.Saved[0].Hasta);
        await service.CreateMineAsync(2,new(){Revision=result.Revision,MotivoAusenciaId=1,Periodo="FECHAS",Desde=new(2026,11,15),Hasta=new(2026,11,15)},default);
        Assert.Equal(2,store.Saved.Count);
        var overlapping=await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>service.CreateMineAsync(2,new(){Revision=store.Config.Revision,MotivoAusenciaId=1,Periodo="FECHAS",Desde=new(2026,11,14),Hasta=new(2026,11,15)},default));
        Assert.Equal(409,overlapping.StatusCode);Assert.Equal(2,store.Saved.Count);
    }
    [Fact] public async Task OwnReadDoesNotExposeOtherPeoplesRecordsAndAdminRegisterRequiresCurrentActiveAdmin()
    {
        var store=new Store();var service=new RepresentanteAusenciasService(store,new Clock("2026-11-11T14:00:00Z"));
        store.Config.Ausencias.Add(new(){AusenciaId=1,RepresentanteId=3,MotivoAusenciaId=1,DesdeUtc=new(2026,11,11,5,0,0),HastaUtc=new(2026,11,12,5,0,0)});
        var own=await service.MineAsync(2,default);Assert.Empty(own.Ausencias);Assert.Equal(2,Assert.Single(own.Representantes).RepresentanteId);
        Assert.Equal(403,(await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>service.RegisterAsync(2,null,null,null,null,default))).StatusCode);
        Assert.Single((await service.RegisterAsync(1,3,new(2026,11,11),new(2026,11,11),"VIGENTE",default)).Ausencias);
        Assert.Empty((await service.RegisterAsync(1,3,new(2026,11,12),null,null,default)).Ausencias);
        store.Config.Usuarios[0]=store.Config.Usuarios[0] with{EsAdmin=false};
        Assert.Equal(403,(await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>service.RegisterAsync(1,null,null,null,null,default))).StatusCode);
        store.Config.Usuarios[1]=store.Config.Usuarios[1] with{Activo=false};
        Assert.Equal(401,(await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>service.MineAsync(2,default))).StatusCode);
    }
    [Fact] public async Task OnlyOwnCurrentOrFutureAbsencesCanBeCancelledAndStaleChangesAreRejected()
    {
        var store=new Store();var service=new RepresentanteAusenciasService(store,new Clock("2026-11-11T14:00:00Z"));
        store.Config.Ausencias=[new(){AusenciaId=1,RepresentanteId=3,MotivoAusenciaId=1,DesdeUtc=new(2026,11,11),HastaUtc=new(2026,11,12)},
            new(){AusenciaId=2,RepresentanteId=2,MotivoAusenciaId=1,DesdeUtc=new(2026,11,9),HastaUtc=new(2026,11,10)}];
        Assert.Equal(404,(await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>service.CancelMineAsync(2,1,new(){Revision=Revision},default))).StatusCode);
        Assert.Equal(409,(await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>service.CancelMineAsync(2,2,new(){Revision=Revision},default))).StatusCode);
        Assert.Equal(409,(await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>service.CreateMineAsync(2,new(){Revision="stale",MotivoAusenciaId=1},default))).StatusCode);
        Assert.Empty(store.Saved);
    }
    [Fact] public async Task OtherRequiresAnExplanationAndOtherMotivesCannotStoreUnrelatedDetails()
    {
        var store=new Store();store.Config.Motivos.Add(new(){MotivoAusenciaId=2,Codigo="OTRO",Nombre="Otro"});
        var service=new RepresentanteAusenciasService(store,new Clock("2026-11-11T14:00:00Z"));
        foreach(var value in new[]{"", "   ", new string('x',501)})
            await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>service.CreateMineAsync(2,new(){Revision=Revision,MotivoAusenciaId=2,Detalle=value},default));
        await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>service.CreateMineAsync(2,new(){Revision=Revision,MotivoAusenciaId=1,Detalle="No corresponde"},default));
        Assert.Empty(store.Saved);
        var result=await service.CreateMineAsync(2,new(){Revision=Revision,MotivoAusenciaId=2,Detalle="  Trámite personal  "},default);
        Assert.Equal("Trámite personal",Assert.Single(result.Ausencias).Detalle);
        Assert.Equal("OTRO",result.Motivos.Single(x=>x.MotivoAusenciaId==2).Codigo);
    }
    [Theory]
    [InlineData("FECHAS","2026-11-10","2026-11-11",1)]
    [InlineData("FECHAS","2026-11-13","2026-11-12",1)]
    [InlineData("HOY",null,null,99)]
    [InlineData("OTRO",null,null,1)]
    [InlineData("HOY","2026-11-11","2026-11-11",1)]
    public async Task InvalidDatesReasonsAndPeriodsAreRejected(string periodo,string? desde,string? hasta,int reason)
    {
        var store=new Store();var service=new RepresentanteAusenciasService(store,new Clock("2026-11-11T14:00:00Z"));
        await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>service.CreateMineAsync(2,new(){Revision=Revision,Periodo=periodo,MotivoAusenciaId=reason,
            Desde=desde is null?null:DateOnly.Parse(desde),Hasta=hasta is null?null:DateOnly.Parse(hasta)},default));Assert.Empty(store.Saved);
    }
    [LocalDbFact] public async Task SelfServicePersistsWithAuditFiltersExecutorsAndExpiresWithoutChangingUserActivo()
    {
        await RepresentantesPersistenceTests.WithDatabase(async connection=>
        {
            await using(var command=connection.CreateCommand())
            {
                command.CommandText=await DatabaseTestScripts.ReadCreate();await command.ExecuteNonQueryAsync();
                command.CommandText="""
                    INSERT dbo.UserRepresentante(Nombre,Dni,Correo_Corporativo,Password,EsAdmin) VALUES('Admin','10000001','admin@seminariosab.com.pe',0x01,1),('Ejecutor','10000002','ejecutor@seminariosab.com.pe',0x02,0),('Titular','10000003','titular@seminariosab.com.pe',0x03,0);
                    INSERT dbo.RepresentanteGestor(RepresentanteId,CodigoGestor,ModificadoPorId) VALUES(3,'000003',1);
                    INSERT dbo.ReglaResponsable(TitularRepresentanteId,TipoRenta,Accion,ModoResolucion,ModificadoPorId) VALUES(3,'RV','ENVIO_ORDEN','TITULAR',1),(3,'RV','ENVIO_OPERACION','LISTA',1);
                    INSERT dbo.ReglaResponsableOpcion VALUES(2,2);
                    """;await command.ExecuteNonQueryAsync();
            }
            var clock=new Clock("2026-11-11T14:00:00Z");
            await using var db=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection.ConnectionString).Options);
            var store=new RepresentantesConfiguracionRepository(db,clock);var service=new RepresentanteAusenciasService(store,clock);
            var reasons=await service.MineAsync(2,default);var reason=reasons.Motivos[0].MotivoAusenciaId;
            var settings=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{{"Representantes:UsarGestoresExplicitos","true"}}).Build();
            var responsibilities=new RepresentantesConfiguracionService(store,new RepresentantesConfiguracionTests.OpersabFake(),new RepresentantesConfiguracionTests.ProposalFake(),settings,clock);
            Assert.Single((await responsibilities.GetAsync(3,"000123","ACCION",default)).Titulares[0].Operacion);
            var created=await service.CreateMineAsync(2,new(){Revision=reasons.Revision,MotivoAusenciaId=reason},default);
            var absence=Assert.Single(created.Ausencias);Assert.False(created.Disponible);
            Assert.Equal(clock.Now,absence.DesdeUtc);
            Assert.Equal(clock.Now.UtcDateTime,await db.AusenciasRepresentante.Select(x=>x.DesdeUtc).SingleAsync());
            var unavailable=Assert.Single((await responsibilities.GetAsync(3,"000123","ACCION",default)).Titulares[0].Operacion);
            Assert.False(unavailable.Disponible);Assert.Equal(reasons.Motivos[0].Nombre,unavailable.MotivoNoDisponible);
            var admin=await service.RegisterAsync(1,2,null,null,"VIGENTE",default);Assert.Single(admin.Ausencias);
            var audit=Assert.Single(await store.AuditAsync(default));Assert.Equal(2,audit.ActorRepresentanteId);Assert.Equal("ausencia",audit.Entidad);
            Assert.DoesNotContain("Password",audit.DespuesJson);
            Assert.Equal(404,(await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>service.CancelMineAsync(3,absence.AusenciaId,new(){Revision=created.Revision},default))).StatusCode);
            clock.Now=DateTimeOffset.Parse("2026-11-12T05:00:00Z");
            Assert.True((await service.MineAsync(2,default)).Disponible);
            Assert.Single((await responsibilities.GetAsync(3,"000123","ACCION",default)).Titulares[0].Operacion);
            var fresh=await service.MineAsync(2,default);
            var future=await service.CreateMineAsync(2,new(){Revision=fresh.Revision,MotivoAusenciaId=reason,Periodo="FECHAS",Desde=new(2026,11,13),Hasta=new(2026,11,14)},default);
            var scheduled=Assert.Single(future.Ausencias,x=>x.Estado=="PROGRAMADA");
            var cancelled=await service.CancelMineAsync(2,scheduled.AusenciaId,new(){Revision=future.Revision},default);
            Assert.Equal("CANCELADA",Assert.Single(cancelled.Ausencias,x=>x.AusenciaId==scheduled.AusenciaId).Estado);
            Assert.True(await db.Representantes.Where(x=>x.RepresentanteId==2).Select(x=>x.Activo).SingleAsync());
            Assert.Equal(3,(await store.AuditAsync(default)).Count);
            var other=cancelled.Motivos.Single(x=>x.Codigo=="OTRO");
            var explained=await service.CreateMineAsync(2,new(){Revision=cancelled.Revision,MotivoAusenciaId=other.MotivoAusenciaId,Detalle="Trámite fuera de oficina"},default);
            Assert.Equal("Trámite fuera de oficina",Assert.Single(explained.Ausencias,x=>x.Estado=="VIGENTE").Detalle);
            Assert.Contains((await service.RegisterAsync(1,2,null,null,null,default)).Ausencias,x=>x.Detalle=="Trámite fuera de oficina");
            Assert.Contains("Trámite fuera de oficina",(await store.AuditAsync(default))[0].DespuesJson.Replace("\\u00E1","á"));
        });
    }
}
