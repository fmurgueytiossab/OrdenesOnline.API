using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using System.Security.Claims;
using OrdenesOnline_API.Features.Authentication;
using OrdenesOnline.Application.Services;
using OrdenesOnline.Domain.DTO;
using OrdenesOnline.Domain.entities;
using OrdenesOnline.Infrastructure.Persistence;
using OrdenesOnline.Infrastructure.Repositories;
using OrdenesOnline.Tests.TestDoubles;

namespace OrdenesOnline.Tests;

public sealed class RepresentantesPersistenceTests
{
    [LocalDbFact] public async Task RemovingMembershipBlocksOwnPortfolioCreationAndAdminDoesNotBypassTheDatabaseScope()
    {
        await WithDatabase(async connection=>
        {
            await Execute(connection,await DatabaseTestScripts.ReadCreate());await Setup(connection);
            await using var db=Context(connection);
            await using var source=new OpersabDbContext(new DbContextOptionsBuilder<OpersabDbContext>().UseSqlServer(connection.ConnectionString).Options);
            var store=new RepresentantesConfiguracionRepository(db,TimeProvider.System);
            var scope=new RepresentanteClientScopeRepository(db,source,store,Settings());
            Assert.True((await scope.GetAsync(3)).PuedeCrear("000103"));
            await Execute(connection,"UPDATE dbo.UserRepresentante SET EsAdmin=1 WHERE RepresentanteId=3; UPDATE dbo.GrupoRepresentanteMiembro SET Activo=0 WHERE RepresentanteId=3;");
            var readOnly=await scope.GetAsync(3);Assert.Contains("000103",readOnly.Cosabcli);Assert.False(readOnly.PuedeCrear("000103"));
            var responsibilities=new RepresentantesConfiguracionService(store,new OpersabRepresentantesRepository(source),new PropuestaRepository(db),Settings(),TimeProvider.System);
            var choices=await responsibilities.GetAsync(3,"000103","ACCION",default);
            Assert.Equal(CarteraPolicy.GrupoRequerido,Assert.Single(choices.Titulares).Error);
            await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>responsibilities.SaveAsync(3,NewProposal(),new(3,2,5,"Inmediata",choices.Revision),default));
            Assert.Equal("0",await Scalar(connection,"SELECT COUNT(*) FROM dbo.Propuesta"));
            await Execute(connection,"UPDATE dbo.GrupoRepresentanteMiembro SET Activo=1 WHERE RepresentanteId=3;");
            Assert.True((await scope.GetAsync(3)).PuedeCrear("000103"));
        });
    }
    [LocalDbFact] public async Task ExecutionNameIsRemovedAndTrackingReadsTheAssignedAccountName()
    {
        await WithDatabase(async connection=>
        {
            await Execute(connection,await DatabaseTestScripts.ReadCreate());await Setup(connection);
            await Execute(connection,"""
                INSERT dbo.Propuesta(Fecha_Registro,Nombre_Operador,Correo_Corporativo,Cosabcli,Tipo,Instrumento,Tipo_Orden,Cantidad,Vigencia,Mercado,Estado,
                 CreadoPorRepresentanteId,TitularRepresentanteId,ResponsableOrdenRepresentanteId,ResponsableOperacionRepresentanteId,ReglaOrdenId,ReglaOperacionId,TipoRenta,ModalidadReferencia)
                VALUES(SYSUTCDATETIME(),'Persona 2','persona2@seminariosab.com.pe','000103','Compra','ACCION','Mercado',10,'Hoy','BVL','Pendiente',4,3,2,5,1,2,'RV','Inmediata');
                ALTER TABLE dbo.Propuesta ADD NombreResponsableOperacion nvarchar(100) NULL;
                EXEC(N'UPDATE dbo.Propuesta SET NombreResponsableOperacion=N''Nombre antiguo'';');
                DECLARE @check nvarchar(max)=(SELECT definition FROM sys.check_constraints WHERE object_id=OBJECT_ID('dbo.CK_Propuesta_ResponsablesCompletos'));
                ALTER TABLE dbo.Propuesta DROP CONSTRAINT CK_Propuesta_ResponsablesCompletos;
                EXEC(N'ALTER TABLE dbo.Propuesta ADD CONSTRAINT CK_Propuesta_ResponsablesCompletos CHECK ('+@check+N' AND NombreResponsableOperacion IS NOT NULL);');
                """);
            var script=await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory,"Database","Update 20261109 Representantes.sql"));
            await Execute(connection,script);await Execute(connection,script);
            Assert.Equal("0",await Scalar(connection,"SELECT COUNT(*) FROM sys.columns WHERE object_id=OBJECT_ID('dbo.Propuesta') AND name='NombreResponsableOperacion'"));
            Assert.Equal("1",await Scalar(connection,"SELECT COUNT(*) FROM dbo.Propuesta WHERE CreadoPorRepresentanteId=4 AND TitularRepresentanteId=3 AND ResponsableOperacionRepresentanteId=5 AND Estado='Pendiente'"));
            await using var db=Context(connection);
            var tracking=new PropuestaSeguimientoService(new PropuestaSeguimientoRepository(db,new FakeRepresentanteClientScopeRepository(clientCodes:["000103"])));
            Assert.Equal("Persona 5",Assert.Single((await tracking.Get(4,1,20)).Page!.Items).NombreResponsableOperacion);
            await Execute(connection,"UPDATE dbo.UserRepresentante SET Nombre='Ejecutor actualizado',Activo=0 WHERE RepresentanteId=5;");
            Assert.Equal("Ejecutor actualizado",Assert.Single((await tracking.Get(4,1,20)).Page!.Items).NombreResponsableOperacion);
            Assert.Equal("1",await Scalar(connection,"SELECT COUNT(*) FROM sys.check_constraints WHERE name='CK_Propuesta_ResponsablesCompletos' AND is_disabled=0 AND is_not_trusted=0 AND definition NOT LIKE '%NombreResponsableOperacion%'"));
        });
    }
    [LocalDbFact] public async Task RemovingExecutionEmailHandlesThePreviousCheckAndPreservesProposalHistory()
    {
        await WithDatabase(async connection=>
        {
            await Execute(connection,await DatabaseTestScripts.ReadCreate());await Setup(connection);
            await DatabaseTestScripts.InsertProposal(connection,1);
            await Execute(connection,"""
                ALTER TABLE dbo.Propuesta ADD CorreoResponsableOperacion varchar(100) NULL;
                ALTER TABLE dbo.Propuesta ADD NombreResponsableOperacion nvarchar(100) NULL;
                DECLARE @check nvarchar(max)=(SELECT definition FROM sys.check_constraints WHERE object_id=OBJECT_ID('dbo.CK_Propuesta_ResponsablesCompletos'));
                ALTER TABLE dbo.Propuesta DROP CONSTRAINT CK_Propuesta_ResponsablesCompletos;
                EXEC(N'ALTER TABLE dbo.Propuesta ADD CONSTRAINT CK_Propuesta_ResponsablesCompletos CHECK ('+@check+N' AND ((TitularRepresentanteId IS NULL AND CorreoResponsableOperacion IS NULL) OR (TitularRepresentanteId IS NOT NULL AND CorreoResponsableOperacion IS NOT NULL)));');
                """);
            var update=await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory,"Database","Update 20261109 Representantes.sql"));
            await Execute(connection,update);await Execute(connection,update);
            Assert.Equal("0",await Scalar(connection,"SELECT COUNT(*) FROM sys.columns WHERE object_id=OBJECT_ID('dbo.Propuesta') AND name='CorreoResponsableOperacion'"));
            Assert.Equal("0",await Scalar(connection,"SELECT COUNT(*) FROM sys.columns WHERE object_id=OBJECT_ID('dbo.Propuesta') AND name='NombreResponsableOperacion'"));
            Assert.Equal("1",await Scalar(connection,"SELECT COUNT(*) FROM sys.check_constraints WHERE object_id=OBJECT_ID('dbo.CK_Propuesta_ResponsablesCompletos') AND is_disabled=0 AND is_not_trusted=0 AND definition NOT LIKE '%CorreoResponsableOperacion%'"));
            Assert.Equal("1",await Scalar(connection,"SELECT COUNT(*) FROM dbo.Propuesta WHERE PropuestaId=1 AND Nombre_Operador='Prueba' AND estado='Pendiente'"));
            await using var db=Context(connection);
            Assert.NotNull(await new PropuestaRepository(db).GetByIdAsync(1));
        });
    }
    [LocalDbFact] public async Task SimplificationPreservesAdministratorAndDataAndDropsOnlyRepresentativeColumns()
    {
        await WithDatabase(async connection=>
        {
            await Execute(connection,await DatabaseTestScripts.ReadCreate());await Setup(connection);
            var password=await Scalar(connection,"SELECT CONVERT(varchar(max),Password,2) FROM dbo.UserRepresentante WHERE RepresentanteId=1");
            await Execute(connection,"""
                EXEC sys.sp_rename N'dbo.UserRepresentante.EsAdmin',N'EsAdministradorRepresentantes',N'COLUMN';
                ALTER TABLE dbo.UserRepresentante ADD PuedeCrearPropuestas bit NOT NULL DEFAULT(0),PuedeMarcarIngresado bit NOT NULL DEFAULT(0),VersionFila rowversion NOT NULL;
                ALTER TABLE dbo.RepresentanteGestor ADD VersionFila rowversion NOT NULL;
                ALTER TABLE dbo.GrupoRepresentante ADD VersionFila rowversion NOT NULL;
                ALTER TABLE dbo.GrupoRepresentanteMiembro ADD PuedeCrearPropuesta bit NOT NULL DEFAULT(0),PuedeMarcarIngresado bit NOT NULL DEFAULT(0),VersionFila rowversion NOT NULL;
                ALTER TABLE dbo.RepresentantePerfilRenta ADD HabilitadoEjecutar bit NULL,VersionFila rowversion NOT NULL;
                ALTER TABLE dbo.ReglaResponsable ADD VersionFila rowversion NOT NULL;
                ALTER TABLE dbo.RepresentanteAusencia ADD VersionFila rowversion NOT NULL;
                ALTER TABLE dbo.RepresentanteAusencia DROP COLUMN Detalle;
                """);
            var update=await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory,"Database","Update 20261109 Representantes.sql"));
            await Execute(connection,update);await Execute(connection,update);
            Assert.Equal("1",await Scalar(connection,"SELECT CONVERT(int,EsAdmin) FROM dbo.UserRepresentante WHERE RepresentanteId=1"));
            Assert.Equal(password,await Scalar(connection,"SELECT CONVERT(varchar(max),Password,2) FROM dbo.UserRepresentante WHERE RepresentanteId=1"));
            Assert.Equal("0",await Scalar(connection,"SELECT COUNT(*) FROM sys.columns WHERE object_id IN(OBJECT_ID('dbo.UserRepresentante'),OBJECT_ID('dbo.RepresentanteGestor'),OBJECT_ID('dbo.GrupoRepresentante'),OBJECT_ID('dbo.GrupoRepresentanteMiembro'),OBJECT_ID('dbo.RepresentantePerfilRenta'),OBJECT_ID('dbo.ReglaResponsable'),OBJECT_ID('dbo.RepresentanteAusencia')) AND name IN('VersionFila','PuedeCrearPropuestas','PuedeCrearPropuesta','PuedeMarcarIngresado','HabilitadoEjecutar','EsAdministradorRepresentantes')"));
            Assert.Equal("2",await Scalar(connection,"SELECT COUNT(*) FROM sys.columns WHERE object_id IN(OBJECT_ID('dbo.PropuestaDocuSign'),OBJECT_ID('dbo.PropuestaDocuSignFirmante')) AND name='VersionFila'"));
            Assert.Equal("1",await Scalar(connection,"SELECT COUNT(*) FROM sys.columns WHERE object_id=OBJECT_ID('dbo.RepresentanteAusencia') AND name='Detalle' AND is_nullable=1 AND max_length=1000"));
            await using var db=Context(connection);
            var config=await new RepresentantesConfiguracionRepository(db,TimeProvider.System).ReadAsync(default);
            Assert.True(config.Usuarios.Single(x=>x.RepresentanteId==1).EsAdmin);
            Assert.Equal(new[]{3,4},CarteraPolicy.Resolve(config,3).Crear.Order());
            await Execute(connection,"ALTER TABLE dbo.UserRepresentante ADD EsAdministradorRepresentantes bit NOT NULL DEFAULT(0)");
            var conflict=await Assert.ThrowsAsync<SqlException>(()=>Execute(connection,update));
            Assert.Equal(51141,conflict.Number);
        });
    }
    [LocalDbFact] public async Task IncrementalUpdateIsRepeatablePreservesHistoryAndMatchesFreshCreate()
    {
        await WithDatabase(async connection=>
        {
            var full=await DatabaseTestScripts.ReadCreate();var marker=full.IndexOf("    -- Extension Representantes 20261109",StringComparison.Ordinal);
            Assert.True(marker>0);
            var legacy=full[..marker]+full[full.LastIndexOf("    COMMIT TRANSACTION;",StringComparison.Ordinal)..];
            await Execute(connection,legacy);await Execute(connection,await DatabaseTestScripts.ReadSeed());await DatabaseTestScripts.InsertProposal(connection,1);
            await DatabaseTestScripts.InsertProposal(connection,2);await Execute(connection,"UPDATE dbo.Propuesta SET estado=NULL WHERE PropuestaId=2;");
            var prior=await Scalar(connection,"SELECT CONVERT(varchar(max),Password,2) FROM dbo.UserRepresentante WHERE RepresentanteId=1;");
            var update=await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory,"Database","Update 20261109 Representantes.sql"));
            await Execute(connection,update);await Execute(connection,update);
            Assert.Equal(prior,await Scalar(connection,"SELECT CONVERT(varchar(max),Password,2) FROM dbo.UserRepresentante WHERE RepresentanteId=1;"));
            Assert.Equal("2",await Scalar(connection,"SELECT COUNT(*) FROM dbo.CodeRepresentante;"));
            Assert.Equal("4",await Scalar(connection,"SELECT COUNT(*) FROM dbo.MotivoAusencia;"));
            Assert.Equal("1",await Scalar(connection,"SELECT COUNT(*) FROM dbo.Propuesta WHERE CreadoPorRepresentanteId IS NULL AND Nombre_Operador='Prueba' AND estado='Pendiente';"));
            await using(var context=Context(connection))
                Assert.Null((await new PropuestaRepository(context).GetByIdAsync(2))!.Estado);
            var schema=await Schema(connection);
            await WithDatabase(async fresh=>{await Execute(fresh,full);Assert.Equal(schema,await Schema(fresh));});
        });
    }
    [LocalDbFact] public async Task WorkerCodeRenamePreservesExistingValuesAndRejectsAmbiguousSchemas()
    {
        await WithDatabase(async connection=>
        {
            await Execute(connection,await DatabaseTestScripts.ReadCreate());
            await Execute(connection,await DatabaseTestScripts.ReadSeed());
            await Execute(connection,"UPDATE dbo.UserRepresentante SET CodigoTrabajador='0001' WHERE RepresentanteId=1; DROP INDEX UX_UserRepresentante_CodigoTrabajador ON dbo.UserRepresentante; EXEC sys.sp_rename N'dbo.UserRepresentante.CodigoTrabajador',N'CodigoPersonalOpersab',N'COLUMN';");
            await Execute(connection,"CREATE UNIQUE INDEX UX_UserRepresentante_CodigoPersonal ON dbo.UserRepresentante(CodigoPersonalOpersab) WHERE CodigoPersonalOpersab IS NOT NULL;");
            var update=await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory,"Database","Update 20261109 Representantes.sql"));
            await Execute(connection,update);await Execute(connection,update);
            Assert.Equal("0001",await Scalar(connection,"SELECT CodigoTrabajador FROM dbo.UserRepresentante WHERE RepresentanteId=1;"));
            Assert.Equal("0",await Scalar(connection,"SELECT COUNT(*) FROM sys.columns WHERE object_id=OBJECT_ID('dbo.UserRepresentante') AND name='CodigoPersonalOpersab';"));
            Assert.Equal("1",await Scalar(connection,"SELECT COUNT(*) FROM sys.indexes WHERE object_id=OBJECT_ID('dbo.UserRepresentante') AND name='UX_UserRepresentante_CodigoTrabajador';"));
            await using(var context=Context(connection))
                Assert.Equal("0001",(await context.Representantes.AsNoTracking().SingleAsync(x=>x.RepresentanteId==1)).CodigoTrabajador);
            await Execute(connection,"ALTER TABLE dbo.UserRepresentante ADD CodigoPersonalOpersab varchar(4) NULL;");
            var conflict=await Assert.ThrowsAsync<SqlException>(()=>Execute(connection,update));
            Assert.Equal(51140,conflict.Number);
            Assert.Equal("0001",await Scalar(connection,"SELECT CodigoTrabajador FROM dbo.UserRepresentante WHERE RepresentanteId=1;"));
        });
    }
    [LocalDbFact] public async Task ExplicitScopeSupportsMultipleGestoresCodeRepresentanteAndGroupPermissions()
    {
        await WithDatabase(async connection=>
        {
            await Execute(connection,await DatabaseTestScripts.ReadCreate());await Setup(connection);
            await using var db=Context(connection);
            var store=new RepresentantesConfiguracionRepository(db,TimeProvider.System);
            var source=new OpersabDbContext(new DbContextOptionsBuilder<OpersabDbContext>().UseSqlServer(connection.ConnectionString).Options);
            await using var dispose=source;
            var settings=Settings();
            var scope=new RepresentanteClientScopeRepository(db,source,store,settings);
            var result=await scope.GetAsync(3);
            Assert.Equal(new[]{"000003","000004","000005"},result.Gestores.Order());
            Assert.Equal(new[]{"000103","000104","000105"},result.Cosabcli.Order());
            Assert.True(result.PuedeCrear("000103"));Assert.True(result.PuedeCrear("000105"));
            Assert.DoesNotContain("000109",result.Cosabcli);Assert.DoesNotContain("000106",result.Cosabcli);
            Assert.Equal(2,(await new RepresentanteRepository(db).GetByIdAsync(3))!.Cosabcli.Count);
            Assert.Equal(new[]{"000106"},(await scope.GetAsync(5)).Cosabcli);
            var service=new RepresentantesConfiguracionService(store,new OpersabRepresentantesRepository(source),new PropuestaRepository(db),settings,TimeProvider.System);
            var options=await service.GetAsync(3,"000103","ACCION",default);
            var proposal=NewProposal();
            await service.SaveAsync(3,proposal,new(3,2,5,"Inmediata",options.Revision),default);
            db.ChangeTracker.Clear();var saved=await db.Propuestas.SingleAsync();
            Assert.Equal(3,saved.CreadoPorRepresentanteId);Assert.Equal(2,saved.ResponsableOrdenRepresentanteId);Assert.Equal(5,saved.ResponsableOperacionRepresentanteId);
            Assert.Equal("Persona 2",saved.NombreOperador);Assert.Equal("Pendiente",saved.Estado);
            // Probar las consultas reales del catalogo y ambas rentas sin envios externos.
            Assert.Equal("RV",(await new OpersabRepresentantesRepository(source).InstrumentoAsync("ACCION",default)).Renta);
            Assert.Equal("RF",(await new OpersabRepresentantesRepository(source).InstrumentoAsync("BONO",default)).Renta);
            Assert.Equal(4,(await new OpersabRepresentantesRepository(source).GestoresAsync(default)).Count);
        });
    }
    [LocalDbFact] public async Task AdminAuthorizationCyclesAuditAndStaleConfirmationAreEnforced()
    {
        await WithDatabase(async connection=>
        {
            await Execute(connection,await DatabaseTestScripts.ReadCreate());await Setup(connection);
            await using var db=Context(connection);var store=new RepresentantesConfiguracionRepository(db,TimeProvider.System);
            var service=new RepresentantesConfiguracionService(store,new RepresentantesConfiguracionTests.OpersabFake(),new PropuestaRepository(db),Settings(),TimeProvider.System);
            var config=await store.ReadAsync(default);
            var denied=await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>service.ChangeAsync(3,new(){Tipo="grupo",Nombre="No permitido",Revision=config.Revision},default));Assert.Equal(403,denied.StatusCode);
            await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>service.ChangeAsync(1,new(){Tipo="grupo",Id=20,GrupoPadreId=30,Nombre="Ciclo",Revision=config.Revision},default));
            await Assert.ThrowsAsync<SqlException>(()=>Execute(connection,"UPDATE dbo.GrupoRepresentante SET GrupoPadreId=30 WHERE GrupoId=20;"));
            var options=await service.GetAsync(3,"000103","ACCION",default);
            var after=await service.ChangeAsync(1,new(){Tipo="ausencia",RepresentanteId=5,MotivoAusenciaId=config.Motivos[0].MotivoAusenciaId,
                Desde=DateTimeOffset.UtcNow.AddHours(-1),Hasta=DateTimeOffset.UtcNow.AddHours(1),Revision=config.Revision},default);
            Assert.NotEqual(config.Revision,after.Revision);
            Assert.Single(await store.AuditAsync(default));
            await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>service.SaveAsync(3,NewProposal(),new(3,2,5,"Manual",options.Revision),default));
            Assert.False(await db.Propuestas.AnyAsync());
            await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>service.ChangeAsync(1,new(){Tipo="gestor",RepresentanteId=3,CodigoGestor="000003",Revision=config.Revision},default));
        });
    }
    private static IConfiguration Settings()=>new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{{"Representantes:UsarGestoresExplicitos","true"}}).Build();
    [LocalDbFact] public async Task AdministrativePolicyUsesCurrentDatabasePermissionInsteadOfClientClaims()
    {
        await WithDatabase(async connection=>
        {
            await Execute(connection,await DatabaseTestScripts.ReadCreate());await Setup(connection);
            var services=new ServiceCollection();services.AddLogging();
            services.AddDbContext<AppDbContext>(options=>options.UseSqlServer(connection.ConnectionString));
            services.AddAuthorization(options=>options.AddPolicy("AdministrarRepresentantes",policy=>policy.RequireAuthenticatedUser().AddRequirements(new RepresentantesAdminRequirement())));
            services.AddScoped<IAuthorizationHandler,RepresentantesAdminHandler>();
            await using var provider=services.BuildServiceProvider();await using var scope=provider.CreateAsyncScope();
            var auth=scope.ServiceProvider.GetRequiredService<IAuthorizationService>();
            ClaimsPrincipal User(int id)=>new(new ClaimsIdentity([new("sub",id.ToString()),new(ClaimTypes.Role,"Admin")],"Prueba"));
            Assert.True((await auth.AuthorizeAsync(User(1),null,"AdministrarRepresentantes")).Succeeded);
            Assert.False((await auth.AuthorizeAsync(User(3),null,"AdministrarRepresentantes")).Succeeded);
            await Execute(connection,"UPDATE dbo.UserRepresentante SET Activo=0 WHERE RepresentanteId=1");
            Assert.False((await auth.AuthorizeAsync(User(1),null,"AdministrarRepresentantes")).Succeeded);
        });
    }
    [LocalDbFact] public async Task LegacyPortfolioPreparationIsRepeatableAndKeepsAllReferenceAccounts()
    {
        await WithDatabase(async connection=>
        {
            await Execute(connection,await DatabaseTestScripts.ReadCreate());await Setup(connection);
            await Execute(connection,"DELETE dbo.RepresentanteGestor WHERE RepresentanteId=3 AND CodigoGestor='000004';");
            var script=await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory,"Database","Prepare RepresentanteGestor desde CodeRepresentante.sql"));
            script=script.Replace("DECLARE @OpersabDatabase sysname=NULL;",$"DECLARE @OpersabDatabase sysname=N'{connection.Database}';")
                .Replace("DECLARE @ActorRepresentanteId int=NULL;","DECLARE @ActorRepresentanteId int=1;");
            await Execute(connection,script);Assert.Equal("1",await Scalar(connection,"SELECT COUNT(*) FROM dbo.RepresentanteGestor WHERE RepresentanteId=3"));
            script=script.Replace("DECLARE @Aplicar bit=0;","DECLARE @Aplicar bit=1;");
            await Execute(connection,script);await Execute(connection,script);
            Assert.Equal("2",await Scalar(connection,"SELECT COUNT(*) FROM dbo.RepresentanteGestor WHERE RepresentanteId=3"));
            Assert.Equal("2",await Scalar(connection,"SELECT COUNT(*) FROM dbo.CodeRepresentante WHERE RepresentanteId=3"));
        });
    }
    [LocalDbFact] public async Task FirstAdministratorRequiresExplicitProvisioningAndIsNotGrantedByTheMigration()
    {
        await WithDatabase(async connection=>
        {
            await Execute(connection,await DatabaseTestScripts.ReadCreate());await Setup(connection);
            await Execute(connection,"UPDATE dbo.UserRepresentante SET EsAdmin=0");
            var script=await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory,"Database","Provisionar administrador representantes.sql"));
            script=script.Replace("DECLARE @ActorRepresentanteId int=NULL;","DECLARE @ActorRepresentanteId int=1;")
                .Replace("DECLARE @AdministradorRepresentanteId int=NULL;","DECLARE @AdministradorRepresentanteId int=2;");
            await Execute(connection,script);Assert.Equal("0",await Scalar(connection,"SELECT COUNT(*) FROM dbo.UserRepresentante WHERE EsAdmin=1"));
            script=script.Replace("DECLARE @Confirmar bit=0;","DECLARE @Confirmar bit=1;");
            await Execute(connection,script);await Execute(connection,script);
            Assert.Equal("1",await Scalar(connection,"SELECT COUNT(*) FROM dbo.UserRepresentante WHERE EsAdmin=1 AND RepresentanteId=2"));
            Assert.Equal("1",await Scalar(connection,"SELECT COUNT(*) FROM dbo.RepresentanteConfiguracionAuditoria WHERE Entidad='administrador' AND ActorRepresentanteId=1 AND ISJSON(DespuesJson)=1"));
        });
    }
    [LocalDbFact] public async Task ConfirmationLockPreventsAnAbsenceChangeDuringValidationAndPersistence()
    {
        await WithDatabase(async connection=>
        {
            await Execute(connection,await DatabaseTestScripts.ReadCreate());await Setup(connection);
            await using var first=Context(connection);await using var second=Context(connection);
            var reader=new RepresentantesConfiguracionRepository(first,TimeProvider.System);
            var writer=new RepresentantesConfiguracionRepository(second,TimeProvider.System);
            var readEntered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var allowCommit=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var writeEntered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var confirm=reader.TransactionAsync(false,async ct=>{await reader.ReadAsync(ct);readEntered.SetResult();await allowCommit.Task;return true;},default);
            await readEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var change=writer.TransactionAsync(true,async ct=>{writeEntered.SetResult();await writer.ReadAsync(ct);return true;},default);
            try {Assert.NotSame(writeEntered.Task,await Task.WhenAny(writeEntered.Task,Task.Delay(150)));}
            finally{allowCommit.TrySetResult();}
            await Task.WhenAll(confirm,change).WaitAsync(TimeSpan.FromSeconds(10));
        });
    }
    [LocalDbFact] public async Task SourceOwnershipRemainsStableUntilTheConfirmationFinishes()
    {
        await WithDatabase(async connection=>
        {
            await Execute(connection,await DatabaseTestScripts.ReadCreate());await Setup(connection);
            await using var source=new OpersabDbContext(new DbContextOptionsBuilder<OpersabDbContext>().UseSqlServer(connection.ConnectionString).Options);
            var repository=new OpersabRepresentantesRepository(source);
            var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var confirmation=repository.ReadConsistentAsync(async ct=>{Assert.Equal("000003",(await repository.CarteraClienteAsync("000103",ct))?.Gestor);entered.SetResult();await release.Task;return true;},default);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await using var other=new SqlConnection(connection.ConnectionString);await other.OpenAsync();
            var update=Execute(other,"UPDATE dbo.clientes SET gestor='000006' WHERE cosabcli='000103'");
            try {Assert.NotSame(update,await Task.WhenAny(update,Task.Delay(150)));}
            finally{release.TrySetResult();}
            await Task.WhenAll(confirmation,update).WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal("000006",(await repository.CarteraClienteAsync("000103",default))?.Gestor);
        });
    }
    private static Propuesta NewProposal()=>new(){Cosabcli="000103",Instrumento="ACCION",Cantidad=10,Tipo="Compra",TipoOrden="Limite",Precio=1,Vigencia="Hoy",Mercado="BVL"};
    [LocalDbFact] public async Task MasterProvisioningChecksIdentityPreviewsAndIsRepeatable()
    {
        await WithDatabase(async c=>
        {
            await Execute(c,await DatabaseTestScripts.ReadCreate());await Setup(c);
            await Execute(c,"CREATE TABLE dbo.sab_personal(codper varchar(4),tidocide char(2),nudocide varchar(15)); INSERT dbo.sab_personal VALUES('0002','02','10000002'),('0006','02','10000006');");
            var upgrade=await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory,"Database","Update 20261110 Consulta global representantes.sql"));
            await Execute(c,"ALTER TABLE dbo.GrupoRepresentante DROP CONSTRAINT DF_GrupoRepresentante_ConsultaGlobal; ALTER TABLE dbo.GrupoRepresentante DROP COLUMN PuedeConsultarTodosClientes;");
            await Execute(c,upgrade);await Execute(c,upgrade);
            Assert.Equal("0",await Scalar(c,"SELECT COUNT(*) FROM dbo.GrupoRepresentante WHERE PuedeConsultarTodosClientes=1"));
            var script=await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory,"Database","Configurar Master representantes.sql"));
            var server=await Scalar(c,"SELECT CONVERT(nvarchar(128),SERVERPROPERTY('ServerName'))");
            script=script.Replace("DECLARE @ServidorEsperado sysname=NULL;",$"DECLARE @ServidorEsperado sysname=N'{server.Replace("'","''")}';")
                .Replace("DECLARE @BaseDataweb sysname=NULL;",$"DECLARE @BaseDataweb sysname=N'{c.Database}';")
                .Replace("DECLARE @OpersabDatabase sysname=NULL;",$"DECLARE @OpersabDatabase sysname=N'{c.Database}';")
                .Replace("DECLARE @PersonasJson nvarchar(max)=N'[]';","DECLARE @PersonasJson nvarchar(max)=N'[{\"CodigoTrabajador\":\"0002\",\"Dni\":\"10000002\",\"Nombre\":\"Persona 2\"},{\"CodigoTrabajador\":\"0006\",\"Dni\":\"10000006\",\"Nombre\":\"Persona 6\"}]';");
            await Execute(c,script);Assert.Equal("0",await Scalar(c,"SELECT COUNT(*) FROM dbo.GrupoRepresentante WHERE Nombre='Master'"));
            var apply=script.Replace("DECLARE @Aplicar bit=0;","DECLARE @Aplicar bit=1;").Replace("DECLARE @ActorRepresentanteId int=NULL;","DECLARE @ActorRepresentanteId int=1;");
            await Execute(c,"UPDATE dbo.UserRepresentante SET Activo=0 WHERE RepresentanteId=6");
            Assert.Equal(51164,(await Assert.ThrowsAsync<SqlException>(()=>Execute(c,apply))).Number);
            await Execute(c,"UPDATE dbo.UserRepresentante SET Activo=1 WHERE RepresentanteId=6");
            await Execute(c,apply);await Execute(c,apply);
            Assert.Equal("2",await Scalar(c,"SELECT COUNT(*) FROM dbo.GrupoRepresentanteMiembro m JOIN dbo.GrupoRepresentante g ON g.GrupoId=m.GrupoId WHERE g.PuedeConsultarTodosClientes=1 AND m.IncluyeDescendientes=1"));
            await Execute(c,"INSERT dbo.GrupoRepresentanteMiembro(GrupoId,RepresentanteId,ModificadoPorId) SELECT GrupoId,5,1 FROM dbo.GrupoRepresentante WHERE Nombre='Master'");
            Assert.Equal(51166,(await Assert.ThrowsAsync<SqlException>(()=>Execute(c,apply))).Number);
        });
    }
    [LocalDbFact] public async Task GlobalScopeIncludesUnassignedClientsAndRevokesImmediately()
    {
        await WithDatabase(async connection=>
        {
            await Execute(connection,await DatabaseTestScripts.ReadCreate());await Setup(connection);
            await Execute(connection,"UPDATE dbo.GrupoRepresentante SET PuedeConsultarTodosClientes=1 WHERE GrupoId=10; INSERT dbo.clientes VALUES('000701',NULL,'0'),('000702','      ','0'),('000703','999999','0'),('000704',NULL,'9');");
            await Execute(connection,"ALTER TABLE dbo.clientes ADD apepat varchar(50),apemat varchar(50),nombres varchar(50),emailcli varchar(100),nucel varchar(30),fg_mancomunado varchar(1),descli varchar(100); CREATE TABLE dbo.clientes_bloqueos(cosabcli varchar(6),glosa varchar(100));");
            await Execute(connection,"UPDATE dbo.clientes SET nombres='Cliente global',fg_mancomunado='N'; INSERT dbo.clientes_bloqueos VALUES('000701','Bloqueo conservado');");
            await using var db=Context(connection);await using var source=new OpersabDbContext(new DbContextOptionsBuilder<OpersabDbContext>().UseSqlServer(connection.ConnectionString).Options);
            var scope=new RepresentanteClientScopeRepository(db,source,new RepresentantesConfiguracionRepository(db,TimeProvider.System),Settings());
            var result=await scope.GetAsync(1);
            Assert.True(result.ConsultaGlobalClientes);
            Assert.Contains("000701",result.Cosabcli);Assert.Contains("000702",result.Cosabcli);Assert.Contains("000703",result.Cosabcli);
            Assert.DoesNotContain("000704",result.Cosabcli);
            Assert.True(result.PuedeCrear("000701"));
            Assert.True(result.PuedeCrear("000702"));
            Assert.False(result.PuedeCrear("000703"));
            Assert.False(result.PuedeCrear("000704"));
            Assert.False(result.PuedeIngresar("000703"));
            var portfolios = new OpersabRepresentantesRepository(source);
            Assert.Null(Assert.IsType<CarteraClienteDTO>(await portfolios.CarteraClienteAsync("000701", default)).Gestor);
            Assert.Equal("", (await portfolios.CarteraClienteAsync("000702", default))?.Gestor);
            Assert.Null(await portfolios.CarteraClienteAsync("000704", default));
            Assert.Null(await portfolios.CarteraClienteAsync("000705", default));
            var search=new ClienteService(new ClienteRepository(source),scope);
            var found=await search.Search(1,"Cliente global",50);
            Assert.Equal(ClienteSearchStatus.Success,found.Status);
            Assert.Contains(found.Items!,x=>x.Cosabcli=="000701"&&x.BloqueoMotivo=="Bloqueo conservado");
            Assert.Contains(found.Items!,x=>x.Cosabcli=="000702");Assert.Contains(found.Items!,x=>x.Cosabcli=="000703");
            Assert.DoesNotContain(found.Items!,x=>x.Cosabcli=="000704");
            var restricted = await scope.GetAsync(3);
            Assert.False(restricted.ConsultaGlobalClientes);
            Assert.False(restricted.PuedeCrear("000701"));
            await Execute(connection,"UPDATE dbo.GrupoRepresentanteMiembro SET Activo=0 WHERE GrupoId=10 AND RepresentanteId=1");
            var revoked = await scope.GetAsync(1);
            Assert.False(revoked.ConsultaGlobalClientes);
            Assert.False(revoked.PuedeCrear("000701"));
        });
    }
    private static AppDbContext Context(SqlConnection c)=>new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(c.ConnectionString).Options);
    private static async Task Setup(SqlConnection c)
    {
        await Execute(c,"""
            SET IDENTITY_INSERT dbo.UserRepresentante ON;
            INSERT dbo.UserRepresentante(RepresentanteId,Nombre,Correo_Corporativo,Dni,Password,EsAdmin) VALUES
             (1,'Persona 1','persona1@seminariosab.com.pe','10000001',0x01,1),(2,'Persona 2','persona2@seminariosab.com.pe','10000002',0x01,0),
             (3,'Persona 3','persona3@seminariosab.com.pe','10000003',0x01,0),(4,'Persona 4','persona4@seminariosab.com.pe','10000004',0x01,0),
             (5,'Persona 5','persona5@seminariosab.com.pe','10000005',0x01,0),(6,'Persona 6','persona6@seminariosab.com.pe','10000006',0x01,0);
            SET IDENTITY_INSERT dbo.UserRepresentante OFF;
            INSERT dbo.CodeRepresentante VALUES(3,'000203'),(3,'000204');
            INSERT dbo.RepresentanteGestor(RepresentanteId,CodigoGestor,ModificadoPorId) VALUES(3,'000003',1),(3,'000004',1),(4,'000005',1),(5,'000006',1);
            SET IDENTITY_INSERT dbo.GrupoRepresentante ON;
            INSERT dbo.GrupoRepresentante(GrupoId,Nombre,GrupoPadreId,ModificadoPorId) VALUES(10,'Direccion',NULL,1),(20,'A',10,1),(30,'A1',20,1),(40,'B',10,1);
            SET IDENTITY_INSERT dbo.GrupoRepresentante OFF;
            INSERT dbo.GrupoRepresentanteMiembro(GrupoId,RepresentanteId,IncluyeDescendientes,ModificadoPorId) VALUES(10,1,1,1),(20,2,1,1),(30,3,0,1),(30,4,0,1),(40,5,0,1);
            INSERT dbo.ReglaResponsable(TitularRepresentanteId,TipoRenta,Accion,ModoResolucion,ModificadoPorId) VALUES(3,'RV','ENVIO_ORDEN','LISTA',1),(3,'RV','ENVIO_OPERACION','LISTA',1);
            INSERT dbo.ReglaResponsableOpcion VALUES(1,2),(2,5),(2,6);
            CREATE TABLE dbo.clientes(cosabcli varchar(6) PRIMARY KEY,gestor varchar(6),estado char(1));
            INSERT dbo.clientes VALUES('000103','000003','0'),('000104','000004','0'),('000105','000005','0'),('000106','000006','0'),('000109','000003','9'),('000203','000003','9'),('000204','000004','9');
            CREATE TABLE dbo.valores(cosabval varchar(6) PRIMARY KEY,mnemo varchar(50),tival varchar(2),estado char(1));
            INSERT dbo.valores VALUES('000001','ACCION','1','0'),('000002','BONO','9','0');
            CREATE TABLE dbo.gestor(gestor varchar(6),nombre varchar(50),estado char(1));
            INSERT dbo.gestor VALUES('000003','Gestor tres','0'),('000004','Gestor cuatro','0'),('000005','Gestor cinco','0'),('000006','Gestor seis','0');
            """);
    }
    internal static async Task<string> Schema(SqlConnection c)
    {
        await using var cmd=new SqlCommand("""
            SELECT Definicion FROM (
             SELECT 'COLUMN:'+t.name+'.'+c.name+':'+TYPE_NAME(c.user_type_id)+':'+CONVERT(varchar(10),c.max_length)+':'+CONVERT(varchar(1),c.is_nullable) Definicion
             FROM sys.tables t JOIN sys.columns c ON t.object_id=c.object_id
             UNION ALL SELECT 'CHECK:'+OBJECT_NAME(parent_object_id)+':'+definition FROM sys.check_constraints
             UNION ALL SELECT 'DEFAULT:'+OBJECT_NAME(parent_object_id)+':'+COL_NAME(parent_object_id,parent_column_id)+':'+definition FROM sys.default_constraints
             UNION ALL SELECT 'FK:'+OBJECT_NAME(f.parent_object_id)+':'+COL_NAME(fc.parent_object_id,fc.parent_column_id)+':'+OBJECT_NAME(f.referenced_object_id)+':'+COL_NAME(fc.referenced_object_id,fc.referenced_column_id)
             FROM sys.foreign_keys f JOIN sys.foreign_key_columns fc ON f.object_id=fc.constraint_object_id
             UNION ALL SELECT 'INDEX:'+OBJECT_NAME(i.object_id)+':'+ISNULL(i.name,'')+':'+CONVERT(varchar(1),i.is_unique)+':'+c.name+':'+CONVERT(varchar(3),ic.key_ordinal)+':'+ISNULL(i.filter_definition,'')
             FROM sys.indexes i JOIN sys.index_columns ic ON i.object_id=ic.object_id AND i.index_id=ic.index_id JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE i.is_hypothetical=0
            ) s ORDER BY Definicion
            """,c);
        await using var r=await cmd.ExecuteReaderAsync();var rows=new List<string>();while(await r.ReadAsync())rows.Add(r.GetString(0));return string.Join('\n',rows);
    }
    private static async Task<string> Scalar(SqlConnection c,string sql){await using var cmd=new SqlCommand(sql,c);return Convert.ToString(await cmd.ExecuteScalarAsync())!;}
    private static async Task Execute(SqlConnection c,string sql){await using var cmd=new SqlCommand(sql,c){CommandTimeout=30};await cmd.ExecuteNonQueryAsync();}
    internal static async Task WithDatabase(Func<SqlConnection,Task> run)
    {
        var name="OrdenesOnline_RepresentantesTest_"+Guid.NewGuid().ToString("N");
        var b=new SqlConnectionStringBuilder{DataSource=@"(localdb)\MSSQLLocalDB",InitialCatalog="master",IntegratedSecurity=true,Encrypt=false,Pooling=false};
        await using var master=new SqlConnection(b.ConnectionString);await master.OpenAsync();await Execute(master,$"CREATE DATABASE [{name}]");
        try {b.InitialCatalog=name;await using var c=new SqlConnection(b.ConnectionString);await c.OpenAsync();await run(c);}
        finally{await Execute(master,$"ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{name}];");}
    }
}
