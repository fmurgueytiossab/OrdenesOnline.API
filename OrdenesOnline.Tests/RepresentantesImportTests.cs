using System.IO.Compression;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using OrdenesOnline.Tests.TestDoubles;
using OrdenesOnline.Tools.Import;
using System.Text.Json;

namespace OrdenesOnline.Tests;

public sealed class RepresentantesImportTests
{
    [LocalDbFact] public async Task PendingPersonKeepsTheConfirmedCorporateEmailWithoutInventingMissingPersonalData()
    {
        var path=Workbook("12345678","=");
        try
        {
            await RepresentantesPersistenceTests.WithDatabase(async db=>
            {
                await Setup(db,"12345678","persona@seminariosab.com.pe");
                await Execute(db,"DELETE dbo.sab_personal WHERE codper='0001'");
                var resolutions=new ImportResolutions{CorporateEmails=new(){{2,"confirmado@seminariosab.com.pe"}},
                    PendingPeople=[new(){Fila=2,CodigoTrabajador="0001",DocumentoExcel="12345678",NombreExcel="Persona",Motivo="Mantener en stand by"}]};
                var report=await new RepresentantesExcelImport(db.ConnectionString,db.ConnectionString).AnalyzeAsync(path,resolutions);
                var person=Assert.Single(report.Rows);Assert.True(person.Excluded);
                Assert.Equal("PENDIENTE_EXCLUIDO",person.Status);
                Assert.Equal("confirmado@seminariosab.com.pe",person.PendingData!.CorreoCorporativo);
                Assert.Null(person.PendingData.Dni);
                Assert.Equal("1",await Scalar(db,"SELECT COUNT(*) FROM dbo.UserRepresentante"));
            });
        }
        finally{File.Delete(path);}
    }
    [LocalDbFact] public async Task ExplicitEmailCorrectionKeepsTheExistingIdentityAndPassword()
    {
        var path=Workbook("12345678","=");
        try
        {
            await RepresentantesPersistenceTests.WithDatabase(async db=>
            {
                await Setup(db,"12345678","persona@seminariosab.com.pe");
                await Execute(db,"INSERT dbo.UserRepresentante(Nombre,Dni,Correo_Corporativo,Password) VALUES('Persona','12345678','persona @seminariosab.com.pe',0x02)");
                var tool=new RepresentantesExcelImport(db.ConnectionString,db.ConnectionString);
                var resolutions=new ImportResolutions{ConfirmedExistingEmailUpdateRows=[2]};
                var report=await tool.AnalyzeAsync(path,new());Assert.Contains(Assert.Single(report.Rows).Issues,x=>x.Contains("correo diferente"));
                await Execute(db,"INSERT dbo.UserRepresentante(Nombre,Dni,Correo_Corporativo,Password) VALUES('Otra identidad','87654321','persona@seminariosab.com.pe',0x03)");
                report=await tool.AnalyzeAsync(path,resolutions);
                await Assert.ThrowsAsync<InvalidOperationException>(()=>tool.ApplyAsync(path,resolutions,report.Fingerprint,1));
                await Execute(db,"DELETE dbo.UserRepresentante WHERE Dni='87654321'");
                report=await tool.AnalyzeAsync(path,resolutions);Assert.True(Assert.Single(report.Rows).UpdateExistingEmail);Assert.Empty(report.Rows[0].Issues);
                await tool.ApplyAsync(path,resolutions,report.Fingerprint,1);
                Assert.Equal("persona@seminariosab.com.pe",await Scalar(db,"SELECT Correo_Corporativo FROM dbo.UserRepresentante WHERE RepresentanteId=2"));
                Assert.Equal("02",await Scalar(db,"SELECT CONVERT(varchar(10),Password,2) FROM dbo.UserRepresentante WHERE RepresentanteId=2"));
                Assert.Equal("persona @seminariosab.com.pe",await Scalar(db,"SELECT JSON_VALUE(DespuesJson,'$.EmailCorrections[0].PreviousEmail') FROM dbo.RepresentanteConfiguracionAuditoria WHERE Entidad='importacion'"));
                report=await tool.AnalyzeAsync(path,resolutions);Assert.False(report.Rows[0].UpdateExistingEmail);
                await tool.ApplyAsync(path,resolutions,report.Fingerprint,1);
                Assert.Equal("2",await Scalar(db,"SELECT COUNT(*) FROM dbo.UserRepresentante"));
            });
        }
        finally{File.Delete(path);}
    }
    [LocalDbFact] public async Task DeclaredPendingPersonIsUntouchedAndDependentListIsDeferredAsAWhole()
    {
        var path=Workbook("12345678","=",pendingScenario:true);
        try
        {
            await RepresentantesPersistenceTests.WithDatabase(async db=>
            {
                await Setup(db,"12345678","persona@seminariosab.com.pe");
                await Execute(db,"""
                    INSERT dbo.sab_personal VALUES('0002','Apellido','Materno','Pendiente','02','23456789','pendiente@example.com'),('0003','Apellido','Materno','Valido','02','34567890','valido@seminariosab.com.pe');
                    INSERT dbo.UserRepresentante(Nombre,Dni,Correo_Corporativo,Password) VALUES('Persona','12345678','persona@seminariosab.com.pe',0x02),('Pendiente','23456789','pendiente @seminariosab.com.pe',0x03),('Valido','34567890','valido@seminariosab.com.pe',0x04);
                    """);
                var tool=new RepresentantesExcelImport(db.ConnectionString,db.ConnectionString);
                var resolutions=new ImportResolutions{Aliases=new(){{"Pendiente","0002"},{"Valido","0003"}},CorporateEmails=new(){{3,null}},
                    PendingPeople=[new(){Fila=3,CodigoTrabajador="0002",DocumentoExcel="23456789",NombreExcel="Persona pendiente",Motivo="Correo pendiente; continuar con los demas"}]};
                var report=await tool.AnalyzeAsync(path,resolutions);
                var pending=Assert.Single(report.Rows,x=>x.Excluded);Assert.Null(pending.PendingData!.CorreoCorporativo);Assert.Equal("",pending.Email);
                Assert.Equal("PENDIENTE_EXCLUIDO",pending.Status);Assert.Empty(report.Rows.Where(x=>!x.Excluded).SelectMany(x=>x.Issues));
                Assert.Equal("RF:ENVIO_OPERACION",Assert.Single(report.DeferredRules).Rule);
                await Execute(db,"INSERT dbo.ReglaResponsable(TitularRepresentanteId,TipoRenta,Accion,ModoResolucion,ModificadoPorId) VALUES(2,'RF','ENVIO_OPERACION','TITULAR',1)");
                await Assert.ThrowsAsync<InvalidOperationException>(()=>tool.ApplyAsync(path,resolutions,report.Fingerprint,1));
                await Execute(db,"DELETE dbo.ReglaResponsable WHERE TitularRepresentanteId=2");
                await tool.ApplyAsync(path,resolutions,report.Fingerprint,1);
                Assert.Equal("0",await Scalar(db,"SELECT COUNT(*) FROM dbo.ReglaResponsable WHERE TitularRepresentanteId=2 AND TipoRenta='RF' AND Accion='ENVIO_OPERACION'"));
                Assert.Equal("7",await Scalar(db,"SELECT COUNT(*) FROM dbo.ReglaResponsable WHERE Activo=1"));
                Assert.Equal("pendiente @seminariosab.com.pe",await Scalar(db,"SELECT Correo_Corporativo FROM dbo.UserRepresentante WHERE RepresentanteId=3"));
                Assert.Equal("0",await Scalar(db,"SELECT COUNT(*) FROM dbo.UserRepresentante WHERE RepresentanteId=3 AND CodigoTrabajador IS NOT NULL"));
                Assert.Equal("0",await Scalar(db,"SELECT COUNT(*) FROM dbo.GrupoRepresentanteMiembro WHERE RepresentanteId=3"));
                Assert.Equal("3",await Scalar(db,"SELECT JSON_VALUE(DespuesJson,'$.PendingPeople[0].Row') FROM dbo.RepresentanteConfiguracionAuditoria WHERE Entidad='importacion'"));
                var again=await tool.AnalyzeAsync(path,resolutions);await tool.ApplyAsync(path,resolutions,again.Fingerprint,1);
                Assert.Equal("7",await Scalar(db,"SELECT COUNT(*) FROM dbo.ReglaResponsable WHERE Activo=1"));
            });
        }
        finally{File.Delete(path);}
    }
    [Fact] public void OfficesAndSubgroupsHaveExplicitParentsUnderMaster()
    {
        var groups=RepresentantesExcelImport.BuildGroups([
            new(){Office="Oficina Onyx",Group="Onyx RV - A"},new(){Office="Oficina Onyx",Group="Onyx RV - B"},
            new(){Office="Mesa de Negociacion"},new(){Office="Oficina Principal"}]);
        Assert.Equal(6,groups.Count);Assert.True(groups.Single(x=>x.Name=="Master").GlobalRead);
        Assert.Equal("Master",groups.Single(x=>x.Name=="Oficina Onyx").Parent);
        Assert.Equal("Oficina Onyx",groups.Single(x=>x.Name=="Onyx RV - A").Parent);
        Assert.Throws<InvalidOperationException>(()=>RepresentantesExcelImport.BuildGroups([
            new(){Office="Oficina A",Group="Repetido"},new(){Office="Oficina B",Group="Repetido"}]));
    }
    [LocalDbFact] public async Task ImportBuildsHierarchyAndOnlyExplicitMasterMembershipGetsGlobalRead()
    {
        var path=Workbook("12345678","=");
        try
        {
            await RepresentantesPersistenceTests.WithDatabase(async db=>
            {
                await Setup(db,"12345678","persona@seminariosab.com.pe");
                await Execute(db,"INSERT dbo.UserRepresentante(Nombre,Dni,Correo_Corporativo,Password) VALUES('Persona','12345678','persona@seminariosab.com.pe',0x01)");
                var tool=new RepresentantesExcelImport(db.ConnectionString,db.ConnectionString);
                var resolutions=new ImportResolutions{MasterReaderCodes=["0001"]};
                var report=await tool.AnalyzeAsync(path,resolutions);Assert.Empty(Assert.Single(report.Rows).Issues);
                await Execute(db,"INSERT dbo.GrupoRepresentante(Nombre,ModificadoPorId) VALUES('Master',1); INSERT dbo.GrupoRepresentanteMiembro(GrupoId,RepresentanteId,ModificadoPorId) SELECT GrupoId,1,1 FROM dbo.GrupoRepresentante WHERE Nombre='Master'");
                Assert.Equal(51166,(await Assert.ThrowsAsync<SqlException>(()=>tool.ApplyAsync(path,resolutions,report.Fingerprint,1))).Number);
                Assert.Equal("0",await Scalar(db,"SELECT CONVERT(varchar(1),PuedeConsultarTodosClientes) FROM dbo.GrupoRepresentante WHERE Nombre='Master'"));
                await Execute(db,"DELETE m FROM dbo.GrupoRepresentanteMiembro m JOIN dbo.GrupoRepresentante g ON g.GrupoId=m.GrupoId WHERE g.Nombre='Master' AND m.RepresentanteId=1");
                await tool.ApplyAsync(path,resolutions,report.Fingerprint,1);
                report=await tool.AnalyzeAsync(path,resolutions);await tool.ApplyAsync(path,resolutions,report.Fingerprint,1);
                Assert.Equal("3",await Scalar(db,"SELECT COUNT(*) FROM dbo.GrupoRepresentante"));
                Assert.Equal("1",await Scalar(db,"SELECT COUNT(*) FROM dbo.GrupoRepresentante c JOIN dbo.GrupoRepresentante p ON p.GrupoId=c.GrupoPadreId WHERE c.Nombre='Equipo prueba' AND p.Nombre='Oficina prueba'"));
                Assert.Equal("1",await Scalar(db,"SELECT COUNT(*) FROM dbo.GrupoRepresentanteMiembro m JOIN dbo.GrupoRepresentante g ON g.GrupoId=m.GrupoId WHERE g.PuedeConsultarTodosClientes=1 AND m.RepresentanteId=2 AND m.IncluyeDescendientes=1"));
                Assert.Equal("0",await Scalar(db,"SELECT COUNT(*) FROM dbo.GrupoRepresentanteMiembro m JOIN dbo.GrupoRepresentante g ON g.GrupoId=m.GrupoId WHERE g.Nombre='Oficina prueba'"));
            });
        }
        finally{File.Delete(path);}
    }
    [LocalDbFact] public async Task ValidatedImportCreatesOneIdentityPreservesAccountsAndIsRepeatable()
    {
        var path=Workbook("12345678","=");
        try
        {
            var invalid=Workbook("12345678","=",false);
            try {Assert.Throws<InvalidOperationException>(()=>RepresentantesExcelImport.ReadExcel(invalid));}
            finally {File.Delete(invalid);}
            await RepresentantesPersistenceTests.WithDatabase(async db=>
            {
                await Setup(db,"12345678","persona@seminariosab.com.pe");
                await Execute(db,$"CREATE MASTER KEY ENCRYPTION BY PASSWORD='{Guid.NewGuid():N}'; CREATE CERTIFICATE DATAWEB_CERTIFICATE WITH SUBJECT='Import test'; CREATE SYMMETRIC KEY DATAWEB_KEY WITH ALGORITHM=AES_256 ENCRYPTION BY CERTIFICATE DATAWEB_CERTIFICATE;");
                var importer=new RepresentantesExcelImport(db.ConnectionString,db.ConnectionString);
                var first=await importer.AnalyzeAsync(path,new());Assert.Equal("ALTA",Assert.Single(first.Rows).Status);
                Assert.EndsWith(db.Database,first.OpersabTarget);Assert.EndsWith(db.Database,first.DatawebTarget);
                await RepresentantesPersistenceTests.WithDatabase(async other=>
                {
                    await Setup(other,"12345678","persona@seminariosab.com.pe");
                    var alternate=new RepresentantesExcelImport(other.ConnectionString,other.ConnectionString);
                    var report=await alternate.AnalyzeAsync(path,new());
                    Assert.Equal(JsonSerializer.Serialize(first.Rows),JsonSerializer.Serialize(report.Rows));
                    Assert.NotEqual(first.Fingerprint,report.Fingerprint);
                    await Assert.ThrowsAsync<InvalidOperationException>(()=>alternate.ApplyAsync(path,new(),first.Fingerprint,1));
                    Assert.Equal("1",await Scalar(other,"SELECT COUNT(*) FROM dbo.UserRepresentante"));
                });
                await Assert.ThrowsAsync<InvalidOperationException>(()=>importer.ApplyAsync(path,new(),first.Fingerprint,999));
                await importer.ApplyAsync(path,new(),first.Fingerprint,1);
                var password=await Scalar(db,"SELECT CONVERT(varchar(max),Password,2) FROM dbo.UserRepresentante WHERE CodigoTrabajador='0001'");
                var second=await importer.AnalyzeAsync(path,new());Assert.Equal("EXISTENTE",Assert.Single(second.Rows).Status);
                await importer.ApplyAsync(path,new(),second.Fingerprint,1);
                Assert.Equal("2",await Scalar(db,"SELECT COUNT(*) FROM dbo.UserRepresentante"));
                Assert.Equal("1",await Scalar(db,"SELECT COUNT(*) FROM dbo.CodeRepresentante"));
                Assert.Equal("1",await Scalar(db,"SELECT COUNT(*) FROM dbo.RepresentanteGestor"));
                Assert.Equal("4",await Scalar(db,"SELECT COUNT(*) FROM dbo.ReglaResponsable WHERE Activo=1"));
                Assert.Equal(password,await Scalar(db,"SELECT CONVERT(varchar(max),Password,2) FROM dbo.UserRepresentante WHERE CodigoTrabajador='0001'"));
                Assert.Equal("0",await Scalar(db,"SELECT COUNT(*) FROM dbo.GrupoRepresentanteMiembro WHERE IncluyeDescendientes=1"));
                Assert.Equal("2",await Scalar(db,"SELECT COUNT(*) FROM dbo.RepresentanteConfiguracionAuditoria WHERE Entidad='importacion' AND ISJSON(DespuesJson)=1"));
            });
        }
        finally{File.Delete(path);}
    }
    [LocalDbFact] public async Task ImportDoesNotInventDocumentEmailOrAliasesAndBlocksTheWholeBatch()
    {
        var path=Workbook("1234567","Persona desconocida");
        try
        {
            await RepresentantesPersistenceTests.WithDatabase(async db=>
            {
                await Setup(db,"01234567","personal@example.com");
                var importer=new RepresentantesExcelImport(db.ConnectionString,db.ConnectionString);
                var report=await importer.AnalyzeAsync(path,new());var person=Assert.Single(report.Rows);
                Assert.Equal("1234567",person.OriginalDocument);Assert.Equal("01234567",person.Document);
                Assert.Contains(person.Issues,x=>x.Contains("cero inicial"));Assert.Contains(person.Issues,x=>x.Contains("correo corporativo"));
                Assert.Contains(person.Issues,x=>x.Contains("correspondencia explicita"));
                await Assert.ThrowsAsync<InvalidOperationException>(()=>importer.ApplyAsync(path,new(),report.Fingerprint,1));
                Assert.Equal("1",await Scalar(db,"SELECT COUNT(*) FROM dbo.UserRepresentante"));
                Assert.Equal("0",await Scalar(db,"SELECT COUNT(*) FROM dbo.RepresentanteGestor"));
            });
        }
        finally{File.Delete(path);}
    }
    private static async Task Setup(SqlConnection db,string doc,string email)
    {
        await Execute(db,await DatabaseTestScripts.ReadCreate());
        await Execute(db,"""
            INSERT dbo.UserRepresentante(Nombre,Dni,Correo_Corporativo,Password,EsAdmin) VALUES('Admin','60000000','admin@seminariosab.com.pe',0x01,1);
            CREATE TABLE dbo.sab_personal(codper varchar(4),apepat varchar(30),apemat varchar(30),nombre varchar(30),tidocide char(2),nudocide varchar(15),email varchar(100));
            CREATE TABLE dbo.gestor(gestor varchar(6),estado char(1)); INSERT dbo.gestor VALUES('000314','0');
            CREATE TABLE dbo.clientes(cosabcli varchar(6),tidocide char(2),nudocide varchar(15));
            """);
        await using var cmd=new SqlCommand("INSERT dbo.sab_personal VALUES('0001','Apellido','Materno','Persona','02',@doc,@email); INSERT dbo.clientes VALUES('000777','02',@doc)",db);
        cmd.Parameters.AddWithValue("@doc",doc);cmd.Parameters.AddWithValue("@email",email);await cmd.ExecuteNonQueryAsync();
    }
    internal static string Workbook(string doc,string responsible,bool validHeader=true,bool pendingScenario=false)
    {
        var path=Path.Combine(Path.GetTempPath(),"OrdenesOnline_ImportTest_"+Guid.NewGuid().ToString("N")+".xlsx");
        using var z=ZipFile.Open(path,ZipArchiveMode.Create);XNamespace n="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        void Write(string name,XDocument xml){using var s=z.CreateEntry(name).Open();xml.Save(s);}
        Write("xl/sharedStrings.xml",new(new XElement(n+"sst")));
        Write("xl/workbook.xml",new(new XElement(n+"workbook",new XElement(n+"sheets",new XElement(n+"sheet",new XAttribute("name","Hoja1"),new XAttribute(XNamespace.Get("http://schemas.openxmlformats.org/officeDocument/2006/relationships")+"id","rId1"))))));
        Write("xl/_rels/workbook.xml.rels",new(new XElement("Relationships",new XElement("Relationship",new XAttribute("Id","rId1"),new XAttribute("Target","worksheets/sheet1.xml")))));
        var cells=new Dictionary<string,string>{{"B","Persona"},{"C","0001"},{"D","000314"},{"G","Oficina prueba"},{"H","Equipo prueba"},{"I",doc},{"K","0"},{"L","0"},{"M","0"},{"N","0"},{"O","0"},{"P","="},{"Q",responsible},{"R","="},{"S","="}};
        var header=new Dictionary<string,string>{{"B","Nombre"},{"C","CODRESP"},{"D","GESTOR"},{"E","GESTOR"},{"F","GESTOR"},{"G","Oficina"},{"H",validHeader?"Grupo":"Oficina"},{"I","Documento"},
            {"K","Asesor RV"},{"L","Asesor RF"},{"M","Oper RV"},{"N","Oper RF"},{"O","Externo"},{"P","Envio Orden RV"},{"Q","Envio OPE RV"},{"R","Envio Orden RF"},{"S","Envio OPE RF"}};
        XElement Row(int index,Dictionary<string,string> values)=>new(n+"row",new XAttribute("r",index),values.Select(kv=>new XElement(n+"c",new XAttribute("r",kv.Key+index),new XAttribute("t","inlineStr"),new XElement(n+"is",new XElement(n+"t",kv.Value)))));
        if(pendingScenario)cells["S"]="Pendiente/Valido";
        List<XElement> sheetRows=[Row(1,header),Row(2,cells)];
        if(pendingScenario)
        {
            var pending=new Dictionary<string,string>(cells){["B"]="Persona pendiente",["C"]="0002",["I"]="23456789",["S"]="="};
            var valid=new Dictionary<string,string>(cells){["B"]="Persona valida",["C"]="0003",["I"]="34567890",["S"]="="};
            sheetRows.Add(Row(3,pending));sheetRows.Add(Row(4,valid));
        }
        Write("xl/worksheets/sheet1.xml",new(new XElement(n+"worksheet",new XElement(n+"sheetData",sheetRows))));
        return path;
    }
    private static async Task Execute(SqlConnection db,string sql){await using var cmd=new SqlCommand(sql,db){CommandTimeout=30};await cmd.ExecuteNonQueryAsync();}
    private static async Task<string> Scalar(SqlConnection db,string sql){await using var cmd=new SqlCommand(sql,db);return Convert.ToString(await cmd.ExecuteScalarAsync())!;}
}
