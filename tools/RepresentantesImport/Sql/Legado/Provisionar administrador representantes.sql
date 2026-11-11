/* Provisionamiento SQL explicito. No se ejecuta desde el API.
   Indicar identidades reales y revisar la vista previa antes de Confirmar=1.
   ActorRepresentanteId identifica al operador responsable de este cambio SQL;
   ORIGINAL_LOGIN deja constancia del principal tecnico, no de una sesion web.
*/
SET XACT_ABORT ON;
DECLARE @ActorRepresentanteId int=NULL;
DECLARE @AdministradorRepresentanteId int=NULL;
DECLARE @Confirmar bit=0;
IF @ActorRepresentanteId IS NULL OR @AdministradorRepresentanteId IS NULL
 THROW 51130,'Indique actor y administrador reales antes de ejecutar.',1;
IF NOT EXISTS(SELECT 1 FROM dbo.UserRepresentante WHERE RepresentanteId=@ActorRepresentanteId AND Activo=1)
 OR NOT EXISTS(SELECT 1 FROM dbo.UserRepresentante WHERE RepresentanteId=@AdministradorRepresentanteId AND Activo=1)
 THROW 51131,'Actor o administrador inexistente/inactivo.',1;
SELECT RepresentanteId,Nombre,EsAdmin FROM dbo.UserRepresentante
WHERE RepresentanteId IN (@ActorRepresentanteId,@AdministradorRepresentanteId);
IF @Confirmar=0 RETURN;
BEGIN TRY
 BEGIN TRANSACTION;
 DECLARE @lock int;
 EXEC @lock=sys.sp_getapplock @Resource=N'OrdenesOnline.Representantes',@LockMode=N'Exclusive',@LockOwner=N'Transaction',@LockTimeout=10000;
 IF @lock<0 THROW 51132,'Configuracion ocupada.',1;
 DECLARE @antes nvarchar(max)=(SELECT RepresentanteId,EsAdmin FROM dbo.UserRepresentante WHERE RepresentanteId=@AdministradorRepresentanteId FOR JSON PATH,WITHOUT_ARRAY_WRAPPER);
 UPDATE dbo.UserRepresentante SET EsAdmin=1
 WHERE RepresentanteId=@AdministradorRepresentanteId AND Activo=1 AND EsAdmin=0;
 IF @@ROWCOUNT>0
 INSERT dbo.RepresentanteConfiguracionAuditoria(ActorRepresentanteId,Entidad,Clave,AntesJson,DespuesJson)
 VALUES(@ActorRepresentanteId,'administrador',CONVERT(varchar(80),@AdministradorRepresentanteId),@antes,
  (SELECT @AdministradorRepresentanteId RepresentanteId,CONVERT(bit,1) EsAdmin,ORIGINAL_LOGIN() LoginSql,'Provisionamiento SQL' Origen FOR JSON PATH,WITHOUT_ARRAY_WRAPPER));
 COMMIT TRANSACTION;
END TRY
BEGIN CATCH
 IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
 THROW;
END CATCH;
