using System.Text.Json;
using System.Text;
using System.Security.Cryptography;

namespace OrdenesOnline.Tools.Import;

public sealed record AdministradorInicial(string Nombre,string Dni,string Correo);

public static class ConsolidatedUpdate
{
    public static string Generate(string folder,ImportReport report,string server,string database,string sourceDatabase,int? actor,string? firstAdministratorDni,
        IReadOnlyList<AdministradorInicial>? administrators=null)
    {
        if(report.Rows.Any(x=>!x.Excluded&&x.Issues.Count>0))throw new InvalidOperationException("Hay pendientes no declarados; no se genera un Update aplicable.");
        var payload=new {
            report.Fingerprint,report.GeneratedAtUtc,
            AdministradoresIniciales=administrators??[],
            Personas=report.Rows.Select(p=>new {
                Fila=p.Row,CodigoTrabajador=p.Code,DocumentoExcel=p.OriginalDocument,Dni=p.Document,NombreExcel=p.OriginalName,
                Nombre=p.Name,Correo=p.Excluded?null:p.Email,CorreoOrigen=p.SourceEmail,
                CorreoAnterior=p.PreviousEmail??p.Email,CorregirCorreo=p.UpdateExistingEmail,
                Excluida=p.Excluded,Motivo=p.ExclusionReason,p.PendingData,
                ConfirmarCero=p.OriginalDocument.Length==7&&"0"+p.OriginalDocument==p.Document,
                SinCartera=p.Gestores.Count==0,Oficina=p.Office,Grupo=p.Group,Master=p.MasterReader,
                p.EsExterno,p.AsesorRv,p.AsesorRf,p.OperadorRv,p.OperadorRf,p.Gestores,
                Reglas=p.Rules.Select(r=>new {Renta=r.Key.Split(':')[0],Accion=r.Key.Split(':')[1],
                    Modo=r.Value.Length==1&&r.Value[0]==p.Code?"TITULAR":"LISTA",Opciones=r.Value,
                    Diferida=report.DeferredRules.Any(x=>x.Row==p.Row&&x.Rule==r.Key)})
            }),
            Grupos=report.Groups.Select((g,i)=>new {Orden=i,Nombre=g.Name,Padre=g.Parent,Global=g.GlobalRead})
        };
        static string Sql(string? value)=>value is null?"NULL":"N'"+value.Replace("'","''")+"'";
        var payloadJson=JsonSerializer.Serialize(payload);
        var payloadHash=Convert.ToHexString(SHA256.HashData(Encoding.Unicode.GetBytes(payloadJson)));
        var schema=File.ReadAllText(Path.Combine(folder,"EsquemaRepresentantes.sql"));
        var baseSchema=File.ReadAllText(Path.Combine(folder,"CompletarBaseApi.sql"));
        var mutations=File.ReadAllText(Path.Combine(folder,"AplicarCarga.sql"));
        var load=File.ReadAllText(Path.Combine(folder,"RevisarCarga.sql")).Replace("/*__APLICAR_CARGA__*/",Sql(mutations));
        var header="""
            /* OrdenesOnline.API - UPDATE integral de la base existente o creada con el Create.
               Unico archivo necesario en SSMS para esquema + carga + Master + grupos + reglas.
               Incluye solicitudes de envio sin duplicados y retirada de NombreResponsableOperacion.
               Seleccione la base indicada. Aplicar=0 SOLO REVISA; Aplicar=1 aplica una transaccion.
               No requiere SQLCMD, Excel instalado, PowerShell, archivos JSON ni scripts auxiliares.
               El lote es una instantanea del Excel conciliado; revalida sus identidades contra OPERSAB.
               Los datos faltantes de las personas excluidas permanecen NULL en preparacion.
               ConservarCarterasFueraExcel mantiene las asignaciones legadas de usuarios fuera del lote.
               AdministradoresIniciales contiene exclusivamente las cuentas administrativas explicitamente solicitadas.
               DniPrimerAdministrador identifica al actor del primer arranque; no depende de IDs anteriores.
               Para una base vacia, ejecutar primero CREATE; restaurar las claves de cifrado antes de altas.
            */
            SET NOCOUNT ON;
            SET XACT_ABORT ON;
            DECLARE @Aplicar bit=0;
            DECLARE @ServidorEsperado sysname=__SERVER__;
            DECLARE @BaseDataweb sysname=__DATABASE__;
            DECLARE @OpersabDatabase sysname=__SOURCE__;
            DECLARE @ActorRepresentanteId int=__ACTOR__;
            DECLARE @DniPrimerAdministrador varchar(8)=__ADMIN__;
            DECLARE @ConservarCarterasFueraExcel bit=1;
            DECLARE @Lote nvarchar(max)=__PAYLOAD__;
            DECLARE @HuellaLote varbinary(32)=0x__PAYLOAD_HASH__;
            IF @ServidorEsperado IS NULL OR @BaseDataweb IS NULL OR @OpersabDatabase IS NULL
             OR DB_NAME()<>@BaseDataweb OR CONVERT(sysname,SERVERPROPERTY('ServerName'))<>@ServidorEsperado
             THROW 51200,'Servidor/base distintos del destino revisado. No se modifica ninguna fila.',1;
            IF DB_ID(@OpersabDatabase) IS NULL OR ISJSON(@Lote)<>1 THROW 51201,'Origen o lote invalido.',1;
            IF HASHBYTES('SHA2_256',CONVERT(varbinary(max),@Lote))<>@HuellaLote THROW 51225,'El lote fue modificado despues de generarlo. No edite el JSON integrado; regenere el Update.',1;
            IF OBJECT_ID('dbo.UserRepresentante','U') IS NULL OR OBJECT_ID('dbo.CodeRepresentante','U') IS NULL OR OBJECT_ID('dbo.Propuesta','U') IS NULL
             THROW 51202,'Faltan las tablas originales del API. Para una base vacia ejecute CREATE primero.',1;
            IF @@TRANCOUNT<>0 THROW 51203,'Ejecute este archivo sin una transaccion externa abierta.',1;
            BEGIN TRY
             BEGIN TRANSACTION;
             DECLARE @lock int,@mode varchar(9)=CASE WHEN @Aplicar=1 THEN 'Exclusive' ELSE 'Shared' END;
             EXEC @lock=sys.sp_getapplock @Resource=N'OrdenesOnline.Representantes',@LockMode=@mode,@LockOwner=N'Transaction',@LockTimeout=10000;
             IF @lock<0 THROW 51204,'Configuracion ocupada.',1;
            """;
        header=header.Replace("__SERVER__",Sql(server)).Replace("__DATABASE__",Sql(database)).Replace("__SOURCE__",Sql(sourceDatabase))
            .Replace("__ACTOR__",actor?.ToString()??"NULL").Replace("__ADMIN__",Sql(firstAdministratorDni))
            .Replace("__PAYLOAD__",Sql(payloadJson)).Replace("__PAYLOAD_HASH__",payloadHash);
        return header+"\n-- BEGIN ESQUEMA CONSOLIDADO\nIF @Aplicar=1\nBEGIN\n EXEC("+Sql(baseSchema)+");\n EXEC("+Sql(schema)+");\nEND;\n-- END ESQUEMA CONSOLIDADO\n"
            +"EXEC sys.sp_executesql "+Sql(load)+",N'@Aplicar bit,@Origen sysname,@Lote nvarchar(max),@Actor int,@PrimerDni varchar(8),@Conservar bit',@Aplicar,@OpersabDatabase,@Lote,@ActorRepresentanteId,@DniPrimerAdministrador,@ConservarCarterasFueraExcel;\n"
            +"COMMIT TRANSACTION;\nEND TRY\nBEGIN CATCH\n IF XACT_STATE()<>0 ROLLBACK TRANSACTION;\n THROW;\nEND CATCH;\n";
    }
}
