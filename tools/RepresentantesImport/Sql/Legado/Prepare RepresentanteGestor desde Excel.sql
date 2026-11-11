/* Plantilla: generar con RepresentantesImport --prepare-gestores.
   Contrasta Excel, sab_personal, catalogo gestor, clientes y DATAWEB en ambos sentidos.
   Solo asigna gestores a usuarios existentes. No crea/borra usuarios ni cambia sus cuentas.
   Excepciones por fila+codigo+documento+nombre+motivo, nunca por una cantidad tolerada.
*/
SET XACT_ABORT ON;
DECLARE @ServidorEsperado sysname=NULL;
DECLARE @BaseDataweb sysname=NULL;
DECLARE @OpersabDatabase sysname=NULL;
DECLARE @ActorRepresentanteId int=NULL;
DECLARE @Aplicar bit=0;
DECLARE @ExcelJson nvarchar(max)=N'[]';
DECLARE @ExcepcionesJson nvarchar(max)=N'[]';
IF @ServidorEsperado IS NULL OR @BaseDataweb IS NULL OR @OpersabDatabase IS NULL
 THROW 51150,'Genere este script desde el Excel y las conexiones verificadas.',1;
IF DB_NAME()<>@BaseDataweb OR CONVERT(sysname,SERVERPROPERTY('ServerName'))<>@ServidorEsperado
 THROW 51151,'Servidor/base distintos del destino revisado. No se aplica ninguna fila.',1;
IF DB_ID(@OpersabDatabase) IS NULL OR OBJECT_ID('dbo.RepresentanteGestor','U') IS NULL
 THROW 51152,'Falta OPERSAB o el esquema de asignaciones de DATAWEB.',1;
IF ISJSON(@ExcelJson)<>1 OR ISJSON(@ExcepcionesJson)<>1
 THROW 51153,'Datos JSON invalidos.',1;
DROP TABLE IF EXISTS #OO_Excel,#OO_GestoresExcel,#OO_Excepciones,#OO_Personal,#OO_Catalogo,#OO_Clientes,#OO_Resultado,#OO_Plan;
BEGIN TRY
 BEGIN TRANSACTION;
 DECLARE @lock int,@mode varchar(9)=CASE WHEN @Aplicar=1 THEN 'Exclusive' ELSE 'Shared' END;
 EXEC @lock=sys.sp_getapplock @Resource=N'OrdenesOnline.Representantes',@LockMode=@mode,@LockOwner=N'Transaction',@LockTimeout=10000;
 IF @lock<0 THROW 51154,'Configuracion ocupada.',1;
 CREATE TABLE #OO_Excel(Fila int NOT NULL PRIMARY KEY,CodigoTrabajador nvarchar(100),NombreExcel nvarchar(1000),DocumentoExcel nvarchar(1000),Gestores nvarchar(max));
 INSERT #OO_Excel SELECT Fila,CodigoTrabajador,NombreExcel,DocumentoExcel,Gestores
 FROM OPENJSON(@ExcelJson) WITH(Fila int,CodigoTrabajador nvarchar(100),NombreExcel nvarchar(1000),DocumentoExcel nvarchar(1000),Gestores nvarchar(max) AS JSON);
 IF NOT EXISTS(SELECT 1 FROM #OO_Excel) THROW 51155,'El lote Excel esta vacio.',1;
 CREATE TABLE #OO_GestoresExcel(Fila int NOT NULL,CodigoGestor nvarchar(100) NOT NULL,PRIMARY KEY(Fila,CodigoGestor));
 INSERT #OO_GestoresExcel SELECT DISTINCT e.Fila,CONVERT(nvarchar(100),j.value) FROM #OO_Excel e CROSS APPLY OPENJSON(e.Gestores) j;
 CREATE TABLE #OO_Excepciones(Fila int PRIMARY KEY,CodigoTrabajador nvarchar(100),DocumentoExcel nvarchar(1000),NombreExcel nvarchar(1000),Motivo nvarchar(300));
 INSERT #OO_Excepciones SELECT Fila,CodigoTrabajador,DocumentoExcel,NombreExcel,Motivo FROM OPENJSON(@ExcepcionesJson)
 WITH(Fila int,CodigoTrabajador nvarchar(100),DocumentoExcel nvarchar(1000),NombreExcel nvarchar(1000),Motivo nvarchar(300));
 IF EXISTS(SELECT 1 FROM #OO_Excepciones x LEFT JOIN #OO_Excel e ON e.Fila=x.Fila WHERE e.Fila IS NULL
  OR ISNULL(e.CodigoTrabajador,'') COLLATE Latin1_General_100_BIN2<>ISNULL(x.CodigoTrabajador,'') COLLATE Latin1_General_100_BIN2
  OR ISNULL(e.DocumentoExcel,'') COLLATE Latin1_General_100_BIN2<>ISNULL(x.DocumentoExcel,'') COLLATE Latin1_General_100_BIN2
  OR ISNULL(e.NombreExcel,'') COLLATE Latin1_General_100_BIN2<>ISNULL(x.NombreExcel,'') COLLATE Latin1_General_100_BIN2
  OR NULLIF(LTRIM(RTRIM(x.Motivo)),'') IS NULL)
  THROW 51156,'Una excepcion no coincide con la identidad original del Excel o carece de motivo.',1;
 CREATE TABLE #OO_Personal(CodigoTrabajador varchar(4),TipoDocumento char(2),Documento varchar(15));
 CREATE TABLE #OO_Catalogo(CodigoGestor varchar(6) PRIMARY KEY);
 CREATE TABLE #OO_Clientes(Cosabcli varchar(6),TipoDocumento char(2),Documento varchar(15),CodigoGestor varchar(6));
 DECLARE @sql nvarchar(max)=N'
  INSERT #OO_Personal SELECT codper,tidocide,RTRIM(nudocide) FROM '+QUOTENAME(@OpersabDatabase)+N'.dbo.sab_personal WITH(HOLDLOCK);
  INSERT #OO_Catalogo SELECT DISTINCT RTRIM(gestor) FROM '+QUOTENAME(@OpersabDatabase)+N'.dbo.gestor WITH(HOLDLOCK) WHERE estado<>''9'';
  INSERT #OO_Clientes SELECT c.cosabcli,c.tidocide,RTRIM(c.nudocide),RTRIM(c.gestor)
  FROM '+QUOTENAME(@OpersabDatabase)+N'.dbo.clientes c WITH(HOLDLOCK)
  WHERE EXISTS(SELECT 1 FROM dbo.CodeRepresentante cr WITH(HOLDLOCK) WHERE cr.Cosabcli=c.cosabcli)
     OR EXISTS(SELECT 1 FROM #OO_Personal p JOIN #OO_Excel e ON e.CodigoTrabajador=p.CodigoTrabajador WHERE p.Documento=c.nudocide);';
 EXEC sys.sp_executesql @sql;
 SELECT e.*,p.Documento DocumentoPersonal,p.Cantidad CoincidenciasPersonal,u.RepresentanteId,u.Cantidad CoincidenciasDataweb,
  CONVERT(bit,CASE WHEN x.Fila IS NULL THEN 0 ELSE 1 END) Excluida,x.Motivo MotivoExclusion,
  CONVERT(varchar(70),CASE
   WHEN p.Cantidad<>1 THEN 'PERSONAL_NO_IDENTIFICADO'
   WHEN ISNULL(p.TipoDocumento,'')<>'02' OR LEN(ISNULL(p.Documento,''))<>8 OR p.Documento LIKE '%[^0-9]%' THEN 'DOCUMENTO_PERSONAL_NO_COMPATIBLE'
   WHEN ISNULL(e.DocumentoExcel,'')<>p.Documento AND NOT(LEN(ISNULL(e.DocumentoExcel,''))=7 AND e.DocumentoExcel NOT LIKE '%[^0-9]%' AND '0'+e.DocumentoExcel=p.Documento) THEN 'DOCUMENTO_EXCEL_NO_COINCIDE'
   WHEN u.Cantidad=0 THEN 'NO_EXISTE_EN_DATAWEB'
   WHEN u.Cantidad>1 THEN 'IDENTIDAD_AMBIGUA_DATAWEB'
   WHEN u.Documento<>p.Documento OR (NULLIF(u.CodigoTrabajador,'') IS NOT NULL AND u.CodigoTrabajador<>e.CodigoTrabajador) THEN 'IDENTIDAD_DATAWEB_NO_COINCIDE'
   WHEN NOT EXISTS(SELECT 1 FROM #OO_GestoresExcel g WHERE g.Fila=e.Fila) THEN 'SIN_GESTOR_EN_EXCEL'
   WHEN EXISTS(SELECT 1 FROM #OO_GestoresExcel g LEFT JOIN #OO_Catalogo c ON c.CodigoGestor=g.CodigoGestor WHERE g.Fila=e.Fila AND (c.CodigoGestor IS NULL OR LEN(g.CodigoGestor)>6)) THEN 'GESTOR_NO_EXISTE_O_INACTIVO_EN_CATALOGO'
   WHEN EXISTS(SELECT 1 FROM #OO_GestoresExcel g JOIN dbo.RepresentanteGestor r WITH(HOLDLOCK) ON r.RepresentanteId=u.RepresentanteId AND r.CodigoGestor=g.CodigoGestor WHERE g.Fila=e.Fila AND r.Activo=0) THEN 'ASIGNACION_EXISTENTE_INACTIVA_NO_SE_REACTIVA'
   ELSE 'LISTO' END) Estado,
  CONVERT(varchar(80),CASE WHEN e.DocumentoExcel<>p.Documento AND '0'+e.DocumentoExcel=p.Documento THEN 'DNI_EXCEL_SIN_CERO_INICIAL_CONFIRMADO_POR_CODIGO_Y_PERSONAL' ELSE '' END) AdvertenciaDocumento
 INTO #OO_Resultado FROM #OO_Excel e
 OUTER APPLY(SELECT COUNT(*) Cantidad,MIN(Documento) Documento,MIN(TipoDocumento) TipoDocumento FROM #OO_Personal p WHERE p.CodigoTrabajador=e.CodigoTrabajador AND NULLIF(e.CodigoTrabajador,'') IS NOT NULL) p
 OUTER APPLY(SELECT COUNT(*) Cantidad,MIN(RepresentanteId) RepresentanteId,MIN(Dni) Documento,MIN(CodigoTrabajador) CodigoTrabajador
  FROM dbo.UserRepresentante u WITH(HOLDLOCK) WHERE (u.CodigoTrabajador=e.CodigoTrabajador AND NULLIF(e.CodigoTrabajador,'') IS NOT NULL)
  OR (p.Cantidad=1 AND u.Dni=p.Documento)) u
 LEFT JOIN #OO_Excepciones x ON x.Fila=e.Fila;
 UPDATE r SET Estado='TRABAJADOR_DUPLICADO_EN_EXCEL' FROM #OO_Resultado r WHERE NULLIF(r.CodigoTrabajador,'') IS NOT NULL
 AND EXISTS(SELECT 1 FROM #OO_Resultado r2 WHERE r2.CodigoTrabajador=r.CodigoTrabajador AND r2.Fila<>r.Fila);
 UPDATE r SET Estado='USUARIO_REPETIDO_PARA_PERSONAS_DISTINTAS' FROM #OO_Resultado r WHERE r.CoincidenciasDataweb=1
 AND EXISTS(SELECT 1 FROM #OO_Resultado r2 WHERE r2.RepresentanteId=r.RepresentanteId AND r2.Fila<>r.Fila AND r2.CodigoTrabajador<>r.CodigoTrabajador);
 SELECT r.Fila,r.NombreExcel,r.CodigoTrabajador,r.DocumentoExcel,r.DocumentoPersonal,r.RepresentanteId,r.CoincidenciasDataweb,
  r.Gestores GestoresExcel,r.Estado,r.AdvertenciaDocumento,r.Excluida,r.MotivoExclusion,
  (SELECT cr.Cosabcli,c.CodigoGestor FROM dbo.CodeRepresentante cr LEFT JOIN #OO_Clientes c ON c.Cosabcli=cr.Cosabcli WHERE cr.RepresentanteId=r.RepresentanteId FOR JSON PATH) CuentasReferencia,
  (SELECT c.Cosabcli,c.CodigoGestor FROM #OO_Clientes c WHERE c.TipoDocumento='02' AND c.Documento=r.DocumentoPersonal FOR JSON PATH) CuentasPersonales
 FROM #OO_Resultado r ORDER BY r.Fila;
 SELECT u.RepresentanteId,u.Nombre,u.Dni,u.CodigoTrabajador,'SIN_COINCIDENCIA_EN_EXCEL_SE_CONSERVA' Resultado
 FROM dbo.UserRepresentante u WITH(HOLDLOCK) WHERE NOT EXISTS(SELECT 1 FROM #OO_Resultado r
  WHERE (NULLIF(r.CodigoTrabajador,'') IS NOT NULL AND r.CodigoTrabajador=u.CodigoTrabajador)
     OR (r.CoincidenciasPersonal=1 AND r.DocumentoPersonal=u.Dni)) ORDER BY u.RepresentanteId;
 SELECT DISTINCT r.Fila,r.RepresentanteId,CONVERT(varchar(6),g.CodigoGestor) CodigoGestor
 INTO #OO_Plan FROM #OO_Resultado r JOIN #OO_GestoresExcel g ON g.Fila=r.Fila WHERE r.Estado='LISTO' AND r.Excluida=0;
 SELECT p.*,CASE WHEN rg.RepresentanteId IS NULL THEN 'CANDIDATO' ELSE 'YA_EXISTE' END Resultado
 FROM #OO_Plan p LEFT JOIN dbo.RepresentanteGestor rg WITH(HOLDLOCK) ON rg.RepresentanteId=p.RepresentanteId AND rg.CodigoGestor=p.CodigoGestor ORDER BY p.Fila,p.CodigoGestor;
 IF @Aplicar=1
 BEGIN
  IF NOT EXISTS(SELECT 1 FROM dbo.UserRepresentante WITH(HOLDLOCK) WHERE RepresentanteId=@ActorRepresentanteId AND Activo=1 AND EsAdmin=1)
   THROW 51157,'Indique un actor administrador activo y autorizado.',1;
  IF EXISTS(SELECT 1 FROM #OO_Resultado WHERE Estado<>'LISTO' AND Excluida=0)
   THROW 51158,'Hay pendientes no exceptuados. Revise el resultado completo; no se aplica ninguna fila.',1;
  INSERT dbo.RepresentanteGestor(RepresentanteId,CodigoGestor,ModificadoPorId)
  SELECT DISTINCT p.RepresentanteId,p.CodigoGestor,@ActorRepresentanteId FROM #OO_Plan p
  WHERE NOT EXISTS(SELECT 1 FROM dbo.RepresentanteGestor r WITH(UPDLOCK,HOLDLOCK) WHERE r.RepresentanteId=p.RepresentanteId AND r.CodigoGestor=p.CodigoGestor);
  DECLARE @agregadas int=@@ROWCOUNT;
  INSERT dbo.RepresentanteConfiguracionAuditoria(ActorRepresentanteId,Entidad,Clave,DespuesJson)
  VALUES(@ActorRepresentanteId,'gestores_desde_excel','lote',
   (SELECT @agregadas AsignacionesAgregadas,ORIGINAL_LOGIN() LoginSql,JSON_QUERY(@ExcelJson) Excel,JSON_QUERY(@ExcepcionesJson) Excepciones FOR JSON PATH,WITHOUT_ARRAY_WRAPPER));
 END;
 COMMIT TRANSACTION;
 DROP TABLE IF EXISTS #OO_Excel,#OO_GestoresExcel,#OO_Excepciones,#OO_Personal,#OO_Catalogo,#OO_Clientes,#OO_Resultado,#OO_Plan;
END TRY
BEGIN CATCH
 IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
 DROP TABLE IF EXISTS #OO_Excel,#OO_GestoresExcel,#OO_Excepciones,#OO_Personal,#OO_Catalogo,#OO_Clientes,#OO_Resultado,#OO_Plan;
 THROW;
END CATCH;
