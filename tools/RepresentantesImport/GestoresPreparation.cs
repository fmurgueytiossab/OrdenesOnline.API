using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace OrdenesOnline.Tools.Import;

public sealed class GestorException
{
    public int Fila { get; set; }
    public string CodigoTrabajador { get; set; } = "";
    public string DocumentoExcel { get; set; } = "";
    public string NombreExcel { get; set; } = "";
    public string Motivo { get; set; } = "";
}
public sealed record GestorExcelInput(int Fila,string CodigoTrabajador,string NombreExcel,string DocumentoExcel,string[] Gestores);
public sealed record GestorPreparationRow(GestorExcelInput Excel,string DocumentoPersonal,int[] UsuariosDataweb,
    string[] CuentasPersonales,string[] CuentasReferencia,string[] GestoresPorReferencia,string[] GestoresAsignados,
    string[] GestoresFaltantes,string[] Hallazgos,string[] Advertencias,string Estado,bool Excluida,string? MotivoExclusion);
public sealed record GestorDatabaseOnly(int RepresentanteId,string Nombre,string Dni,string CodigoTrabajador,string Resultado,
    string[] CuentasReferencia,string[] GestoresPorReferencia,string[] GestoresAsignados);
public sealed record GestorPreparationReport(string Fingerprint,string ServidorDataweb,string BaseDataweb,string ServidorOpersab,
    string BaseOpersab,DateTimeOffset FechaUtc,List<GestorPreparationRow> Filas,List<GestorDatabaseOnly> FueraDelExcel);

// Preparacion de asignaciones, separada de la importacion completa de personas/perfiles/reglas.
// Nunca crea usuarios ni utiliza las cuentas de referencia como fuente sustituta del Excel.
public sealed class GestoresPreparation(string opersabConnection,string datawebConnection)
{
    public static List<GestorExcelInput> ReadInput(string excel)=>RepresentantesExcelImport.ReadExcel(excel).Select(r=>new GestorExcelInput(
        int.Parse(r["Row"]),r.GetValueOrDefault("C","").Trim(),r.GetValueOrDefault("B","").Trim(),r.GetValueOrDefault("I","").Trim(),
        new[]{"D","E","F"}.Select(k=>r.GetValueOrDefault(k,"").Trim()).Where(x=>x.Length>0).Distinct().Order().ToArray())).ToList();

    public static void ValidateExceptions(IReadOnlyList<GestorExcelInput> input,IReadOnlyList<GestorException> exceptions)
    {
        if(exceptions.Select(x=>x.Fila).Distinct().Count()!=exceptions.Count)
            throw new InvalidOperationException("Hay filas repetidas en las excepciones.");
        foreach(var e in exceptions)
        {
            var row=input.SingleOrDefault(x=>x.Fila==e.Fila);
            if(row is null||row.CodigoTrabajador!=e.CodigoTrabajador||row.DocumentoExcel!=e.DocumentoExcel||row.NombreExcel!=e.NombreExcel)
                throw new InvalidOperationException($"La excepcion de la fila {e.Fila} no coincide con la identidad original del Excel.");
            if(string.IsNullOrWhiteSpace(e.Motivo)||e.Motivo.Length>300)
                throw new InvalidOperationException($"Indique un motivo de hasta 300 caracteres para la excepcion {e.Fila}.");
        }
    }

    public async Task<GestorPreparationReport> AnalyzeAsync(string excel,IReadOnlyList<GestorException> exceptions)
    {
        var input=ReadInput(excel);ValidateExceptions(input,exceptions);
        await using var source=new SqlConnection(opersabConnection);await source.OpenAsync();
        await using var db=new SqlConnection(datawebConnection);await db.OpenAsync();
        var users=await Query(db,"SELECT RepresentanteId,Nombre,Dni,Correo_Corporativo,ISNULL(CodigoTrabajador,'') CodigoTrabajador FROM dbo.UserRepresentante");
        var references=await Query(db,"SELECT RepresentanteId,Cosabcli FROM dbo.CodeRepresentante");
        var assignments=await Query(db,"SELECT RepresentanteId,CodigoGestor FROM dbo.RepresentanteGestor WHERE Activo=1");
        var inactive=await Query(db,"SELECT RepresentanteId,CodigoGestor FROM dbo.RepresentanteGestor WHERE Activo=0");
        var staff=await Query(source,"SELECT codper,tidocide,nudocide,email FROM dbo.sab_personal");
        var catalog=await Query(source,"SELECT DISTINCT gestor FROM dbo.gestor WHERE estado<>'9'");
        var docs=input.Select(x=>x.DocumentoExcel).Concat(staff.Where(s=>input.Any(x=>x.CodigoTrabajador==s["codper"]&&x.CodigoTrabajador.Length>0)).Select(x=>x["nudocide"]))
            .Where(x=>x.Length>0).Distinct().ToArray();
        var accounts=references.Select(x=>x["Cosabcli"]).Distinct().ToArray();
        var values=new List<(string,object)>();
        string Parameters(IEnumerable<string> list,string prefix)=>string.Join(',',list.Select((v,i)=>{var key=$"@{prefix}{i}";values.Add((key,v));return key;}));
        var clauses=new List<string>();if(docs.Length>0)clauses.Add($"nudocide IN ({Parameters(docs,"d")})");
        if(accounts.Length>0)clauses.Add($"cosabcli IN ({Parameters(accounts,"a")})");
        var clients=clauses.Count==0?[]:await Query(source,"SELECT cosabcli,tidocide,nudocide,gestor FROM dbo.clientes WHERE "+string.Join(" OR ",clauses),values.ToArray());
        var rows=new List<GestorPreparationRow>();HashSet<int> used=[];
        foreach(var e in input)
        {
            List<string> issues=[],warnings=[];
            var p=staff.Where(x=>e.CodigoTrabajador.Length>0&&x["codper"]==e.CodigoTrabajador).ToArray();
            var document=p.Length==1?p[0]["nudocide"]:"";
            var matches=users.Where(x=>(e.CodigoTrabajador.Length>0&&x["CodigoTrabajador"]==e.CodigoTrabajador)
                ||(document.Length>0&&x["Dni"]==document)).ToArray();
            var ids=matches.Select(x=>int.Parse(x["RepresentanteId"])).Order().ToArray();foreach(var id in ids)used.Add(id);
            if(p.Length!=1)issues.Add("PERSONAL_NO_IDENTIFICADO");
            else
            {
                if(p[0]["tidocide"]!="02"||document.Length!=8||!document.All(char.IsAsciiDigit))issues.Add("DOCUMENTO_PERSONAL_NO_COMPATIBLE");
                if(e.DocumentoExcel!=document)
                {
                    if(e.DocumentoExcel.Length==7&&"0"+e.DocumentoExcel==document)warnings.Add("DNI_EXCEL_SIN_CERO_INICIAL_CONFIRMADO_POR_CODIGO_Y_PERSONAL");
                    else issues.Add("DOCUMENTO_EXCEL_NO_COINCIDE");
                }
            }
            if(matches.Length==0)issues.Add("NO_EXISTE_EN_DATAWEB");
            if(matches.Length>1)issues.Add("IDENTIDAD_AMBIGUA_DATAWEB");
            if(matches.Length==1)
            {
                if(matches[0]["Dni"]!=document||(matches[0]["CodigoTrabajador"].Length>0&&matches[0]["CodigoTrabajador"]!=e.CodigoTrabajador))issues.Add("IDENTIDAD_DATAWEB_NO_COINCIDE");
                if(p.Length==1&&!matches[0]["Correo_Corporativo"].Equals(p[0]["email"],StringComparison.OrdinalIgnoreCase))warnings.Add("CORREO_DATAWEB_DISTINTO_DE_PERSONAL_NO_SE_MODIFICA");
            }
            if(e.Gestores.Length==0)issues.Add("SIN_GESTOR_EN_EXCEL");
            if(e.Gestores.Any(g=>g.Length>6||!catalog.Any(x=>x["gestor"]==g)))issues.Add("GESTOR_NO_EXISTE_O_INACTIVO_EN_CATALOGO");
            if(input.Count(x=>x.CodigoTrabajador==e.CodigoTrabajador&&e.CodigoTrabajador.Length>0)>1)issues.Add("TRABAJADOR_DUPLICADO_EN_EXCEL");
            if(matches.Length==1&&inactive.Any(x=>x["RepresentanteId"]==matches[0]["RepresentanteId"]&&e.Gestores.Contains(x["CodigoGestor"])))issues.Add("ASIGNACION_EXISTENTE_INACTIVA_NO_SE_REACTIVA");
            var refs=references.Where(x=>ids.Contains(int.Parse(x["RepresentanteId"]))).Select(x=>x["Cosabcli"]).Distinct().Order().ToArray();
            var refClients=clients.Where(x=>refs.Contains(x["cosabcli"])).ToArray();
            var resolved=refClients.Select(x=>x["gestor"]).Where(x=>x.Length>0).Distinct().Order().ToArray();
            var assigned=assignments.Where(x=>ids.Contains(int.Parse(x["RepresentanteId"]))).Select(x=>x["CodigoGestor"]).Distinct().Order().ToArray();
            if(refs.Length==0)warnings.Add("SIN_CUENTAS_REFERENCIA");
            else if(refClients.Length==0)warnings.Add("CUENTAS_REFERENCIA_NO_EXISTEN_OPERSAB");
            else if(resolved.Length==0)warnings.Add("CUENTAS_REFERENCIA_SIN_GESTOR");
            var personalClients=clients.Where(x=>document.Length>0&&x["tidocide"]=="02"&&x["nudocide"]==document).Select(x=>x["cosabcli"]).Distinct().Order().ToArray();
            if(personalClients.Length==0)warnings.Add("SIN_CUENTA_PERSONAL_EN_CLIENTES");
            var ex=exceptions.SingleOrDefault(x=>x.Fila==e.Fila);
            rows.Add(new(e,document,ids,personalClients,refs,resolved,assigned,e.Gestores.Except(assigned).Order().ToArray(),
                issues.ToArray(),warnings.ToArray(),issues.Count==0?"LISTO":issues[0],ex is not null,ex?.Motivo));
        }
        for(var i=0;i<rows.Count;i++)
        {
            var row=rows[i];
            if(row.UsuariosDataweb.Length==1&&rows.Any(other=>other.Excel.Fila!=row.Excel.Fila
                &&other.UsuariosDataweb.Length==1&&other.UsuariosDataweb[0]==row.UsuariosDataweb[0]
                &&other.Excel.CodigoTrabajador!=row.Excel.CodigoTrabajador))
                rows[i]=row with{Estado="USUARIO_REPETIDO_PARA_PERSONAS_DISTINTAS",Hallazgos=[..row.Hallazgos,"USUARIO_REPETIDO_PARA_PERSONAS_DISTINTAS"]};
        }
        var outside=users.Where(x=>!used.Contains(int.Parse(x["RepresentanteId"]))).OrderBy(x=>int.Parse(x["RepresentanteId"])).Select(u=>
        {
            var id=int.Parse(u["RepresentanteId"]);var refs=references.Where(x=>x["RepresentanteId"]==u["RepresentanteId"]).Select(x=>x["Cosabcli"]).Distinct().Order().ToArray();
            return new GestorDatabaseOnly(id,u["Nombre"],u["Dni"],u["CodigoTrabajador"],"SIN_COINCIDENCIA_EN_EXCEL_SE_CONSERVA",refs,
                clients.Where(x=>refs.Contains(x["cosabcli"])).Select(x=>x["gestor"]).Where(x=>x.Length>0).Distinct().Order().ToArray(),
                assignments.Where(x=>x["RepresentanteId"]==u["RepresentanteId"]).Select(x=>x["CodigoGestor"]).Distinct().Order().ToArray());
        }).ToList();
        var dbServer=(await Query(db,"SELECT CONVERT(nvarchar(128),SERVERPROPERTY('ServerName')) Servidor")).Single()["Servidor"];
        var sourceServer=(await Query(source,"SELECT CONVERT(nvarchar(128),SERVERPROPERTY('ServerName')) Servidor")).Single()["Servidor"];
        var hash=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new{dbServer,db.Database,sourceServer,SourceDatabase=source.Database,rows,outside})));
        return new(hash,dbServer,db.Database,sourceServer,source.Database,DateTimeOffset.UtcNow,rows,outside);
    }

    public static string GenerateSql(string template,GestorPreparationReport report)
    {
        if(!report.ServidorDataweb.Equals(report.ServidorOpersab,StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("La preparacion SQL requiere DATAWEB y OPERSAB en el mismo servidor; el reporte de lectura sigue disponible.");
        string Literal(string s)=>"N'"+s.Replace("'","''")+"'";
        var exceptions=report.Filas.Where(x=>x.Excluida).Select(x=>new GestorException{Fila=x.Excel.Fila,CodigoTrabajador=x.Excel.CodigoTrabajador,
            DocumentoExcel=x.Excel.DocumentoExcel,NombreExcel=x.Excel.NombreExcel,Motivo=x.MotivoExclusion!}).ToArray();
        return template.Replace("DECLARE @ServidorEsperado sysname=NULL;",$"DECLARE @ServidorEsperado sysname={Literal(report.ServidorDataweb)};")
            .Replace("DECLARE @BaseDataweb sysname=NULL;",$"DECLARE @BaseDataweb sysname={Literal(report.BaseDataweb)};")
            .Replace("DECLARE @OpersabDatabase sysname=NULL;",$"DECLARE @OpersabDatabase sysname={Literal(report.BaseOpersab)};")
            .Replace("DECLARE @ExcelJson nvarchar(max)=N'[]';",$"DECLARE @ExcelJson nvarchar(max)={Literal(JsonSerializer.Serialize(report.Filas.Select(x=>x.Excel)))};")
            .Replace("DECLARE @ExcepcionesJson nvarchar(max)=N'[]';",$"DECLARE @ExcepcionesJson nvarchar(max)={Literal(JsonSerializer.Serialize(exceptions))};");
    }
    public static string Markdown(GestorPreparationReport r)
    {
        var text=new System.Text.StringBuilder("# Conciliacion de gestores desde Excel\n\n");
        text.AppendLine($"Origen: {r.ServidorOpersab}/{r.BaseOpersab}. Destino: {r.ServidorDataweb}/{r.BaseDataweb}. Fecha UTC: {r.FechaUtc:O}.\n");
        text.AppendLine($"Excel: {r.Filas.Count}; listas sin excepcion: {r.Filas.Count(x=>x.Estado=="LISTO"&&!x.Excluida)}; excepciones declaradas: {r.Filas.Count(x=>x.Excluida)}; pendientes no exceptuados: {r.Filas.Count(x=>x.Hallazgos.Length>0&&!x.Excluida)}; usuarios DATAWEB sin coincidencia en Excel: {r.FueraDelExcel.Count}.\n");
        text.AppendLine("| Fila | Persona del Excel | Usuario DATAWEB | Gestores Excel | Resultado | Advertencias |\n|---|---|---|---|---|---|");
        foreach(var x in r.Filas)text.AppendLine($"| {x.Excel.Fila} | {x.Excel.NombreExcel} | {string.Join(", ",x.UsuariosDataweb)} | {string.Join(", ",x.Excel.Gestores)} | {string.Join("; ",x.Hallazgos.DefaultIfEmpty("LISTO"))}{(x.Excluida?"; EXCLUSION: "+x.MotivoExclusion:"")} | {string.Join("; ",x.Advertencias)} |");
        text.AppendLine("\n## Usuarios sin coincidencia en el Excel\n\n| ID | Nombre | Resultado |\n|---|---|---|");
        foreach(var x in r.FueraDelExcel)text.AppendLine($"| {x.RepresentanteId} | {x.Nombre} | {x.Resultado} |");
        text.AppendLine("\nEl script generado inicia con Aplicar=0. No crea usuarios, no cambia DNI/correo/CodeRepresentante y no elimina los usuarios fuera del Excel. Al aplicar, revalida datos y solo omite las excepciones identificadas; cualquier pendiente adicional detiene la transaccion.");
        return text.ToString();
    }
    private static async Task<List<Dictionary<string,string>>> Query(SqlConnection db,string sql,params(string,object)[] parameters)
    {
        await using var c=new SqlCommand(sql,db){CommandTimeout=30};foreach(var (k,v) in parameters)c.Parameters.AddWithValue(k,v);
        await using var reader=await c.ExecuteReaderAsync();var rows=new List<Dictionary<string,string>>();
        while(await reader.ReadAsync()){var row=new Dictionary<string,string>();for(var i=0;i<reader.FieldCount;i++)row[reader.GetName(i)]=reader.IsDBNull(i)?"":Convert.ToString(reader.GetValue(i))!.Trim();rows.Add(row);}return rows;
    }
}
