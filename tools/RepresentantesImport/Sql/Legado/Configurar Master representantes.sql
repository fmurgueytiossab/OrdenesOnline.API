/* Plantilla de provisionamiento de consulta global. No ejecutada por el API.
   Completar destinos verificados y PersonasJson con CodigoTrabajador + Dni + Nombre.
   Por defecto solo informa. La aplicacion requiere actor administrador activo.
   No concede permisos de crear/ingresar ni cambia gestores, usuarios o contrasenas.
*/
SET XACT_ABORT ON;
DECLARE @ServidorEsperado sysname=NULL;
DECLARE @BaseDataweb sysname=NULL;
DECLARE @OpersabDatabase sysname=NULL;
DECLARE @ActorRepresentanteId int=NULL;
DECLARE @Aplicar bit=0;
DECLARE @PersonasJson nvarchar(max)=N'[]';
IF @ServidorEsperado IS NULL OR @BaseDataweb IS NULL OR @OpersabDatabase IS NULL
 OR DB_NAME()<>@BaseDataweb OR CONVERT(sysname,SERVERPROPERTY('ServerName'))<>@ServidorEsperado
 THROW 51161,'Complete y verifique servidor y bases antes de configurar Master.',1;
IF COL_LENGTH('dbo.GrupoRepresentante','PuedeConsultarTodosClientes') IS NULL
 THROW 51162,'Aplique Update 20261110 Consulta global representantes.sql.',1;
IF ISJSON(@PersonasJson)<>1 OR DB_ID(@OpersabDatabase) IS NULL THROW 51163,'Personas u origen invalidos.',1;
DROP TABLE IF EXISTS #MasterEsperados,#MasterIdentidad;
BEGIN TRY
 BEGIN TRANSACTION;
 DECLARE @lock int,@mode varchar(9)=CASE WHEN @Aplicar=1 THEN 'Exclusive' ELSE 'Shared' END;
 EXEC @lock=sys.sp_getapplock @Resource=N'OrdenesOnline.Representantes',@LockMode=@mode,@LockOwner=N'Transaction',@LockTimeout=10000;
 IF @lock<0 THROW 51154,'Configuracion ocupada.',1;
 CREATE TABLE #MasterEsperados(CodigoTrabajador varchar(4) PRIMARY KEY,Dni varchar(8) NOT NULL UNIQUE,Nombre nvarchar(100) NOT NULL);
 INSERT #MasterEsperados SELECT CodigoTrabajador,Dni,Nombre FROM OPENJSON(@PersonasJson)
 WITH(CodigoTrabajador varchar(4),Dni varchar(8),Nombre nvarchar(100));
 IF NOT EXISTS(SELECT 1 FROM #MasterEsperados) THROW 51163,'No hay personas verificadas para Master.',1;
 CREATE TABLE #MasterIdentidad(CodigoTrabajador varchar(4),Documento varchar(15),TipoDocumento char(2));
 DECLARE @sql nvarchar(max)=N'INSERT #MasterIdentidad SELECT p.codper,p.nudocide,p.tidocide
 FROM '+QUOTENAME(@OpersabDatabase)+N'.dbo.sab_personal p WITH(HOLDLOCK)
 WHERE EXISTS(SELECT 1 FROM #MasterEsperados e WHERE e.CodigoTrabajador=p.codper);';
 EXEC sys.sp_executesql @sql;
 SELECT e.*,u.RepresentanteId,CASE
 WHEN (SELECT COUNT(*) FROM #MasterIdentidad p WHERE p.CodigoTrabajador=e.CodigoTrabajador AND p.Documento=e.Dni AND p.TipoDocumento='02')<>1 THEN 'PERSONAL_NO_COINCIDE'
 WHEN u.Cantidad<>1 OR u.Activo<>1 OR (NULLIF(u.CodigoTrabajador,'') IS NOT NULL AND u.CodigoTrabajador<>e.CodigoTrabajador) THEN 'USUARIO_NO_COINCIDE_O_INACTIVO'
 ELSE 'LISTO' END Resultado
 FROM #MasterEsperados e OUTER APPLY(SELECT COUNT(*) Cantidad,MIN(RepresentanteId) RepresentanteId,MIN(CONVERT(int,Activo)) Activo,MIN(CodigoTrabajador) CodigoTrabajador
 FROM dbo.UserRepresentante WITH(HOLDLOCK) WHERE Dni=e.Dni) u;
 SELECT g.GrupoId,g.Nombre,g.PuedeConsultarTodosClientes,m.RepresentanteId,m.Activo,m.IncluyeDescendientes
 FROM dbo.GrupoRepresentante g WITH(HOLDLOCK) LEFT JOIN dbo.GrupoRepresentanteMiembro m WITH(HOLDLOCK) ON m.GrupoId=g.GrupoId WHERE g.Nombre=N'Master';
 IF @Aplicar=1
 BEGIN
  IF NOT EXISTS(SELECT 1 FROM dbo.UserRepresentante WITH(HOLDLOCK) WHERE RepresentanteId=@ActorRepresentanteId AND Activo=1 AND EsAdmin=1)
   THROW 51157,'Indique un actor administrador activo y autorizado.',1;
  IF EXISTS(SELECT 1 FROM #MasterEsperados e WHERE LEN(e.Dni)<>8 OR e.Dni LIKE '%[^0-9]%'
   OR (SELECT COUNT(*) FROM #MasterIdentidad p WHERE p.CodigoTrabajador=e.CodigoTrabajador)<>1
   OR NOT EXISTS(SELECT 1 FROM #MasterIdentidad p WHERE p.CodigoTrabajador=e.CodigoTrabajador AND p.Documento=e.Dni AND p.TipoDocumento='02')
   OR (SELECT COUNT(*) FROM dbo.UserRepresentante WITH(HOLDLOCK) WHERE Dni=e.Dni)<>1
   OR NOT EXISTS(SELECT 1 FROM dbo.UserRepresentante WITH(HOLDLOCK) WHERE Dni=e.Dni AND Activo=1 AND (CodigoTrabajador IS NULL OR CodigoTrabajador=e.CodigoTrabajador)))
   THROW 51164,'Identidad no verificada; no se concede consulta global.',1;
  IF (SELECT COUNT(*) FROM dbo.GrupoRepresentante WHERE Nombre=N'Master')>1
   OR EXISTS(SELECT 1 FROM dbo.GrupoRepresentante WHERE Nombre=N'Master' AND (Activo=0 OR GrupoPadreId IS NOT NULL))
   THROW 51165,'Master es ambiguo, inactivo o tiene un padre; conciliar.',1;
  IF EXISTS(SELECT 1 FROM dbo.GrupoRepresentante g JOIN dbo.GrupoRepresentanteMiembro m ON m.GrupoId=g.GrupoId
   WHERE g.Nombre=N'Master' AND m.Activo=1 AND NOT EXISTS(SELECT 1 FROM #MasterEsperados e JOIN dbo.UserRepresentante u ON u.Dni=e.Dni WHERE u.RepresentanteId=m.RepresentanteId))
   THROW 51166,'Master ya tiene otros integrantes activos; revisar su acceso antes de conceder consulta global.',1;
  IF EXISTS(SELECT 1 FROM dbo.GrupoRepresentante g JOIN dbo.GrupoRepresentanteMiembro m ON m.GrupoId=g.GrupoId JOIN dbo.UserRepresentante u ON u.RepresentanteId=m.RepresentanteId JOIN #MasterEsperados e ON e.Dni=u.Dni WHERE g.Nombre=N'Master' AND m.Activo=0)
   THROW 51167,'Una membresia Master fue desactivada; no se reactiva automaticamente.',1;
  IF NOT EXISTS(SELECT 1 FROM dbo.GrupoRepresentante WHERE Nombre=N'Master')
   INSERT dbo.GrupoRepresentante(Nombre,PuedeConsultarTodosClientes,ModificadoPorId) VALUES(N'Master',1,@ActorRepresentanteId);
  DECLARE @grupo int=(SELECT GrupoId FROM dbo.GrupoRepresentante WHERE Nombre=N'Master');
  UPDATE dbo.GrupoRepresentante SET PuedeConsultarTodosClientes=1,ModificadoPorId=@ActorRepresentanteId,FechaModificacionUtc=SYSUTCDATETIME() WHERE GrupoId=@grupo AND PuedeConsultarTodosClientes=0;
  INSERT dbo.GrupoRepresentanteMiembro(GrupoId,RepresentanteId,IncluyeDescendientes,ModificadoPorId)
   SELECT @grupo,u.RepresentanteId,1,@ActorRepresentanteId FROM #MasterEsperados e JOIN dbo.UserRepresentante u ON u.Dni=e.Dni
   WHERE NOT EXISTS(SELECT 1 FROM dbo.GrupoRepresentanteMiembro m WHERE m.GrupoId=@grupo AND m.RepresentanteId=u.RepresentanteId);
  UPDATE m SET IncluyeDescendientes=1,ModificadoPorId=@ActorRepresentanteId,FechaModificacionUtc=SYSUTCDATETIME()
   FROM dbo.GrupoRepresentanteMiembro m JOIN dbo.UserRepresentante u ON u.RepresentanteId=m.RepresentanteId JOIN #MasterEsperados e ON e.Dni=u.Dni
   WHERE m.GrupoId=@grupo AND m.IncluyeDescendientes=0;
  INSERT dbo.RepresentanteConfiguracionAuditoria(ActorRepresentanteId,Entidad,Clave,DespuesJson)
   VALUES(@ActorRepresentanteId,'consulta_global','Master',(SELECT ORIGINAL_LOGIN() LoginSql,JSON_QUERY(@PersonasJson) Personas FOR JSON PATH,WITHOUT_ARRAY_WRAPPER));
 END;
 COMMIT TRANSACTION;
 DROP TABLE IF EXISTS #MasterEsperados,#MasterIdentidad;
END TRY
BEGIN CATCH
 IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
 DROP TABLE IF EXISTS #MasterEsperados,#MasterIdentidad;
 THROW;
END CATCH;
