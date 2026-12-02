using Microsoft.Data.SqlClient;
using System.Data;
using System.Text.Json;
using System.Text.RegularExpressions;
using OrdenesOnline.Tests.TestDoubles;
using OrdenesOnline.Tools.Import;

namespace OrdenesOnline.Tests;

public sealed class ConsolidatedUpdateTests
{
    [LocalDbFact]
    public async Task RestoredCopyAddsMissingCancellationAndAuditSchemaAndPreservesExistingData()
    {
        await RepresentantesPersistenceTests.WithDatabase(async db =>
        {
            await Execute(db, await DatabaseTestScripts.ReadCreate());
            await Execute(db, """
                ALTER TABLE dbo.Propuesta DROP CONSTRAINT FK_Propuesta_CanceladoPorRepresentanteId;
                ALTER TABLE dbo.Propuesta DROP COLUMN CanceladoPorRepresentanteId;
                DROP TABLE dbo.PropuestaDocuSignEvento, dbo.RepresentanteAccesoAuditoria;
                INSERT dbo.UserRepresentante(Nombre,Dni,Correo_Corporativo,Password,EsAdmin)
                VALUES('Usuario de la copia','70000007','copia@example.com',0x0102,0);
                INSERT dbo.Propuesta(Fecha_Registro,Nombre_Operador,Correo_Corporativo,Cosabcli,Tipo,Instrumento,
                    Tipo_Orden,Cantidad,Vigencia,Mercado,Estado)
                VALUES(SYSUTCDATETIME(),'Usuario de la copia','copia@example.com','C001','Compra','AAPL',
                    'Mercado',10,'Hoy','BVL','Cancelado');
                """);
            var sql = await ReadDeliveredScript(db, "Update OrdenesOnline.Api.sql");

            Assert.Equal("REVISION_ESQUEMA", await Scalar(db, sql));
            Assert.Equal("", await Scalar(db, "SELECT COL_LENGTH('dbo.Propuesta','CanceladoPorRepresentanteId')"));
            Assert.Equal("0", await Scalar(db, "SELECT COUNT(*) FROM sys.tables WHERE name IN('PropuestaDocuSignEvento','RepresentanteAccesoAuditoria')"));
            Assert.Equal("ESQUEMA_APLICADO", await Scalar(db, Apply(sql)));
            Assert.Equal("4", await Scalar(db, "SELECT COL_LENGTH('dbo.Propuesta','CanceladoPorRepresentanteId')"));
            Assert.Equal("0", await Scalar(db, "SELECT COUNT(*) FROM dbo.PropuestaDocuSignEvento"));
            Assert.Equal("0", await Scalar(db, "SELECT COUNT(*) FROM dbo.RepresentanteAccesoAuditoria"));
            Assert.Equal("1", await Scalar(db, """
                SELECT COUNT(*) FROM dbo.Propuesta WHERE Estado='Cancelado' AND Cantidad=10
                AND CanceladoPorRepresentanteId IS NULL;
                """));
            Assert.Equal("1", await Scalar(db, """
                SELECT COUNT(*) FROM dbo.UserRepresentante WHERE Nombre='Usuario de la copia' AND Password=0x0102 AND EsAdmin=0;
                """));
            Assert.Equal("1", await Scalar(db, "SELECT COUNT(*) FROM dbo.UserRepresentante"));
            Assert.Equal("0", await Scalar(db, "SELECT COUNT(*) FROM dbo.RepresentanteConfiguracionAuditoria"));
            Assert.Equal("0", await Scalar(db, "SELECT COUNT(*) FROM dbo.GrupoRepresentante"));

            await Execute(db, "EXEC sys.sp_rename N'dbo.FK_Propuesta_CanceladoPorRepresentanteId',N'FK_Propuesta_AutorExistente',N'OBJECT';");
            Assert.Equal("AL_DIA", await Scalar(db, Apply(sql)));
            Assert.Equal("1", await Scalar(db, """
                SELECT COUNT(*) FROM sys.foreign_key_columns
                WHERE parent_object_id=OBJECT_ID('dbo.Propuesta')
                  AND parent_column_id=COLUMNPROPERTY(parent_object_id,'CanceladoPorRepresentanteId','ColumnId');
                """));
        });
    }

    [LocalDbFact] public async Task DeliveredConsolidatedFileInstallsTheWholeRosterAndBothAdministratorsOnFreshCreate()
    {
        await RepresentantesPersistenceTests.WithDatabase(async db=>
        {
            await Execute(db,await DatabaseTestScripts.ReadCreate());await Keys(db);
            var sql=await ReadDeliveredScript(db, "Aprovisionamiento integral DATAWEB.sql");
            var start=sql.IndexOf("DECLARE @Lote nvarchar(max)=N'",StringComparison.Ordinal)+"DECLARE @Lote nvarchar(max)=N'".Length;
            var end=sql.IndexOf("';\nDECLARE @HuellaLote",start,StringComparison.Ordinal);
            using var payload=JsonDocument.Parse(sql[start..end].Replace("''","'"));
            var people=payload.RootElement.GetProperty("Personas").EnumerateArray().Where(p=>!p.GetProperty("Excluida").GetBoolean()).ToArray();
            await Execute(db,"""
                CREATE TABLE dbo.sab_personal(codper varchar(4),apepat nvarchar(1000),apemat nvarchar(1000),nombre nvarchar(1000),tidocide char(2),nudocide varchar(15),email nvarchar(1000));
                CREATE TABLE dbo.gestor(gestor varchar(6) PRIMARY KEY,estado char(1));
                CREATE TABLE dbo.clientes(cosabcli varchar(6),tidocide char(2),nudocide varchar(15),gestor varchar(6),estado char(1));
                """);
            foreach(var person in people)
            {
                // Origen simulado del lote entregado; no se consulta OPERSAB real desde esta prueba.
                await using var command=new SqlCommand("INSERT dbo.sab_personal VALUES(@code,@name,N'',N'','02',@dni,@mail);",db);
                command.Parameters.AddWithValue("@code",person.GetProperty("CodigoTrabajador").GetString());
                command.Parameters.AddWithValue("@name",person.GetProperty("Nombre").GetString());
                command.Parameters.AddWithValue("@dni",person.GetProperty("Dni").GetString());
                command.Parameters.AddWithValue("@mail",person.GetProperty("CorreoOrigen").GetString());
                await command.ExecuteNonQueryAsync();
            }
            foreach(var manager in people.SelectMany(p=>p.GetProperty("Gestores").EnumerateArray().Select(g=>g.GetString()!)).Distinct())
            {
                await using var command=new SqlCommand("INSERT dbo.gestor VALUES(@code,'0');",db);
                command.Parameters.AddWithValue("@code",manager);await command.ExecuteNonQueryAsync();
            }
            sql=Regex.Replace(sql,@"DECLARE @OpersabDatabase sysname=N'[^']*';","DECLARE @OpersabDatabase sysname=N'"+db.Database+"';");
            await Execute(db,sql);Assert.Equal("0",await Scalar(db,"SELECT COUNT(*) FROM dbo.UserRepresentante"));
            await Execute(db,Apply(sql));await Execute(db,Apply(sql));
            Assert.Equal("4", await Scalar(db, "SELECT COL_LENGTH('dbo.Propuesta','CanceladoPorRepresentanteId')"));
            Assert.Equal((people.Length+2).ToString(),await Scalar(db,"SELECT COUNT(*) FROM dbo.UserRepresentante"));
            Assert.Equal("2",await Scalar(db,"SELECT COUNT(*) FROM dbo.UserRepresentante WHERE EsAdmin=1 AND Correo_Corporativo IN('fmurgueytio@seminariosab.com.pe','lromero@seminariosab.com.pe')"));
            Assert.Equal("8",await Scalar(db,"SELECT COUNT(*) FROM dbo.GrupoRepresentante"));
            Assert.Equal("164",await Scalar(db,"SELECT COUNT(*) FROM dbo.ReglaResponsable WHERE Activo=1"));
        });
    }

    private static async Task<string> ReadDeliveredScript(SqlConnection db, string fileName)
    {
        var sql = (await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Database", fileName)))
            .Replace("\r\n", "\n");
        var server = await Scalar(db, "SELECT CONVERT(nvarchar(128),SERVERPROPERTY('ServerName'))");
        sql = sql.Replace("DECLARE @ServidorEsperado sysname=N'SvrBD011';",
            "DECLARE @ServidorEsperado sysname=N'" + server.Replace("'", "''") + "';");
        return sql.Replace("DECLARE @BaseDataweb sysname=N'DATAWEB';",
            "DECLARE @BaseDataweb sysname=N'" + db.Database + "';");
    }
    [LocalDbFact] public async Task FreshCreateBootstrapsTwoExplicitAdministratorsOutsideExcelWithoutOldIdsAndPreservesThemOnRetry()
    {
        var path=RepresentantesImportTests.Workbook("12345678","=");
        try
        {
            await RepresentantesPersistenceTests.WithDatabase(async db=>
            {
                await Execute(db,await DatabaseTestScripts.ReadCreate());await Source(db);await Keys(db);
                var report=await new RepresentantesExcelImport(db.ConnectionString,db.ConnectionString).AnalyzeAsync(path,new());
                var sql=await Script(db,report,null,"72372488",[
                    new("Fernando Murgueytio","72372488","fmurgueytio@seminariosab.com.pe"),
                    new("Lorena Romero","72565181","lromero@seminariosab.com.pe")]);
                await Execute(db,sql);Assert.Equal("0",await Scalar(db,"SELECT COUNT(*) FROM dbo.UserRepresentante"));
                Assert.Equal("",await Scalar(db,"SELECT CONVERT(varchar(20),IDENT_CURRENT('dbo.UserRepresentante')) WHERE IDENT_CURRENT('dbo.UserRepresentante')<>1"));
                await Execute(db,Apply(sql));
                Assert.Equal("3",await Scalar(db,"SELECT COUNT(*) FROM dbo.UserRepresentante"));
                Assert.Equal("2",await Scalar(db,"SELECT COUNT(*) FROM dbo.UserRepresentante WHERE EsAdmin=1 AND Activo=1 AND Dni IN('72372488','72565181')"));
                Assert.Equal("0",await Scalar(db,"SELECT COUNT(*) FROM dbo.UserRepresentante WHERE RepresentanteId IN(34,35)"));
                Assert.Equal("0",await Scalar(db,"SELECT COUNT(*) FROM dbo.UserRepresentante WHERE CodigoTrabajador='0001' AND EsAdmin=1"));
                Assert.Equal("2",await Scalar(db,"SELECT COUNT(*) FROM dbo.RepresentanteConfiguracionAuditoria WHERE Entidad='administrador'"));
                await Execute(db,"""
                    SELECT RepresentanteId,Password INTO #PasswordsBefore FROM dbo.UserRepresentante;
                    UPDATE dbo.UserRepresentante SET Nombre='Lorena conservada' WHERE Dni='72565181';
                    """);
                await Execute(db,Apply(sql));
                Assert.Equal("3",await Scalar(db,"SELECT COUNT(*) FROM dbo.UserRepresentante"));
                Assert.Equal("0",await Scalar(db,"SELECT COUNT(*) FROM dbo.UserRepresentante u JOIN #PasswordsBefore p ON p.RepresentanteId=u.RepresentanteId WHERE u.Password<>p.Password"));
                Assert.Equal("Lorena conservada",await Scalar(db,"SELECT Nombre FROM dbo.UserRepresentante WHERE Dni='72565181'"));
                Assert.Equal("2",await Scalar(db,"SELECT COUNT(*) FROM dbo.RepresentanteConfiguracionAuditoria WHERE Entidad='administrador'"));
            });
        }
        finally{File.Delete(path);}
    }

    [LocalDbFact] public async Task AdministratorIdentityConflictRollsBackTheWholeUpdateWithoutReplacingTheAccount()
    {
        var path=RepresentantesImportTests.Workbook("12345678","=");
        try
        {
            await RepresentantesPersistenceTests.WithDatabase(async db=>
            {
                await Execute(db,await DatabaseTestScripts.ReadCreate());await Source(db);await Keys(db);
                await Execute(db,"INSERT dbo.UserRepresentante(Nombre,Dni,Correo_Corporativo,Password,EsAdmin) VALUES('Fernando','72372488','fmurgueytio@seminariosab.com.pe',0x01,1),('Otra identidad','11112222','lromero@seminariosab.com.pe',0x02,0);");
                var report=await new RepresentantesExcelImport(db.ConnectionString,db.ConnectionString).AnalyzeAsync(path,new());
                var sql=await Script(db,report,null,"72372488",[new("Fernando","72372488","fmurgueytio@seminariosab.com.pe"),new("Lorena","72565181","lromero@seminariosab.com.pe")]);
                Assert.Equal(51227,(await Assert.ThrowsAsync<SqlException>(()=>Execute(db,Apply(sql)))).Number);
                Assert.Equal("2",await Scalar(db,"SELECT COUNT(*) FROM dbo.UserRepresentante"));
                Assert.Equal("1",await Scalar(db,"SELECT COUNT(*) FROM dbo.UserRepresentante WHERE Dni='11112222' AND EsAdmin=0"));
                Assert.Equal("0",await Scalar(db,"SELECT COUNT(*) FROM dbo.GrupoRepresentante"));
            });
        }
        finally{File.Delete(path);}
    }
    [LocalDbFact] public async Task OriginalDatabasePreviewsWithoutWritesThenInstallsEverythingAndIsRepeatable()
    {
        var path=RepresentantesImportTests.Workbook("12345678","=",pendingScenario:true);
        try
        {
            await RepresentantesPersistenceTests.WithDatabase(async db=>
            {
                await Legacy(db);await Source(db);await Keys(db);
                await Execute(db,"UPDATE dbo.sab_personal SET nombre=nombre+CHAR(13) WHERE codper='0001'");
                await Execute(db,"""
                    INSERT dbo.UserRepresentante(Nombre,Dni,Correo_Corporativo,Password) VALUES('Admin','60000000','admin@seminariosab.com.pe',0x01),('Persona','12345678','persona @seminariosab.com.pe',0x02),('Fuera del libro','87654321','extra@seminariosab.com.pe',0x03);
                    INSERT dbo.CodeRepresentante VALUES(2,'000991'),(3,'000992');
                    INSERT dbo.clientes VALUES('000991','02','12345678','000314','0'),('000992','02','87654321','006666','0');
                    """);
                await Execute(db,"INSERT dbo.Propuesta(Fecha_Registro,Nombre_Operador,Correo_Corporativo,Cosabcli,Tipo,Instrumento,Tipo_Orden,Cantidad,Vigencia,Mercado) VALUES(SYSUTCDATETIME(),'Historico','historico@example.com','000777','Compra','VALOR','Limite',10,'Hoy','BVL')");
                var resolutions=new ImportResolutions{Aliases=new(){{"Pendiente","0002"},{"Valido","0003"}},CorporateEmails=new(){{3,null}},ConfirmedExistingEmailUpdateRows=[2],
                    PendingPeople=[new(){Fila=3,CodigoTrabajador="0002",DocumentoExcel="23456789",NombreExcel="Persona pendiente",Motivo="Sin correo, dejar pendiente"}],MasterReaderCodes=["0001"]};
                var report=await new RepresentantesExcelImport(db.ConnectionString,db.ConnectionString).AnalyzeAsync(path,resolutions);
                var sql=await Script(db,report,1,"60000000");
                var identity=await Scalar(db,"SELECT IDENT_CURRENT('dbo.UserRepresentante')");
                var preview=new DataSet();
                using(var adapter=new SqlDataAdapter(new SqlCommand(sql,db){CommandTimeout=60}))adapter.Fill(preview);
                var people=preview.Tables.Cast<DataTable>().Single(t=>t.Columns.Contains("EstadoGestores"));
                var newUser=people.Rows.Cast<DataRow>().Single(r=>Convert.ToInt32(r["Fila"])==4);
                Assert.Equal("ALTA_USUARIO_DATAWEB",newUser["Resultado"]);
                Assert.Equal("GESTORES_VERIFICADOS",newUser["EstadoGestores"]);
                Assert.True(Convert.ToInt64(newUser["ClientesActivosPorGestores"])>0);
                Assert.Equal(0,Convert.ToInt32(newUser["ReferenciasPersonalesClientes"]));
                Assert.Equal(identity,await Scalar(db,"SELECT IDENT_CURRENT('dbo.UserRepresentante')"));
                Assert.Equal("0",await Scalar(db,"SELECT COUNT(*) FROM sys.tables WHERE name IN('Token','GrupoRepresentante','RepresentanteGestor','PropuestaDocuSign')"));
                Assert.Equal("persona @seminariosab.com.pe",await Scalar(db,"SELECT Correo_Corporativo FROM dbo.UserRepresentante WHERE RepresentanteId=2"));
                await Execute(db,Apply(sql));
                Assert.Equal("4",await Scalar(db,"SELECT COUNT(*) FROM dbo.UserRepresentante"));
                Assert.Equal("1",await Scalar(db,"SELECT COUNT(*) FROM dbo.UserRepresentante WHERE RepresentanteId=1 AND EsAdmin=1"));
                Assert.Equal("persona@seminariosab.com.pe",await Scalar(db,"SELECT Correo_Corporativo FROM dbo.UserRepresentante WHERE RepresentanteId=2"));
                Assert.Equal("02",await Scalar(db,"SELECT CONVERT(varchar(max),Password,2) FROM dbo.UserRepresentante WHERE RepresentanteId=2"));
                Assert.Equal("1",await Scalar(db,"SELECT COUNT(*) FROM dbo.CodeRepresentante WHERE RepresentanteId=2 AND Cosabcli='000991'"));
                Assert.Equal("1",await Scalar(db,"SELECT COUNT(*) FROM dbo.RepresentanteGestor WHERE RepresentanteId=3 AND CodigoGestor='006666'"));
                Assert.Equal("3",await Scalar(db,"SELECT COUNT(*) FROM dbo.GrupoRepresentante"));
                Assert.Equal("4",await Scalar(db,"SELECT COUNT(*) FROM dbo.RepresentantePerfilRenta"));
                Assert.Equal("7",await Scalar(db,"SELECT COUNT(*) FROM dbo.ReglaResponsable WHERE Activo=1"));
                Assert.Equal("0",await Scalar(db,"SELECT COUNT(*) FROM dbo.ReglaResponsable WHERE TitularRepresentanteId=2 AND TipoRenta='RF' AND Accion='ENVIO_OPERACION'"));
                Assert.Equal("1",await Scalar(db,"SELECT COUNT(*) FROM dbo.Propuesta WHERE PropuestaId=1 AND estado IS NULL AND TitularRepresentanteId IS NULL"));
                Assert.Equal("0",await Scalar(db,"SELECT COUNT(*) FROM dbo.UserRepresentante WHERE Dni='23456789'"));
                Assert.Equal("1",await Scalar(db,"SELECT COUNT(*) FROM dbo.GrupoRepresentanteMiembro m JOIN dbo.GrupoRepresentante g ON g.GrupoId=m.GrupoId WHERE m.RepresentanteId=2 AND g.PuedeConsultarTodosClientes=1"));
                var newPassword=await Scalar(db,"SELECT CONVERT(varchar(max),Password,2) FROM dbo.UserRepresentante WHERE CodigoTrabajador='0003'");
                await Execute(db,Apply(sql));
                Assert.Equal("4",await Scalar(db,"SELECT COUNT(*) FROM dbo.UserRepresentante"));
                Assert.Equal(newPassword,await Scalar(db,"SELECT CONVERT(varchar(max),Password,2) FROM dbo.UserRepresentante WHERE CodigoTrabajador='0003'"));
                Assert.Equal("7",await Scalar(db,"SELECT COUNT(*) FROM dbo.ReglaResponsable WHERE Activo=1"));
                Assert.Equal("2",await Scalar(db,"SELECT COUNT(*) FROM dbo.RepresentanteConfiguracionAuditoria WHERE Entidad='actualizacion_consolidada'"));

                var update = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Database", "Update OrdenesOnline.Api.sql"));
                var configuredTarget = update.Replace("DECLARE @ServidorEsperado sysname=N'SvrBD011';",
                    @"DECLARE @ServidorEsperado sysname=N'OTRO_SERVIDOR\OTRA_INSTANCIA';", StringComparison.Ordinal);
                var wrongTarget = await Assert.ThrowsAsync<SqlException>(() => Execute(db, configuredTarget));
                Assert.Equal(51200, wrongTarget.Number);
                Assert.Contains(@"Destino esperado: servidor OTRO_SERVIDOR\OTRA_INSTANCIA, base DATAWEB.", wrongTarget.Message);
                Assert.Contains($", base {db.Database}.", wrongTarget.Message);
                update = await ReadDeliveredScript(db, "Update OrdenesOnline.Api.sql");
                Assert.Equal("REVISION_ESQUEMA", await Scalar(db, update));
                Assert.Equal("0", await Scalar(db, "SELECT COUNT(*) FROM sys.tables WHERE name IN('PropuestaDocuSignEvento','RepresentanteAccesoAuditoria')"));
                Assert.Equal("ESQUEMA_APLICADO", await Scalar(db, Apply(update)));
                Assert.Equal("AL_DIA", await Scalar(db, Apply(update)));
                Assert.Equal("0", await Scalar(db, "SELECT COUNT(*) FROM dbo.PropuestaDocuSignEvento"));
                Assert.Equal("0", await Scalar(db, "SELECT COUNT(*) FROM dbo.RepresentanteAccesoAuditoria"));
                Assert.Equal("4", await Scalar(db, "SELECT COUNT(*) FROM dbo.UserRepresentante"));

                var installedSchema=await RepresentantesPersistenceTests.Schema(db);
                await RepresentantesPersistenceTests.WithDatabase(async fresh=>
                {
                    await Execute(fresh,await DatabaseTestScripts.ReadCreate());await Source(fresh);
                    Assert.Equal(installedSchema,await RepresentantesPersistenceTests.Schema(fresh));
                });
            });
        }
        finally{File.Delete(path);}
    }
    [LocalDbFact] public async Task InvalidLegacyGestorIdentifiesTheUserAndRollsBackTheWholeUpdate()
    {
        var path=RepresentantesImportTests.Workbook("12345678","=");
        try
        {
            await RepresentantesPersistenceTests.WithDatabase(async db=>
            {
                await Legacy(db);await Source(db);await Keys(db);
                await Execute(db,"""
                    INSERT dbo.UserRepresentante(Nombre,Dni,Correo_Corporativo,Password) VALUES('Admin fuera Excel','60000000','admin@seminariosab.com.pe',0x01);
                    INSERT dbo.CodeRepresentante(RepresentanteId,Cosabcli) VALUES(1,'009999');
                    INSERT dbo.clientes VALUES('009999','02','60000000','999999','0');
                    """);
                var report=await new RepresentantesExcelImport(db.ConnectionString,db.ConnectionString).AnalyzeAsync(path,new());
                var sql=await Script(db,report,1,"60000000");
                foreach(var attempt in new[]{sql,Apply(sql)})
                {
                    var error=await Assert.ThrowsAsync<SqlException>(()=>Execute(db,attempt));
                    Assert.Equal(51213,error.Number);Assert.Contains("Admin fuera Excel",error.Message);
                    Assert.Contains("999999",error.Message);Assert.Contains("CARTERA_FUERA_EXCEL",error.Message);
                    Assert.Equal("0",await Scalar(db,"SELECT COUNT(*) FROM sys.tables WHERE name IN('GrupoRepresentante','Token')"));
                    Assert.Equal("1",await Scalar(db,"SELECT COUNT(*) FROM dbo.UserRepresentante"));
                    Assert.Equal("1",await Scalar(db,"SELECT COUNT(*) FROM dbo.CodeRepresentante WHERE RepresentanteId=1 AND Cosabcli='009999'"));
                }
            });
        }
        finally{File.Delete(path);}
    }
    [LocalDbFact] public async Task AChangedExistingEmailIdentifiesTheConflictAndDoesNotBlockNewUsersAfterExplicitReconciliation()
    {
        var path=RepresentantesImportTests.Workbook("12345678","=",pendingScenario:true);
        try
        {
            await RepresentantesPersistenceTests.WithDatabase(async db=>
            {
                await Legacy(db);await Source(db);await Keys(db);
                await Execute(db,"""
                    INSERT dbo.UserRepresentante(Nombre,Dni,Correo_Corporativo,Password) VALUES('Admin','60000000','admin@seminariosab.com.pe',0x01),('Persona','12345678','persona @seminariosab.com.pe',0x02);
                    """);
                var resolutions=new ImportResolutions{Aliases=new(){{"Pendiente","0002"},{"Valido","0003"}},CorporateEmails=new(){{3,null}},ConfirmedExistingEmailUpdateRows=[2],
                    PendingPeople=[new(){Fila=3,CodigoTrabajador="0002",DocumentoExcel="23456789",NombreExcel="Persona pendiente",Motivo="Mantener pendiente"}]};
                var importer=new RepresentantesExcelImport(db.ConnectionString,db.ConnectionString);
                var report=await importer.AnalyzeAsync(path,resolutions);var sql=await Script(db,report,1,"60000000");
                await Execute(db,"UPDATE dbo.UserRepresentante SET Correo_Corporativo='nuevo@seminariosab.com.pe' WHERE RepresentanteId=2");
                var error=await Assert.ThrowsAsync<SqlException>(()=>Execute(db,Apply(sql)));
                Assert.Equal(51215,error.Number);Assert.Contains("CORREO_CAMBIO_DESPUES_DEL_LOTE",error.Message);
                Assert.Contains("nuevo@seminariosab.com.pe",error.Message);Assert.Contains("persona@seminariosab.com.pe",error.Message);
                Assert.Equal("2",await Scalar(db,"SELECT COUNT(*) FROM dbo.UserRepresentante"));
                Assert.Equal("0",await Scalar(db,"SELECT COUNT(*) FROM sys.tables WHERE name='RepresentanteGestor'"));
                resolutions.CorporateEmails[2]="nuevo@seminariosab.com.pe";
                resolutions.ConfirmedExistingEmailUpdateRows.Remove(2);
                var reconciled=await importer.AnalyzeAsync(path,resolutions);
                Assert.Empty(reconciled.Rows.Where(x=>!x.Excluded).SelectMany(x=>x.Issues));
                var corrected=await Script(db,reconciled,1,"60000000");
                await Execute(db,Apply(corrected));await Execute(db,Apply(corrected));
                Assert.Equal("3",await Scalar(db,"SELECT COUNT(*) FROM dbo.UserRepresentante"));
                Assert.Equal("nuevo@seminariosab.com.pe",await Scalar(db,"SELECT Correo_Corporativo FROM dbo.UserRepresentante WHERE RepresentanteId=2"));
                Assert.Equal("1",await Scalar(db,"SELECT COUNT(*) FROM dbo.UserRepresentante WHERE CodigoTrabajador='0003'"));
            });
        }
        finally{File.Delete(path);}
    }
    [LocalDbFact] public async Task SourceConflictRollsBackSchemaAndDataAndWrongTargetIsRejected()
    {
        var path=RepresentantesImportTests.Workbook("12345678","=");
        try
        {
            await RepresentantesPersistenceTests.WithDatabase(async db=>
            {
                await Legacy(db);await Source(db);await Keys(db);
                await Execute(db,"INSERT dbo.UserRepresentante(Nombre,Dni,Correo_Corporativo,Password) VALUES('Admin','60000000','admin@seminariosab.com.pe',0x01)");
                var report=await new RepresentantesExcelImport(db.ConnectionString,db.ConnectionString).AnalyzeAsync(path,new());
                var sql=await Script(db,report,1,"60000000");
                var wrong=sql.Replace($"DECLARE @BaseDataweb sysname=N'{db.Database}';","DECLARE @BaseDataweb sysname=N'Otra';");
                Assert.Equal(51200,(await Assert.ThrowsAsync<SqlException>(()=>Execute(db,Apply(wrong)))).Number);
                var tampered=sql.Replace("\"NombreExcel\":\"Persona\"","\"NombreExcel\":\"Otra\"");Assert.NotEqual(sql,tampered);
                Assert.Equal(51225,(await Assert.ThrowsAsync<SqlException>(()=>Execute(db,tampered))).Number);
                await Execute(db,"UPDATE dbo.sab_personal SET nudocide='87654321' WHERE codper='0001'");
                Assert.Equal(51212,(await Assert.ThrowsAsync<SqlException>(()=>Execute(db,Apply(sql)))).Number);
                Assert.Equal("0",await Scalar(db,"SELECT COUNT(*) FROM sys.tables WHERE name IN('GrupoRepresentante','Token')"));
                Assert.Equal("0",await Scalar(db,"SELECT COUNT(*) FROM sys.columns WHERE object_id=OBJECT_ID('dbo.UserRepresentante') AND name='CodigoTrabajador'"));
                Assert.Equal("1",await Scalar(db,"SELECT COUNT(*) FROM dbo.UserRepresentante"));
            });
        }
        finally{File.Delete(path);}
    }
    [LocalDbFact] public async Task FreshCreateSupportsExplicitBootstrapFromTheValidatedBatch()
    {
        var path=RepresentantesImportTests.Workbook("12345678","=");
        try
        {
            await RepresentantesPersistenceTests.WithDatabase(async db=>
            {
                await Execute(db,await DatabaseTestScripts.ReadCreate());await Source(db);await Keys(db);
                await Execute(db,"EXEC sys.sp_rename N'dbo.PropuestaDocuSign.FechaCambioEstadoUtc',N'FechaEstadoUtc',N'COLUMN'; ALTER TABLE dbo.PropuestaDocuSign DROP CONSTRAINT CK_PropuestaDocuSign_FirmasRequeridas; ALTER TABLE dbo.PropuestaDocuSign ADD CONSTRAINT CK_PropuestaDocuSign_FirmasRequeridas CHECK(FirmasRequeridas IN(1,2)); ALTER TABLE dbo.PropuestaDocuSignFirmante DROP CONSTRAINT CK_PropuestaDocuSignFirmante_Funcion; ALTER TABLE dbo.PropuestaDocuSignFirmante ADD CONSTRAINT CK_PropuestaDocuSignFirmante_Funcion CHECK(Funcion IN('Cliente','Titular1','Titular2'));");
                var report=await new RepresentantesExcelImport(db.ConnectionString,db.ConnectionString).AnalyzeAsync(path,new(){MasterReaderCodes=["0001"]});
                var sql=await Script(db,report,null,"12345678");
                await Execute(db,sql);Assert.Equal("0",await Scalar(db,"SELECT COUNT(*) FROM dbo.UserRepresentante"));
                await Execute(db,Apply(sql));
                Assert.Equal("1",await Scalar(db,"SELECT COUNT(*) FROM dbo.UserRepresentante WHERE Dni='12345678' AND EsAdmin=1"));
                Assert.Equal("4",await Scalar(db,"SELECT COUNT(*) FROM dbo.ReglaResponsable"));
                Assert.Equal("1",await Scalar(db,"SELECT COUNT(*) FROM dbo.GrupoRepresentante WHERE PuedeConsultarTodosClientes=1"));
                Assert.Equal("1",await Scalar(db,"SELECT COUNT(*) FROM sys.columns WHERE object_id=OBJECT_ID('dbo.PropuestaDocuSign') AND name='FechaCambioEstadoUtc'"));
                Assert.Equal("0",await Scalar(db,"SELECT COUNT(*) FROM sys.columns WHERE object_id=OBJECT_ID('dbo.PropuestaDocuSign') AND name='FechaEstadoUtc'"));
                Assert.Equal("2",await Scalar(db,"SELECT COUNT(*) FROM sys.check_constraints WHERE name IN('CK_PropuestaDocuSign_FirmasRequeridas','CK_PropuestaDocuSignFirmante_Funcion') AND definition LIKE '%3%'"));
            });
        }
        finally{File.Delete(path);}
    }
    private static async Task<string> Script(SqlConnection db,ImportReport report,int? actor,string firstDni,IReadOnlyList<AdministradorInicial>? administrators=null)=>ConsolidatedUpdate.Generate(
        Path.Combine(AppContext.BaseDirectory,"Sql"),report,await Scalar(db,"SELECT CONVERT(nvarchar(128),SERVERPROPERTY('ServerName'))"),db.Database,db.Database,actor,firstDni,administrators);
    private static string Apply(string sql)=>sql.Replace("DECLARE @Aplicar bit=0;","DECLARE @Aplicar bit=1;");
    private static async Task Legacy(SqlConnection db)
    {
        var full=await DatabaseTestScripts.ReadCreate();var marker=full.IndexOf("    -- Requerida por ActionTokenRepository",StringComparison.Ordinal);
        Assert.True(marker>0);await Execute(db,full[..marker]+" COMMIT TRANSACTION; END TRY BEGIN CATCH IF XACT_STATE()<>0 ROLLBACK TRANSACTION; THROW; END CATCH;");
        await Execute(db,"ALTER TABLE dbo.Propuesta DROP COLUMN estado");
    }
    private static async Task Source(SqlConnection db)=>await Execute(db,"""
        CREATE TABLE dbo.sab_personal(codper varchar(4),apepat varchar(30),apemat varchar(30),nombre varchar(30),tidocide char(2),nudocide varchar(15),email varchar(100));
        INSERT dbo.sab_personal VALUES('0001','Apellido','Materno','Persona','02','12345678','persona@seminariosab.com.pe'),('0002','Apellido','Materno','Pendiente','02','23456789','pendiente@example.com'),('0003','Apellido','Materno','Valido','02','34567890','valido@seminariosab.com.pe');
        CREATE TABLE dbo.gestor(gestor varchar(6),estado char(1));INSERT dbo.gestor VALUES('000314','0'),('006666','0');
        CREATE TABLE dbo.clientes(cosabcli varchar(6),tidocide char(2),nudocide varchar(15),gestor varchar(6),estado char(1));
        INSERT dbo.clientes VALUES('000777','02','12345678','000314','0');
        """);
    private static async Task Keys(SqlConnection db)=>await Execute(db,$"CREATE MASTER KEY ENCRYPTION BY PASSWORD='{Guid.NewGuid():N}'; CREATE CERTIFICATE DATAWEB_CERTIFICATE WITH SUBJECT='Consolidated test'; CREATE SYMMETRIC KEY DATAWEB_KEY WITH ALGORITHM=AES_256 ENCRYPTION BY CERTIFICATE DATAWEB_CERTIFICATE;");
    private static async Task Execute(SqlConnection db,string sql){await using var cmd=new SqlCommand(sql,db){CommandTimeout=60};await cmd.ExecuteNonQueryAsync();}
    private static async Task<string> Scalar(SqlConnection db,string sql){await using var cmd=new SqlCommand(sql,db);return Convert.ToString(await cmd.ExecuteScalarAsync())!;}
}
