using System.Text.Json;
using OrdenesOnline.Tools.Import;
using Microsoft.Data.SqlClient;

try
{
    var options=args.Select((value,index)=>(value,index)).Where(x=>x.value.StartsWith("--",StringComparison.Ordinal))
        .ToDictionary(x=>x.value,x=>x.index+1<args.Length&&!args[x.index+1].StartsWith("--",StringComparison.Ordinal)?args[x.index+1]:"true");
    string Required(string key)=>options.GetValueOrDefault(key)??throw new ArgumentException($"Falta {key}.");
    var excel=Required("--excel");var output=Required("--output");Directory.CreateDirectory(output);
    var personal=Environment.GetEnvironmentVariable("ConnectionStrings__Opersab")??throw new ArgumentException("Falta ConnectionStrings__Opersab.");
    var dataweb=Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")??throw new ArgumentException("Falta ConnectionStrings__DefaultConnection.");
    if(options.ContainsKey("--prepare-gestores"))
    {
        if(options.ContainsKey("--apply"))throw new ArgumentException("--prepare-gestores solo genera un reporte/script; aplique el script revisado por separado con autorizacion.");
        var exceptions=options.TryGetValue("--exceptions",out var exceptionPath)?JsonSerializer.Deserialize<List<GestorException>>(await File.ReadAllTextAsync(exceptionPath),new JsonSerializerOptions{PropertyNameCaseInsensitive=true})??[]:[];
        var report=await new GestoresPreparation(personal,dataweb).AnalyzeAsync(excel,exceptions);
        await File.WriteAllTextAsync(Path.Combine(output,"Conciliacion gestores.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));
        await File.WriteAllTextAsync(Path.Combine(output,"Conciliacion gestores.md"),GestoresPreparation.Markdown(report));
        var template=await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory,"Database","Prepare RepresentanteGestor desde Excel.sql"));
        await File.WriteAllTextAsync(Path.Combine(output,"Prepare RepresentanteGestor desde Excel generado.sql"),GestoresPreparation.GenerateSql(template,report));
        Console.WriteLine($"Excel: {report.Filas.Count}; listas: {report.Filas.Count(x=>x.Estado=="LISTO"&&!x.Excluida)}; excepciones: {report.Filas.Count(x=>x.Excluida)}; pendientes: {report.Filas.Count(x=>x.Hallazgos.Length>0&&!x.Excluida)}; fuera del Excel: {report.FueraDelExcel.Count}. Script generado con Aplicar=0.");
        return;
    }
    var resolutions=options.TryGetValue("--resolutions",out var path)?JsonSerializer.Deserialize<ImportResolutions>(await File.ReadAllTextAsync(path),new JsonSerializerOptions{PropertyNameCaseInsensitive=true})??new():new();
    var importer=new RepresentantesExcelImport(personal,dataweb);
    var result=await importer.AnalyzeAsync(excel,resolutions);
    await File.WriteAllTextAsync(Path.Combine(output,"Conciliacion representantes.json"),JsonSerializer.Serialize(result,new JsonSerializerOptions{WriteIndented=true}));
    Console.WriteLine($"Filas: {result.Rows.Count}; existentes: {result.Rows.Count(x=>x.Status=="EXISTENTE")}; altas candidatas: {result.Rows.Count(x=>x.Status=="ALTA")}; pendientes declarados: {result.Rows.Count(x=>x.Excluded)}; pendientes/conflictos adicionales: {result.Rows.Count(x=>!x.Excluded&&x.Issues.Count>0)}; reglas diferidas: {result.DeferredRules.Count}; huella: {result.Fingerprint}");
    if(options.TryGetValue("--generate-update",out var updatePath))
    {
        if(options.ContainsKey("--apply"))throw new ArgumentException("Generar Update y aplicar CLI son operaciones separadas.");
        var sourceBuilder=new SqlConnectionStringBuilder(personal);var targetBuilder=new SqlConnectionStringBuilder(dataweb);
        await using var target=new SqlConnection(dataweb);await target.OpenAsync();await using var sourceConnection=new SqlConnection(personal);await sourceConnection.OpenAsync();
        async Task<string> Server(SqlConnection c){await using var cmd=new SqlCommand("SELECT CONVERT(nvarchar(128),SERVERPROPERTY('ServerName'))",c);return (string)(await cmd.ExecuteScalarAsync())!;}
        var server=await Server(target);if(!server.Equals(await Server(sourceConnection),StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("El Update consolidado requiere ambas bases en el mismo servidor SQL.");
        var actor=int.TryParse(Required("--actor"),out var actorId)?actorId:throw new ArgumentException("Actor invalido.");
        var sql=ConsolidatedUpdate.Generate(Path.Combine(AppContext.BaseDirectory,"Sql"),result,server,targetBuilder.InitialCatalog,sourceBuilder.InitialCatalog,actor,Required("--first-admin-dni"),resolutions.AdministradoresIniciales);
        await File.WriteAllTextAsync(updatePath,sql);Console.WriteLine("Update autocontenido generado con Aplicar=0; no se ejecuto SQL de escritura.");
    }
    if(options.ContainsKey("--apply"))
    {
        if(!int.TryParse(Required("--actor"),out var actor))throw new ArgumentException("Actor invalido.");
        await importer.ApplyAsync(excel,resolutions,Required("--expected-hash"),actor);
        Console.WriteLine("Carga validada aplicada. No se enviaron mensajes ni se modificaron contrasenas existentes.");
    }
}
catch(Exception ex)
{
    // No imprimir conexiones, credenciales ni respuestas del proveedor.
    var detail=ex switch {
        SqlException sql when sql.Number==4060=>"SQL 4060: no se puede abrir la base configurada; verifique destino y permisos.",
        SqlException sql when sql.Number==-2=>"SQL -2: se agoto el tiempo de consulta; no se completo el analisis.",
        SqlException sql=>$"SQL {sql.Number}: revise el esquema, acceso y disponibilidad del destino.",
        ArgumentException or InvalidOperationException=>ex.Message,
        _=>"revise el reporte y la configuracion; no se exponen detalles de conexion"
    };
    Console.Error.WriteLine($"Importacion detenida: {detail}");
    Environment.ExitCode=1;
}
