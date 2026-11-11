/* PREPARACION de la transicion de usuarios actuales. Revisar y rellenar los parametros.
   ALCANCE LEGADO: solo infiere desde CodeRepresentante -> clientes.gestor. NO lee Excel.
   No detecta personas nuevas del libro ni usuarios ausentes del libro. SIN_GESTORES_RESUELTOS
   significa que esta cadena no resolvio un gestor; NO demuestra que no exista en el catalogo.
   Para conciliar Excel en ambos sentidos, generar Prepare RepresentanteGestor desde Excel.sql
   con la herramienta RepresentantesImport --prepare-gestores.
   Por defecto solo informa; no cambia CodeRepresentante ni reasigna clientes OPERSAB.
   El catalogo OPERSAB debe estar en el mismo servidor SQL; para otros servidores usar
   la conciliacion de la herramienta y las asignaciones administrativas verificadas.
*/
SET XACT_ABORT ON;
DECLARE @OpersabDatabase sysname=NULL; -- nombre de la base OPERSAB verificada, NO nombre de servidor
DECLARE @ActorRepresentanteId int=NULL;
DECLARE @Aplicar bit=0; -- mantener 0 para revisar; cambiar a 1 solo con autorizacion
IF @OpersabDatabase IS NULL OR DB_ID(@OpersabDatabase) IS NULL
 THROW 51120,'Indique una base OPERSAB existente y verificada en este servidor.',1;
IF OBJECT_ID('dbo.RepresentanteGestor','U') IS NULL THROW 51121,'Aplique primero Update 20261109 Representantes.sql.',1;
CREATE TABLE #Propuestas(RepresentanteId int NOT NULL,CodigoGestor varchar(6) NOT NULL,ExisteCatalogo bit NOT NULL,PRIMARY KEY(RepresentanteId,CodigoGestor));
DECLARE @sql nvarchar(max)=N'
 INSERT #Propuestas(RepresentanteId,CodigoGestor,ExisteCatalogo)
 SELECT DISTINCT cr.RepresentanteId,RTRIM(c.gestor),CONVERT(bit,CASE WHEN EXISTS(
  SELECT 1 FROM '+QUOTENAME(@OpersabDatabase)+N'.dbo.gestor g WHERE g.gestor=c.gestor AND g.estado<>''9'') THEN 1 ELSE 0 END)
 FROM dbo.CodeRepresentante cr JOIN '+QUOTENAME(@OpersabDatabase)+N'.dbo.clientes c ON c.cosabcli=cr.Cosabcli
 WHERE NULLIF(LTRIM(RTRIM(c.gestor)),'''') IS NOT NULL;';
EXEC sys.sp_executesql @sql;
SELECT p.*,CASE WHEN p.ExisteCatalogo=0 THEN 'CONFLICTO_CATALOGO'
 WHEN r.Activo=0 THEN 'ASIGNACION_INACTIVA_REVISAR' WHEN r.RepresentanteId IS NOT NULL THEN 'YA_EXISTE' ELSE 'CANDIDATO' END Resultado
FROM #Propuestas p LEFT JOIN dbo.RepresentanteGestor r ON r.RepresentanteId=p.RepresentanteId AND r.CodigoGestor=p.CodigoGestor;
SELECT u.RepresentanteId,u.Nombre,'SIN_GESTORES_RESUELTOS' Resultado FROM dbo.UserRepresentante u
WHERE NOT EXISTS(SELECT 1 FROM #Propuestas p WHERE p.RepresentanteId=u.RepresentanteId)
 AND NOT EXISTS(SELECT 1 FROM dbo.RepresentanteGestor r WHERE r.RepresentanteId=u.RepresentanteId AND r.Activo=1);
IF @Aplicar=0 BEGIN DROP TABLE #Propuestas; RETURN; END;
BEGIN TRY
 BEGIN TRANSACTION;
 DECLARE @lock int;
 EXEC @lock=sys.sp_getapplock @Resource=N'OrdenesOnline.Representantes',@LockMode=N'Exclusive',@LockOwner=N'Transaction',@LockTimeout=10000;
 IF @lock<0 THROW 51122,'Configuracion ocupada.',1;
 IF NOT EXISTS(SELECT 1 FROM dbo.UserRepresentante WHERE RepresentanteId=@ActorRepresentanteId AND Activo=1 AND EsAdmin=1)
  THROW 51123,'Indique un actor con permiso administrativo explicito.',1;
 IF EXISTS(SELECT 1 FROM #Propuestas WHERE ExisteCatalogo=0) OR EXISTS(
  SELECT 1 FROM #Propuestas p JOIN dbo.RepresentanteGestor r ON r.RepresentanteId=p.RepresentanteId AND r.CodigoGestor=p.CodigoGestor WHERE r.Activo=0)
  THROW 51124,'Hay conflictos de catalogo o asignaciones inactivas; no se aplica ninguna fila.',1;
 INSERT dbo.RepresentanteGestor(RepresentanteId,CodigoGestor,ModificadoPorId)
 SELECT p.RepresentanteId,p.CodigoGestor,@ActorRepresentanteId FROM #Propuestas p
 WHERE NOT EXISTS(SELECT 1 FROM dbo.RepresentanteGestor r WHERE r.RepresentanteId=p.RepresentanteId AND r.CodigoGestor=p.CodigoGestor);
 DECLARE @n int=@@ROWCOUNT;
 INSERT dbo.RepresentanteConfiguracionAuditoria(ActorRepresentanteId,Entidad,Clave,DespuesJson)
 VALUES(@ActorRepresentanteId,'transicion_cartera','CodeRepresentante',
  (SELECT @n AsignacionesAgregadas,@OpersabDatabase OpersabDatabase,ORIGINAL_LOGIN() LoginSql FOR JSON PATH,WITHOUT_ARRAY_WRAPPER));
 COMMIT TRANSACTION;
 DROP TABLE #Propuestas;
END TRY
BEGIN CATCH
 IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
 IF OBJECT_ID('tempdb..#Propuestas') IS NOT NULL DROP TABLE #Propuestas;
 THROW;
END CATCH;
