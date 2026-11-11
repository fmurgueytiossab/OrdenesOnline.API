using System.IO.Compression;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using OrdenesOnline.Tests.TestDoubles;
using OrdenesOnline.Tools.Import;

namespace OrdenesOnline.Tests;

public sealed class GestoresPreparationTests
{
    [Fact] public void ExceptionsRequireExactIdentityAndReason()
    {
        GestorExcelInput[] rows=[new(2,"0001","Persona","12345678",[])];
        var exception=new GestorException{Fila=2,CodigoTrabajador="0001",NombreExcel="Persona",DocumentoExcel="12345678",Motivo="Sin cartera propia confirmada"};
        GestoresPreparation.ValidateExceptions(rows,[exception]);
        exception.NombreExcel="Otra persona";
        Assert.Throws<InvalidOperationException>(()=>GestoresPreparation.ValidateExceptions(rows,[exception]));
        exception.NombreExcel="Persona";exception.Motivo=" ";
        Assert.Throws<InvalidOperationException>(()=>GestoresPreparation.ValidateExceptions(rows,[exception]));
        exception.Motivo="Motivo";
        Assert.Throws<InvalidOperationException>(()=>GestoresPreparation.ValidateExceptions(rows,[exception,exception]));
    }

    [LocalDbFact] public async Task ExcelFindsCatalogGestorWithoutPersonalClientGestorAndReportsBothDirections()
    {
        var path=Workbook();
        try
        {
            await RepresentantesPersistenceTests.WithDatabase(async db=>
            {
                await Setup(db);
                var report=await new GestoresPreparation(db.ConnectionString,db.ConnectionString).AnalyzeAsync(path,[]);
                var ready=Assert.Single(report.Filas,x=>x.Excel.Fila==2);
                Assert.Equal("LISTO",ready.Estado);Assert.Equal(new[]{2},ready.UsuariosDataweb);
                Assert.Equal(new[]{"000314"},ready.GestoresFaltantes);
                Assert.Empty(ready.GestoresPorReferencia);Assert.Contains("CUENTAS_REFERENCIA_SIN_GESTOR",ready.Advertencias);
                var missing=Assert.Single(report.Filas,x=>x.Excel.Fila==3);
                Assert.Contains("NO_EXISTE_EN_DATAWEB",missing.Hallazgos);Assert.Contains("SIN_GESTOR_EN_EXCEL",missing.Hallazgos);
                Assert.Contains("SIN_CUENTA_PERSONAL_EN_CLIENTES",missing.Advertencias);
                Assert.Contains(report.FueraDelExcel,x=>x.RepresentanteId==3&&x.Resultado=="SIN_COINCIDENCIA_EN_EXCEL_SE_CONSERVA");
                Assert.Equal("0",await Scalar(db,"SELECT COUNT(*) FROM dbo.RepresentanteGestor"));
            });
        }
        finally{File.Delete(path);}
    }

    [LocalDbFact] public async Task ScriptPreviewsRevalidatesAndAppliesOnlyNamedExceptionsIdempotently()
    {
        var path=Workbook();
        try
        {
            await RepresentantesPersistenceTests.WithDatabase(async db=>
            {
                await Setup(db);
                var tool=new GestoresPreparation(db.ConnectionString,db.ConnectionString);
                var template=await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory,"Database","Prepare RepresentanteGestor desde Excel.sql"));
                var report=await tool.AnalyzeAsync(path,[]);
                var script=GestoresPreparation.GenerateSql(template,report);
                await Execute(db,script); // Preview: no DML, even with unresolved people.
                Assert.Equal("0",await Scalar(db,"SELECT COUNT(*) FROM dbo.RepresentanteGestor"));
                var conflict=await Assert.ThrowsAsync<SqlException>(()=>Execute(db,Apply(script)));
                Assert.Equal(51158,conflict.Number);
                Assert.Equal("0",await Scalar(db,"SELECT COUNT(*) FROM dbo.RepresentanteGestor"));
                Assert.Equal("0",await Scalar(db,"SELECT COUNT(*) FROM dbo.RepresentanteConfiguracionAuditoria"));
                var row=Assert.Single(report.Filas,x=>x.Excel.Fila==3).Excel;
                GestorException[] exceptions=[new(){Fila=row.Fila,CodigoTrabajador=row.CodigoTrabajador,DocumentoExcel=row.DocumentoExcel,NombreExcel=row.NombreExcel,Motivo="Pendiente sin cartera, excluido del lote"}];
                report=await tool.AnalyzeAsync(path,exceptions);
                script=GestoresPreparation.GenerateSql(template,report);
                var wrong=script.Replace($"DECLARE @BaseDataweb sysname=N'{db.Database}';","DECLARE @BaseDataweb sysname=N'OtraBase';");
                Assert.Equal(51151,(await Assert.ThrowsAsync<SqlException>(()=>Execute(db,Apply(wrong)))).Number);
                var staleException=script.Replace("Pendiente sin cartera, excluido del lote"," ");
                Assert.Equal(51156,(await Assert.ThrowsAsync<SqlException>(()=>Execute(db,Apply(staleException)))).Number);
                // New source conflict after review is not hidden by the other person's exception.
                await Execute(db,"UPDATE dbo.gestor SET estado='9'");
                Assert.Equal(51158,(await Assert.ThrowsAsync<SqlException>(()=>Execute(db,Apply(script)))).Number);
                await Execute(db,"UPDATE dbo.gestor SET estado='0'");
                await Execute(db,"UPDATE dbo.sab_personal SET tidocide=NULL WHERE codper='0001'");
                Assert.Equal(51158,(await Assert.ThrowsAsync<SqlException>(()=>Execute(db,Apply(script)))).Number);
                await Execute(db,"UPDATE dbo.sab_personal SET tidocide='02' WHERE codper='0001'");
                await Execute(db,Apply(script));await Execute(db,Apply(script));
                Assert.Equal("1",await Scalar(db,"SELECT COUNT(*) FROM dbo.RepresentanteGestor WHERE RepresentanteId=2 AND CodigoGestor='000314'"));
                Assert.Equal("3",await Scalar(db,"SELECT COUNT(*) FROM dbo.UserRepresentante"));
                Assert.Equal("1",await Scalar(db,"SELECT COUNT(*) FROM dbo.CodeRepresentante WHERE RepresentanteId=2 AND Cosabcli='000777'"));
                Assert.Equal("2",await Scalar(db,"SELECT COUNT(*) FROM dbo.RepresentanteConfiguracionAuditoria WHERE Entidad='gestores_desde_excel' AND JSON_VALUE(DespuesJson,'$.Excepciones[0].Fila')='3'"));
                Assert.Equal("1",await Scalar(db,"SELECT COUNT(*) FROM dbo.UserRepresentante WHERE RepresentanteId=3 AND Nombre='Fuera del libro'"));
                // Never reactivate an assignment that an administrator disabled.
                await Execute(db,"UPDATE dbo.RepresentanteGestor SET Activo=0");
                Assert.Equal(51158,(await Assert.ThrowsAsync<SqlException>(()=>Execute(db,Apply(script)))).Number);
            });
        }
        finally{File.Delete(path);}
    }

    private static string Apply(string script)=>script.Replace("DECLARE @ActorRepresentanteId int=NULL;","DECLARE @ActorRepresentanteId int=1;")
        .Replace("DECLARE @Aplicar bit=0;","DECLARE @Aplicar bit=1;");
    private static async Task Setup(SqlConnection db)
    {
        await Execute(db,await DatabaseTestScripts.ReadCreate());
        await Execute(db,"""
            INSERT dbo.UserRepresentante(Nombre,Dni,Correo_Corporativo,Password,EsAdmin) VALUES
             ('Administrador','60000000','admin@seminariosab.com.pe',0x01,1),
             ('Titular existente','12345678','titular@seminariosab.com.pe',0x01,0),
             ('Fuera del libro','87654321','extra@seminariosab.com.pe',0x01,0);
            INSERT dbo.CodeRepresentante VALUES(2,'000777');
            CREATE TABLE dbo.sab_personal(codper varchar(4),tidocide char(2),nudocide varchar(15),email varchar(100));
            INSERT dbo.sab_personal VALUES('0001','02','12345678','titular@seminariosab.com.pe'),('0002','02','23456789','nueva@seminariosab.com.pe');
            CREATE TABLE dbo.gestor(gestor varchar(6),estado char(1)); INSERT dbo.gestor VALUES('000314','0');
            CREATE TABLE dbo.clientes(cosabcli varchar(6),tidocide char(2),nudocide varchar(15),gestor varchar(6));
            INSERT dbo.clientes VALUES('000777','02','12345678','');
            """);
    }
    private static string Workbook()
    {
        var path=Path.Combine(Path.GetTempPath(),"OrdenesOnline_GestoresTest_"+Guid.NewGuid().ToString("N")+".xlsx");
        using var zip=ZipFile.Open(path,ZipArchiveMode.Create);XNamespace n="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        void Write(string name,XDocument xml){using var s=zip.CreateEntry(name).Open();xml.Save(s);}
        Write("xl/sharedStrings.xml",new(new XElement(n+"sst")));
        Write("xl/workbook.xml",new(new XElement(n+"workbook",new XElement(n+"sheets",new XElement(n+"sheet",new XAttribute("name","Hoja1"),new XAttribute(XNamespace.Get("http://schemas.openxmlformats.org/officeDocument/2006/relationships")+"id","rId1"))))));
        Write("xl/_rels/workbook.xml.rels",new(new XElement("Relationships",new XElement("Relationship",new XAttribute("Id","rId1"),new XAttribute("Target","worksheets/sheet1.xml")))));
        var header=new Dictionary<string,string>{{"B","Nombre"},{"C","CODRESP"},{"D","GESTOR"},{"E","GESTOR"},{"F","GESTOR"},{"G","Oficina"},{"H","Grupo"},{"I","Documento"},
            {"K","Asesor RV"},{"L","Asesor RF"},{"M","Oper RV"},{"N","Oper RF"},{"O","Externo"},{"P","Envio Orden RV"},{"Q","Envio OPE RV"},{"R","Envio Orden RF"},{"S","Envio OPE RF"}};
        XElement Row(int index,Dictionary<string,string> values)=>new(n+"row",new XAttribute("r",index),values.Select(kv=>new XElement(n+"c",new XAttribute("r",kv.Key+index),new XAttribute("t","inlineStr"),new XElement(n+"is",new XElement(n+"t",kv.Value)))));
        Write("xl/worksheets/sheet1.xml",new(new XElement(n+"worksheet",new XElement(n+"sheetData",Row(1,header),
            Row(2,new(){{"B","Titular existente"},{"C","0001"},{"D","000314"},{"I","12345678"}}),
            Row(3,new(){{"B","Nueva persona"},{"C","0002"},{"I","23456789"}})))));
        return path;
    }
    private static async Task Execute(SqlConnection db,string sql){await using var cmd=new SqlCommand(sql,db){CommandTimeout=30};await cmd.ExecuteNonQueryAsync();}
    private static async Task<string> Scalar(SqlConnection db,string sql){await using var cmd=new SqlCommand(sql,db);return Convert.ToString(await cmd.ExecuteScalarAsync())!;}
}
