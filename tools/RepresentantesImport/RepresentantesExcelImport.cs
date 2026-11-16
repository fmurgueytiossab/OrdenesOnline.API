using System.Data;
using System.IO.Compression;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;

namespace OrdenesOnline.Tools.Import;

public sealed class ImportResolutions
{
    public List<AdministradorInicial> AdministradoresIniciales {get;set;}=[];
    public Dictionary<string,string> Aliases {get;set;}=[]; // nombre exacto del Excel -> codper confirmado
    public Dictionary<int,string?> CorporateEmails {get;set;}=[];
    public HashSet<int> ConfirmedLeadingZeroRows {get;set;}=[];
    public HashSet<int> ConfirmedWithoutPortfolioRows {get;set;}=[];
    public HashSet<string> MasterReaderCodes {get;set;}=[]; // codper verificados, consulta global solamente
    public List<GestorException> PendingPeople {get;set;}=[]; // exclusion explicita del lote integral, vinculada a identidad original
    public HashSet<int> ConfirmedExistingEmailUpdateRows {get;set;}=[];
}
public sealed class ImportPerson
{
    public int Row {get;set;}public string Code {get;set;}="";public string OriginalDocument {get;set;}="";
    public string Document {get;set;}="";public string Email {get;set;}="";public string Name {get;set;}="";
    public string Office {get;set;}="";public string Group {get;set;}="";public bool MasterReader {get;set;}
    public string Status {get;set;}="PENDIENTE";public int? ExistingId {get;set;}
    public string OriginalName {get;set;}="";public bool Excluded {get;set;}public string? ExclusionReason {get;set;}
    public PendingImportData? PendingData {get;set;}
    public bool UpdateExistingEmail {get;set;}public string? PreviousEmail {get;set;}
    public string SourceEmail {get;set;}="";
    public List<string> ClientCodes {get;set;}=[];public List<string> Gestores {get;set;}=[];public List<string> Issues {get;set;}=[];
    public bool EsExterno {get;set;}public bool AsesorRv {get;set;}public bool AsesorRf {get;set;}public bool OperadorRv {get;set;}public bool OperadorRf {get;set;}
    public Dictionary<string,string[]> Rules {get;set;}=[];
}
public sealed record ImportGroup(string Name,string? Parent,bool GlobalRead=false);
public sealed record PendingImportData(string? CodigoTrabajador,string? Dni,string? CorreoCorporativo);
public sealed record DeferredImportRule(int Row,string CodigoTrabajador,string Rule,string[] PendingResponsibleCodes);
public sealed record ImportReport(string Fingerprint,List<ImportPerson> Rows,string OpersabTarget,string DatawebTarget,DateTimeOffset GeneratedAtUtc,List<ImportGroup> Groups,List<DeferredImportRule> DeferredRules);

public sealed class RepresentantesExcelImport(string opersabConnection,string datawebConnection)
{
    public static List<Dictionary<string,string>> ReadExcel(string path)
    {
        using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);
        using var zip=new ZipArchive(file,ZipArchiveMode.Read);XNamespace n="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        XDocument Xml(string name){using var s=zip.GetEntry(name)?.Open()??throw new InvalidOperationException($"Falta {name} en el libro.");return XDocument.Load(s);}
        var strings=zip.GetEntry("xl/sharedStrings.xml") is null?[]:Xml("xl/sharedStrings.xml").Descendants(n+"si").Select(si=>string.Concat(si.Descendants(n+"t").Select(t=>t.Value))).ToArray();
        var sheets=Xml("xl/workbook.xml");XNamespace rel="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        var sheet=sheets.Descendants(n+"sheet").Single(x=>(string?)x.Attribute("name")=="Hoja1");
        var target=Xml("xl/_rels/workbook.xml.rels").Root!.Elements().Single(x=>(string?)x.Attribute("Id")==sheet.Attribute(rel+"id")!.Value).Attribute("Target")!.Value;
        var entry=target.StartsWith('/')?target.TrimStart('/'):"xl/"+target;
        var result=new List<Dictionary<string,string>>();
        var headers=new Dictionary<string,string>{{"B","Nombre"},{"C","CODRESP"},{"D","GESTOR"},{"E","GESTOR"},{"F","GESTOR"},{"G","Oficina"},{"H","Grupo"},{"I","Documento"},
            {"K","Asesor RV"},{"L","Asesor RF"},{"M","Oper RV"},{"N","Oper RF"},{"O","Externo"},{"P","Envio Orden RV"},{"Q","Envio OPE RV"},{"R","Envio Orden RF"},{"S","Envio OPE RF"}};
        var headerFound=false;
        foreach(var row in Xml(entry).Descendants(n+"row"))
        {
            var values=new Dictionary<string,string>{{"Row",row.Attribute("r")!.Value}};
            foreach(var cell in row.Elements(n+"c"))
            {
                var key=new string(cell.Attribute("r")!.Value.Where(char.IsLetter).ToArray());var raw=cell.Element(n+"v")?.Value??"";
                values[key]=(string?)cell.Attribute("t") switch {"s"=>strings[int.Parse(raw)],"inlineStr"=>string.Concat(cell.Descendants(n+"t").Select(x=>x.Value)),_=>raw};
            }
            if(values["Row"]=="1")
            {
                foreach(var (column,label) in headers)
                    if(!string.Equals(values.GetValueOrDefault(column)?.Trim(),label,StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException($"La columna {column} debe llamarse '{label}' en el formato V4; no se reinterpretan columnas reordenadas.");
                headerFound=true;continue;
            }
            if(!string.IsNullOrWhiteSpace(values.GetValueOrDefault("B")))result.Add(values);
        }
        if(!headerFound)throw new InvalidOperationException("El libro no contiene los encabezados de Hoja1 del formato V4.");
        return result;
    }
    public async Task<ImportReport> AnalyzeAsync(string excel,ImportResolutions resolutions)
    {
        await using var source=new SqlConnection(opersabConnection);await source.OpenAsync();
        await using var db=new SqlConnection(datawebConnection);await db.OpenAsync();
        return await Analyze(excel,resolutions,source,db,null);
    }
    private static bool Corporate(string value)=>MailAddress.TryCreate(value,out var address)&&address.Address==value&&address.Host.Equals("seminariosab.com.pe",StringComparison.OrdinalIgnoreCase);
    private static async Task<ImportReport> Analyze(string excel,ImportResolutions resolutions,SqlConnection source,SqlConnection db,SqlTransaction? tx)
    {
        var personal=await Query(source,"SELECT codper,apepat,apemat,nombre,tidocide,nudocide,email FROM dbo.sab_personal");
        var gestores=await Query(source,"SELECT gestor FROM dbo.gestor WHERE estado<>'9'");
        var hasCodigoTrabajador=(await Query(db,"SELECT 1 Existe FROM sys.columns WHERE object_id=OBJECT_ID('dbo.UserRepresentante') AND name='CodigoTrabajador'",tx)).Count>0;
        var users=await Query(db,hasCodigoTrabajador?"SELECT RepresentanteId,Nombre,Dni,Correo_Corporativo,ISNULL(CodigoTrabajador,'') CodigoTrabajador FROM dbo.UserRepresentante":
            "SELECT RepresentanteId,Nombre,Dni,Correo_Corporativo,'' CodigoTrabajador FROM dbo.UserRepresentante",tx);
        var rawRows=ReadExcel(excel);var result=new List<ImportPerson>();
        GestoresPreparation.ValidateExceptions(rawRows.Select(r=>new GestorExcelInput(int.Parse(r["Row"]),r.GetValueOrDefault("C","").Trim(),r.GetValueOrDefault("B","").Trim(),r.GetValueOrDefault("I","").Trim(),[])).ToArray(),resolutions.PendingPeople);
        foreach(var raw in rawRows)
        {
            string Cell(string col)=>raw.GetValueOrDefault(col,"").Trim();
            bool Flag(string col){var value=Cell(col);if(value is not("0" or "1"))throw new InvalidOperationException($"Fila {raw["Row"]}: indicador {col} invalido.");return value=="1";}
            var p=new ImportPerson{Row=int.Parse(raw["Row"]),Code=Cell("C"),OriginalDocument=Cell("I"),Name=Cell("B"),Office=Cell("G"),Group=Cell("H"),MasterReader=resolutions.MasterReaderCodes.Contains(Cell("C")),EsExterno=Flag("O"),AsesorRv=Flag("K"),AsesorRf=Flag("L"),OperadorRv=Flag("M"),OperadorRf=Flag("N")};
            p.OriginalName=Cell("B");
            var pending=resolutions.PendingPeople.SingleOrDefault(x=>x.Fila==p.Row);p.Excluded=pending is not null;p.ExclusionReason=pending?.Motivo;
            if(resolutions.CorporateEmails.TryGetValue(p.Row,out var confirmedEmail))p.Email=confirmedEmail??"";
            result.Add(p);var staff=personal.Where(x=>x["codper"]==p.Code&&p.Code.Length>0).ToArray();
            if(staff.Length!=1){p.Issues.Add("Codigo de personal ausente o sin coincidencia unica en OPERSAB.");continue;}
            var s=staff[0];p.Document=s["nudocide"];p.Name=string.Join(' ',new[]{s["apepat"],s["apemat"],s["nombre"]}.Where(x=>x.Length>0));
            if(s["apepat"].Length==0||s["nombre"].Length==0||p.Name.Length>100)p.Issues.Add("Nombre personal incompleto o incompatible con Nombre(100).");
            if(p.Group.Length>100)p.Issues.Add("Nombre de grupo incompatible con el limite de cien caracteres.");
            if(p.Office.Length is 0 or >100)p.Issues.Add("Falta una oficina valida de hasta cien caracteres.");
            if(s["tidocide"]!="02"||p.Document.Length!=8||!p.Document.All(char.IsAsciiDigit))p.Issues.Add("Tipo o numero de documento no compatible con Dni(8); requiere conciliacion.");
            if(p.OriginalDocument!=p.Document&&!(p.OriginalDocument.Length==7&&"0"+p.OriginalDocument==p.Document&&resolutions.ConfirmedLeadingZeroRows.Contains(p.Row)))
                p.Issues.Add("Documento del Excel distinto del original OPERSAB; confirmar explicitamente el cero inicial o corregir la fuente.");
            p.SourceEmail=s["email"];
            var emails=s["email"].Split([';',','],StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries).Where(Corporate).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            // Un NULL explicito significa dato pendiente, no volver silenciosamente al correo de personal.
            p.Email=resolutions.CorporateEmails.TryGetValue(p.Row,out var configuredEmail)?configuredEmail??"":emails.Length==1?emails[0]:"";
            if(!Corporate(p.Email)||p.Email.Length>100)p.Issues.Add("Falta un correo corporativo unico y confirmado compatible con Correo_Corporativo(100).");
            var matched=users.Where(x=>x["Dni"]==p.Document||x["Correo_Corporativo"].Equals(p.Email,StringComparison.OrdinalIgnoreCase)&&p.Email.Length>0||x["CodigoTrabajador"]==p.Code).ToArray();
            if(matched.Length>1)p.Issues.Add("DNI y correo identifican usuarios distintos o duplicados.");
            else if(matched.Length==1)
            {
                var u=matched[0];p.ExistingId=int.Parse(u["RepresentanteId"]);
                if(u["Dni"]!=p.Document)p.Issues.Add("Usuario existente con DNI diferente; no se actualiza automaticamente.");
                if(!u["Correo_Corporativo"].Equals(p.Email,StringComparison.OrdinalIgnoreCase))
                {
                    if(resolutions.ConfirmedExistingEmailUpdateRows.Contains(p.Row)&&u["Dni"]==p.Document&&Corporate(p.Email)
                        &&(u["CodigoTrabajador"].Length==0||u["CodigoTrabajador"]==p.Code))
                    {p.UpdateExistingEmail=true;p.PreviousEmail=u["Correo_Corporativo"];}
                    else p.Issues.Add("Usuario existente con correo diferente; requiere conciliacion explicita.");
                }
                if(u["CodigoTrabajador"].Length>0&&u["CodigoTrabajador"]!=p.Code)p.Issues.Add("El codigo del trabajador pertenece a otra identidad.");
            }
            foreach(var col in new[]{"D","E","F"}.Where(x=>Cell(x).Length>0))
            {
                var code=Cell(col);if(!gestores.Any(x=>x["gestor"]==code))p.Issues.Add($"Gestor {code} inexistente o inactivo.");else if(!p.Gestores.Contains(code))p.Gestores.Add(code);
            }
            if(p.Gestores.Count==0&&!resolutions.ConfirmedWithoutPortfolioRows.Contains(p.Row))p.Issues.Add("No hay gestores confirmados; confirme explicitamente si es una persona sin cartera propia.");
            if(p.Document.Length>0)
                p.ClientCodes=(await Query(source,"SELECT DISTINCT cosabcli FROM dbo.clientes WHERE tidocide=@tipo AND nudocide=@documento",null,("@tipo",s["tidocide"]),("@documento",p.Document))).Select(x=>x["cosabcli"]).Order().ToList();
            foreach(var (column,key) in new[]{("P","RV:ENVIO_ORDEN"),("Q","RV:ENVIO_OPERACION"),("R","RF:ENVIO_ORDEN"),("S","RF:ENVIO_OPERACION")})
            {
                var value=Cell(column);if(value=="="){p.Rules[key]=[p.Code];continue;}
                var codes=new List<string>();
                foreach(var alias in value.Split('/',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries))
                    if(resolutions.Aliases.TryGetValue(alias,out var code)&&personal.Count(x=>x["codper"]==code)==1)codes.Add(code);
                    else p.Issues.Add($"Responsable '{alias}' sin correspondencia explicita confirmada.");
                p.Rules[key]=codes.Distinct().Order().ToArray();if(codes.Count==0)p.Issues.Add($"Regla {key} sin responsables.");
            }
        }
        foreach(var p in result)
        {
            if(p.Code.Length>0&&result.Count(x=>x.Code==p.Code)>1)p.Issues.Add("Codigo duplicado en el lote.");
            if(p.Document.Length>0&&result.Count(x=>x.Document==p.Document)>1)p.Issues.Add("Documento duplicado en el lote.");
            if(p.Email.Length>0&&result.Count(x=>x.Email.Equals(p.Email,StringComparison.OrdinalIgnoreCase))>1)p.Issues.Add("Correo duplicado en el lote.");
            foreach(var target in p.Rules.Values.SelectMany(x=>x).Distinct())
                if(!result.Any(x=>x.Code==target))p.Issues.Add($"El responsable {target} no pertenece al lote conciliado; requiere incorporacion explicita.");
            p.Status=p.Excluded?"PENDIENTE_EXCLUIDO":p.Issues.Count>0?"PENDIENTE":p.ExistingId.HasValue?"EXISTENTE":"ALTA";
            if(p.Excluded)p.PendingData=new(p.Code.Length==0?null:p.Code,p.Document.Length==0?null:p.Document,Corporate(p.Email)&&p.Email.Length<=100?p.Email:null);
        }
        if(resolutions.MasterReaderCodes.Any(code=>result.Count(x=>x.Code==code)!=1))
            throw new InvalidOperationException("Un codigo de lector Master no identifica una unica fila del Excel.");
        var groups=BuildGroups(result);
        var pendingCodes=result.Where(x=>x.Excluded&&x.Code.Length>0).Select(x=>x.Code).ToHashSet();
        var deferred=result.Where(x=>!x.Excluded).SelectMany(p=>p.Rules.Select(rule=>new DeferredImportRule(p.Row,p.Code,rule.Key,
            rule.Value.Where(pendingCodes.Contains).Order().ToArray()))).Where(x=>x.PendingResponsibleCodes.Length>0).ToList();
        var sourceTarget=$"{source.DataSource}/{source.Database}";var datawebTarget=$"{db.DataSource}/{db.Database}";
        var fingerprint=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new{sourceTarget,datawebTarget,Rows=result,Groups=groups,DeferredRules=deferred})));
        return new(fingerprint,result,sourceTarget,datawebTarget,DateTimeOffset.UtcNow,groups,deferred);
    }
    public static List<ImportGroup> BuildGroups(IEnumerable<ImportPerson> rows)
    {
        var people=rows.ToArray();List<ImportGroup> plan=[new("Master",null,true)];
        void Add(ImportGroup group)
        {
            var previous=plan.SingleOrDefault(x=>x.Name.Equals(group.Name,StringComparison.OrdinalIgnoreCase));
            if(previous is null)plan.Add(group);
            else if(previous.Parent!=group.Parent||previous.GlobalRead!=group.GlobalRead)
                throw new InvalidOperationException($"El grupo '{group.Name}' tiene mas de un padre o coincide con un nivel distinto.");
        }
        foreach(var office in people.Select(x=>x.Office).Where(x=>x.Length>0).Distinct().Order())Add(new(office,"Master"));
        foreach(var p in people.Where(x=>x.Office.Length>0&&x.Group.Length>0).OrderBy(x=>x.Group))Add(new(p.Group,p.Office));
        return plan;
    }
    private static async Task<Dictionary<string,int>> EnsureGroups(SqlConnection db,SqlTransaction tx,IReadOnlyList<ImportGroup> plan,IReadOnlySet<int> globalReaders,int actor)
    {
        var groups=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        foreach(var g in plan)
        {
            object parent=g.Parent is null?DBNull.Value:groups[g.Parent];
            var result=await Query(db,"""
                IF (SELECT COUNT(*) FROM dbo.GrupoRepresentante WHERE Nombre=@nombre)>1 THROW 51110,'Nombre de grupo ambiguo',1;
                IF @global=1 AND EXISTS(SELECT 1 FROM dbo.GrupoRepresentante g JOIN dbo.GrupoRepresentanteMiembro m ON m.GrupoId=g.GrupoId
                 WHERE g.Nombre=@nombre AND g.PuedeConsultarTodosClientes=0 AND m.Activo=1
                 AND NOT EXISTS(SELECT 1 FROM OPENJSON(@lectores) j WHERE CONVERT(int,j.value)=m.RepresentanteId))
                 THROW 51166,'Master tiene integrantes no previstos; revisar antes de conceder consulta global',1;
                IF NOT EXISTS(SELECT 1 FROM dbo.GrupoRepresentante WHERE Nombre=@nombre)
                 INSERT dbo.GrupoRepresentante(Nombre,GrupoPadreId,PuedeConsultarTodosClientes,ModificadoPorId) VALUES(@nombre,@padre,@global,@actor);
                IF EXISTS(SELECT 1 FROM dbo.GrupoRepresentante WHERE Nombre=@nombre AND (Activo=0 OR (GrupoPadreId IS NOT NULL AND (GrupoPadreId<>@padre OR @padre IS NULL)) OR (@global=0 AND PuedeConsultarTodosClientes=1)))
                 THROW 51111,'Grupo inactivo, padre incompatible o consulta global no prevista; conciliar',1;
                UPDATE dbo.GrupoRepresentante SET GrupoPadreId=@padre,PuedeConsultarTodosClientes=@global,ModificadoPorId=@actor,FechaModificacionUtc=SYSUTCDATETIME()
                 WHERE Nombre=@nombre AND (ISNULL(GrupoPadreId,-1)<>ISNULL(@padre,-1) OR PuedeConsultarTodosClientes<>@global);
                SELECT GrupoId FROM dbo.GrupoRepresentante WHERE Nombre=@nombre;
                """,tx,("@nombre",g.Name),("@padre",parent),("@global",g.GlobalRead),("@actor",actor),("@lectores",JsonSerializer.Serialize(globalReaders)));
            groups.Add(g.Name,int.Parse(result.Single()["GrupoId"]));
        }
        return groups;
    }
    public async Task ApplyAsync(string excel,ImportResolutions resolutions,string expectedHash,int actor)
    {
        await using var source=new SqlConnection(opersabConnection);await source.OpenAsync();
        await using var db=new SqlConnection(datawebConnection);await db.OpenAsync();
        await using var tx=(SqlTransaction)await db.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            await Execute(db,tx,"DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource=N'OrdenesOnline.Representantes',@LockMode=N'Exclusive',@LockOwner=N'Transaction',@LockTimeout=10000; IF @r<0 THROW 51103,'Configuracion ocupada',1;");
            var admin=await Query(db,"SELECT RepresentanteId FROM dbo.UserRepresentante WHERE RepresentanteId=@actor AND Activo=1 AND EsAdmin=1",tx,("@actor",actor));
            if(admin.Count!=1)throw new InvalidOperationException("El actor no tiene autorizacion administrativa explicita.");
            var report=await Analyze(excel,resolutions,source,db,tx);
            if(report.Fingerprint!=expectedHash||report.Rows.Any(x=>!x.Excluded&&x.Issues.Count>0))throw new InvalidOperationException("La huella no coincide o hay pendientes no declarados. No se aplica ninguna fila.");
            var included=report.Rows.Where(x=>!x.Excluded).ToArray();
            if(included.Length==0)throw new InvalidOperationException("No hay personas listas para cargar.");
            foreach(var deferred in report.DeferredRules)
            {
                var owner=included.Single(x=>x.Code==deferred.CodigoTrabajador);if(owner.ExistingId is not int ownerId)continue;
                var parts=deferred.Rule.Split(':');
                if((await Query(db,"SELECT ReglaId FROM dbo.ReglaResponsable WHERE TitularRepresentanteId=@id AND TipoRenta=@renta AND Accion=@accion AND Activo=1",tx,("@id",ownerId),("@renta",parts[0]),("@accion",parts[1]))).Count>0)
                    throw new InvalidOperationException("Una regla pendiente ya tiene configuracion activa; revisar antes de continuar, no se sobrescribe.");
            }
            var ids=new Dictionary<string,int>();
            foreach(var p in included)
            {
                int id;
                if(p.ExistingId is int existing)
                {
                    id=existing;
                    if(p.UpdateExistingEmail)
                        await Execute(db,tx,"UPDATE dbo.UserRepresentante SET Correo_Corporativo=@nuevo WHERE RepresentanteId=@id AND Dni=@doc AND Correo_Corporativo=@anterior; IF @@ROWCOUNT<>1 THROW 51113,'El correo existente cambio; conciliar de nuevo',1;",("@nuevo",p.Email),("@id",id),("@doc",p.Document),("@anterior",p.PreviousEmail!));
                }
                else
                {
                    // Clave inicial aleatoria no revelada. El titular utiliza recuperacion de contrasena existente.
                    var password=Convert.ToHexString(RandomNumberGenerator.GetBytes(10));
                    var created=await Query(db,"DECLARE @encrypted varbinary(max); EXEC dbo.usp_EncryptText @password,@encrypted OUTPUT; IF @encrypted IS NULL THROW 51106,'No se pudo cifrar la clave inicial',1; INSERT dbo.UserRepresentante(Nombre,Dni,Correo_Corporativo,Password,CodigoTrabajador,EsExterno) OUTPUT inserted.RepresentanteId VALUES(@nombre,@doc,@correo,@encrypted,@code,@externo);",tx,("@password",password),("@nombre",p.Name),("@doc",p.Document),("@correo",p.Email),("@code",p.Code),("@externo",p.EsExterno));
                    id=int.Parse(created.Single()["RepresentanteId"]);
                }
                ids.Add(p.Code,id);
                await Execute(db,tx,"IF EXISTS(SELECT 1 FROM dbo.UserRepresentante WHERE RepresentanteId=@id AND CodigoTrabajador IS NOT NULL AND CodigoTrabajador<>@code) THROW 51107,'Codigo de trabajador incompatible',1; UPDATE dbo.UserRepresentante SET CodigoTrabajador=@code WHERE RepresentanteId=@id AND CodigoTrabajador IS NULL;",("@id",id),("@code",p.Code));
                if(!p.ExistingId.HasValue)
                    foreach(var account in p.ClientCodes)await Execute(db,tx,"IF NOT EXISTS(SELECT 1 FROM dbo.CodeRepresentante WHERE RepresentanteId=@id AND Cosabcli=@cuenta) INSERT dbo.CodeRepresentante VALUES(@id,@cuenta);",("@id",id),("@cuenta",account));
                foreach(var code in p.Gestores)await Execute(db,tx,"IF EXISTS(SELECT 1 FROM dbo.RepresentanteGestor WHERE RepresentanteId=@id AND CodigoGestor=@gestor AND Activo=0) THROW 51108,'Asignacion existente inactiva; resolver antes de importar',1; IF NOT EXISTS(SELECT 1 FROM dbo.RepresentanteGestor WHERE RepresentanteId=@id AND CodigoGestor=@gestor) INSERT dbo.RepresentanteGestor(RepresentanteId,CodigoGestor,ModificadoPorId) VALUES(@id,@gestor,@actor);",("@id",id),("@gestor",code),("@actor",actor));
            }
            var groupIds=await EnsureGroups(db,tx,report.Groups,included.Where(x=>x.MasterReader).Select(x=>ids[x.Code]).ToHashSet(),actor);
            foreach(var p in included)
            {
                var id=ids[p.Code];
                foreach(var (renta,asesor,operador) in new[]{("RV",p.AsesorRv,p.OperadorRv),("RF",p.AsesorRf,p.OperadorRf)})
                    await Execute(db,tx,"IF EXISTS(SELECT 1 FROM dbo.RepresentantePerfilRenta WHERE RepresentanteId=@id AND TipoRenta=@renta AND (EsAsesor<>@asesor OR EsOperador<>@operador)) THROW 51109,'Perfil existente diferente',1; IF NOT EXISTS(SELECT 1 FROM dbo.RepresentantePerfilRenta WHERE RepresentanteId=@id AND TipoRenta=@renta) INSERT dbo.RepresentantePerfilRenta(RepresentanteId,TipoRenta,EsAsesor,EsOperador,ModificadoPorId) VALUES(@id,@renta,@asesor,@operador,@actor);",("@id",id),("@renta",renta),("@asesor",asesor),("@operador",operador),("@actor",actor));
                foreach(var membership in new[]{(Name:p.Group.Length>0?p.Group:p.Office,Descendants:false)}.Concat(p.MasterReader?[(Name:"Master",Descendants:true)]:[]))
                    await Execute(db,tx,"IF EXISTS(SELECT 1 FROM dbo.GrupoRepresentanteMiembro WHERE GrupoId=@g AND RepresentanteId=@id AND Activo=0) THROW 51112,'Membresia inactiva; conciliar',1; IF NOT EXISTS(SELECT 1 FROM dbo.GrupoRepresentanteMiembro WHERE GrupoId=@g AND RepresentanteId=@id) INSERT dbo.GrupoRepresentanteMiembro(GrupoId,RepresentanteId,IncluyeDescendientes,ModificadoPorId) VALUES(@g,@id,@desc,@actor); IF @desc=1 UPDATE dbo.GrupoRepresentanteMiembro SET IncluyeDescendientes=1,ModificadoPorId=@actor,FechaModificacionUtc=SYSUTCDATETIME() WHERE GrupoId=@g AND RepresentanteId=@id AND IncluyeDescendientes=0;",("@g",groupIds[membership.Name]),("@id",id),("@desc",membership.Descendants),("@actor",actor));
                foreach(var rule in p.Rules)
                {
                    // Omitir la regla completa: nunca publicar una LISTA recortada por personas pendientes.
                    if(report.DeferredRules.Any(x=>x.Row==p.Row&&x.Rule==rule.Key))continue;
                    var parts=rule.Key.Split(':');var mode=rule.Value.Length==1&&rule.Value[0]==p.Code?"TITULAR":"LISTA";
                    var existing=await Query(db,"SELECT ReglaId,ModoResolucion FROM dbo.ReglaResponsable WHERE TitularRepresentanteId=@id AND TipoRenta=@renta AND Accion=@accion AND Activo=1",tx,("@id",id),("@renta",parts[0]),("@accion",parts[1]));
                    int ruleId;
                    if(existing.Count==0){var created=await Query(db,"INSERT dbo.ReglaResponsable(TitularRepresentanteId,TipoRenta,Accion,ModoResolucion,ModificadoPorId) OUTPUT inserted.ReglaId VALUES(@id,@renta,@accion,@modo,@actor)",tx,("@id",id),("@renta",parts[0]),("@accion",parts[1]),("@modo",mode),("@actor",actor));ruleId=int.Parse(created.Single()["ReglaId"]);
                        if(mode=="LISTA")foreach(var code in rule.Value)await Execute(db,tx,"INSERT dbo.ReglaResponsableOpcion VALUES(@regla,@persona)",("@regla",ruleId),("@persona",ids[code]));}
                    else
                    {
                        ruleId=int.Parse(existing.Single()["ReglaId"]);var options=await Query(db,"SELECT ResponsableRepresentanteId FROM dbo.ReglaResponsableOpcion WHERE ReglaId=@id",tx,("@id",ruleId));
                        if(existing[0]["ModoResolucion"]!=mode||mode=="LISTA"&&!options.Select(x=>int.Parse(x["ResponsableRepresentanteId"])).Order().SequenceEqual(rule.Value.Select(x=>ids[x]).Order()))throw new InvalidOperationException("Regla existente incompatible con el lote; resolver mediante administracion.");
                    }
                }
            }
            await Execute(db,tx,"INSERT dbo.RepresentanteConfiguracionAuditoria(ActorRepresentanteId,Entidad,Clave,DespuesJson) VALUES(@actor,'importacion',@hash,JSON_MODIFY(@json,'$.LoginSql',ORIGINAL_LOGIN()))",("@actor",actor),("@hash",report.Fingerprint),("@json",JsonSerializer.Serialize(new{report.Fingerprint,Origen="CLI",Rows=included.Select(x=>x.Row),PendingPeople=report.Rows.Where(x=>x.Excluded).Select(x=>new{x.Row,x.OriginalName,x.ExclusionReason,x.PendingData}),EmailCorrections=included.Where(x=>x.UpdateExistingEmail).Select(x=>new{x.Row,x.ExistingId,x.PreviousEmail,NewEmail=x.Email}),report.DeferredRules})));
            await tx.CommitAsync();
        }
        catch{await tx.RollbackAsync();throw;}
    }
    private static SqlCommand Command(SqlConnection db,string sql,SqlTransaction? tx,params (string,object)[] values)
    {var c=new SqlCommand(sql,db,tx){CommandTimeout=30};foreach(var (key,value) in values)c.Parameters.AddWithValue(key,value);return c;}
    private static async Task Execute(SqlConnection db,SqlTransaction tx,string sql,params(string,object)[] values){await using var c=Command(db,sql,tx,values);await c.ExecuteNonQueryAsync();}
    private static async Task<List<Dictionary<string,string>>> Query(SqlConnection db,string sql,SqlTransaction? tx=null,params(string,object)[] values)
    {await using var c=Command(db,sql,tx,values);await using var r=await c.ExecuteReaderAsync();var rows=new List<Dictionary<string,string>>();while(await r.ReadAsync()){var row=new Dictionary<string,string>();for(var i=0;i<r.FieldCount;i++)row[r.GetName(i)]=r.IsDBNull(i)?"":Convert.ToString(r.GetValue(i))!.Trim();rows.Add(row);}return rows;}
}
