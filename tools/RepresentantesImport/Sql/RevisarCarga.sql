SET NOCOUNT ON;
CREATE TABLE #Admins(Orden int PRIMARY KEY,Nombre nvarchar(1000),Dni varchar(100),Correo nvarchar(1000),Id int NULL,Crear bit NOT NULL DEFAULT(0));
INSERT #Admins(Orden,Nombre,Dni,Correo)
 SELECT CONVERT(int,j.[key]),a.Nombre,a.Dni,a.Correo FROM OPENJSON(@Lote,'$.AdministradoresIniciales') j
 CROSS APPLY OPENJSON(j.value) WITH(Nombre nvarchar(1000),Dni varchar(100),Correo nvarchar(1000)) a;
IF EXISTS(SELECT 1 FROM #Admins WHERE NULLIF(LTRIM(RTRIM(Nombre)),N'') IS NULL OR LEN(Nombre)>100
 OR Dni IS NULL OR LEN(Dni)<>8 OR Dni LIKE '%[^0-9]%' OR Correo IS NULL OR LEN(Correo)>100
 OR Correo<>LTRIM(RTRIM(Correo)) OR Correo LIKE N'% %' OR Correo NOT LIKE N'_%@seminariosab.com.pe'
 OR LEN(Correo)-LEN(REPLACE(Correo,N'@',N''))<>1)
 OR EXISTS(SELECT Dni FROM #Admins GROUP BY Dni HAVING COUNT(*)>1)
 OR EXISTS(SELECT LOWER(Correo) FROM #Admins GROUP BY LOWER(Correo) HAVING COUNT(*)>1)
 THROW 51226,'Administradores iniciales invalidos o duplicados; revisar DNI y correo corporativo.',1;
CREATE TABLE #P(Fila int PRIMARY KEY,Codigo varchar(100),DocumentoExcel varchar(100),Dni varchar(100),NombreExcel nvarchar(1000),Nombre nvarchar(1000),Correo nvarchar(1000),CorreoOrigen nvarchar(1000),CorreoAnterior nvarchar(1000),CorregirCorreo bit,Excluida bit,Motivo nvarchar(300),PendingData nvarchar(max),ConfirmarCero bit,SinCartera bit,Oficina nvarchar(100),Grupo nvarchar(100),Master bit,EsExterno bit,AsesorRv bit,AsesorRf bit,OperadorRv bit,OperadorRf bit,Gestores nvarchar(max),Reglas nvarchar(max));
INSERT #P SELECT * FROM OPENJSON(@Lote,'$.Personas') WITH(
 Fila int,Codigo varchar(100) '$.CodigoTrabajador',DocumentoExcel varchar(100),Dni varchar(100),NombreExcel nvarchar(1000),Nombre nvarchar(1000),Correo nvarchar(1000),CorreoOrigen nvarchar(1000),CorreoAnterior nvarchar(1000),CorregirCorreo bit,Excluida bit,Motivo nvarchar(300),PendingData nvarchar(max) AS JSON,ConfirmarCero bit,SinCartera bit,Oficina nvarchar(100),Grupo nvarchar(100),Master bit,EsExterno bit,AsesorRv bit,AsesorRf bit,OperadorRv bit,OperadorRf bit,Gestores nvarchar(max) AS JSON,Reglas nvarchar(max) AS JSON);
CREATE TABLE #G(Orden int PRIMARY KEY,Nombre nvarchar(100) NOT NULL UNIQUE,Padre nvarchar(100),Global bit,Id int,IdPadre int);
INSERT #G(Orden,Nombre,Padre,Global) SELECT Orden,Nombre,Padre,[Global] FROM OPENJSON(@Lote,'$.Grupos') WITH(Orden int,Nombre nvarchar(100),Padre nvarchar(100),[Global] bit);
CREATE TABLE #UG(Fila int,CodigoGestor varchar(100),PRIMARY KEY(Fila,CodigoGestor));
INSERT #UG SELECT p.Fila,j.value FROM #P p CROSS APPLY OPENJSON(p.Gestores) j WHERE p.Excluida=0;
CREATE TABLE #R(Codigo varchar(100),Renta char(2),Accion varchar(20),Modo varchar(7),Diferida bit,Opciones nvarchar(max),ReglaId int,PRIMARY KEY(Codigo,Renta,Accion));
INSERT #R(Codigo,Renta,Accion,Modo,Diferida,Opciones)
 SELECT p.Codigo,j.Renta,j.Accion,j.Modo,j.Diferida,j.Opciones FROM #P p CROSS APPLY OPENJSON(p.Reglas)
 WITH(Renta char(2),Accion varchar(20),Modo varchar(7),Diferida bit,Opciones nvarchar(max) AS JSON) j WHERE p.Excluida=0;
CREATE TABLE #O(Codigo varchar(100),Renta char(2),Accion varchar(20),Responsable varchar(100),PRIMARY KEY(Codigo,Renta,Accion,Responsable));
INSERT #O SELECT r.Codigo,r.Renta,r.Accion,j.value FROM #R r CROSS APPLY OPENJSON(r.Opciones) j;
IF NOT EXISTS(SELECT 1 FROM #P WHERE Excluida=0) OR NOT EXISTS(SELECT 1 FROM #G WHERE Nombre=N'Master' AND Padre IS NULL AND [Global]=1)
 THROW 51205,'Lote vacio o sin jerarquia Master valida.',1;
IF EXISTS(SELECT 1 FROM #P WHERE Excluida=1 AND NULLIF(LTRIM(RTRIM(Motivo)),N'') IS NULL)
 THROW 51206,'Una exclusion no tiene motivo.',1;
IF EXISTS(SELECT Codigo FROM #P WHERE Excluida=0 GROUP BY Codigo HAVING COUNT(*)>1)
 OR EXISTS(SELECT Dni FROM #P WHERE Excluida=0 GROUP BY Dni HAVING COUNT(*)>1)
 OR EXISTS(SELECT LOWER(Correo) FROM #P WHERE Excluida=0 GROUP BY LOWER(Correo) HAVING COUNT(*)>1)
 THROW 51207,'Identidades duplicadas en el lote.',1;
IF EXISTS(SELECT 1 FROM #P WHERE Excluida=0 AND (LEN(Codigo)<>4 OR LEN(Dni)<>8 OR Dni LIKE '%[^0-9]%'
 OR NULLIF(Nombre,N'') IS NULL OR LEN(Nombre)>100 OR LEN(Correo)>100 OR Correo IS NULL
 OR Correo NOT LIKE N'%_@seminariosab.com.pe' OR Correo LIKE N'%@%@%' OR Correo LIKE N'% %' OR Correo LIKE N'%'+NCHAR(9)+N'%'
 OR Correo LIKE N'%'+NCHAR(10)+N'%' OR Correo LIKE N'%'+NCHAR(13)+N'%'))
 THROW 51208,'Datos obligatorios o correo corporativo invalidos en una fila incluida.',1;
IF EXISTS(SELECT 1 FROM #P p WHERE p.Excluida=0 AND (p.DocumentoExcel<>p.Dni AND NOT(p.ConfirmarCero=1 AND LEN(p.DocumentoExcel)=7 AND '0'+p.DocumentoExcel=p.Dni)))
 THROW 51209,'Documento Excel distinto del documento verificado.',1;
IF EXISTS(SELECT 1 FROM #G g LEFT JOIN #G parent ON parent.Nombre=g.Padre WHERE (g.Padre IS NOT NULL AND (parent.Orden IS NULL OR parent.Orden>=g.Orden)) OR (g.Padre IS NULL AND g.Nombre<>N'Master') OR (g.[Global]=1 AND g.Nombre<>N'Master'))
 THROW 51210,'Jerarquia incompleta, con ciclos o consulta global no prevista.',1;
IF EXISTS(SELECT 1 FROM #P p WHERE p.Excluida=0 AND NOT EXISTS(SELECT 1 FROM #G g WHERE g.Nombre=COALESCE(NULLIF(p.Grupo,N''),p.Oficina)
 AND (NULLIF(p.Grupo,N'') IS NULL AND g.Padre=N'Master' OR NULLIF(p.Grupo,N'') IS NOT NULL AND g.Padre=p.Oficina)))
 THROW 51210,'Oficina/subgrupo no coincide con la jerarquia del lote.',1;
IF EXISTS(SELECT 1 FROM #P p WHERE p.Excluida=0 AND (SELECT COUNT(*) FROM #R r WHERE r.Codigo=p.Codigo)<>4)
 OR EXISTS(SELECT 1 FROM #R WHERE Renta NOT IN('RV','RF') OR Accion NOT IN('ENVIO_ORDEN','ENVIO_OPERACION') OR Modo NOT IN('TITULAR','LISTA'))
 OR EXISTS(SELECT 1 FROM #R r WHERE NOT EXISTS(SELECT 1 FROM #O o WHERE o.Codigo=r.Codigo AND o.Renta=r.Renta AND o.Accion=r.Accion)
 OR r.Modo='TITULAR' AND ((SELECT COUNT(*) FROM #O o WHERE o.Codigo=r.Codigo AND o.Renta=r.Renta AND o.Accion=r.Accion)<>1
 OR NOT EXISTS(SELECT 1 FROM #O o WHERE o.Codigo=r.Codigo AND o.Renta=r.Renta AND o.Accion=r.Accion AND o.Responsable=r.Codigo)))
 OR EXISTS(SELECT 1 FROM #O o WHERE NOT EXISTS(SELECT 1 FROM #P p WHERE p.Codigo=o.Responsable))
 OR EXISTS(SELECT 1 FROM #R r WHERE r.Diferida<>CONVERT(bit,CASE WHEN EXISTS(SELECT 1 FROM #O o JOIN #P p ON p.Codigo=o.Responsable WHERE o.Codigo=r.Codigo AND o.Renta=r.Renta AND o.Accion=r.Accion AND p.Excluida=1) THEN 1 ELSE 0 END))
 THROW 51211,'Reglas incompletas o alternativas distintas del lote verificado.',1;

CREATE TABLE #S(Codigo varchar(4),Dni varchar(15),Tipo char(2),Correo nvarchar(1000),Nombre nvarchar(1000),ControlEnNombre bit);
CREATE TABLE #Catalogo(Codigo varchar(6) PRIMARY KEY);
CREATE TABLE #ClientesGestor(Codigo varchar(6) PRIMARY KEY,ClientesActivos bigint NOT NULL);
CREATE TABLE #Referencias(Codigo varchar(100),Cosabcli varchar(6),PRIMARY KEY(Codigo,Cosabcli));
CREATE TABLE #Legado(Id int,Codigo varchar(6),PRIMARY KEY(Id,Codigo));
DECLARE @sourceSql nvarchar(max)=N'
 INSERT #S SELECT s.codper,TRIM(@ws FROM s.nudocide),s.tidocide,TRIM(@ws FROM s.email),
 CONCAT(TRIM(@ws FROM s.apepat),CASE WHEN NULLIF(TRIM(@ws FROM s.apemat),'''') IS NULL THEN '''' ELSE '' ''+TRIM(@ws FROM s.apemat) END,CASE WHEN NULLIF(TRIM(@ws FROM s.nombre),'''') IS NULL THEN '''' ELSE '' ''+TRIM(@ws FROM s.nombre) END),
 CONVERT(bit,CASE WHEN CHARINDEX(CHAR(13),s.nombre)>0 OR CHARINDEX(CHAR(10),s.nombre)>0 OR CHARINDEX(CHAR(9),s.nombre)>0 THEN 1 ELSE 0 END)
 FROM '+QUOTENAME(@Origen)+N'.dbo.sab_personal s WITH(HOLDLOCK) WHERE EXISTS(SELECT 1 FROM #P p WHERE p.Codigo=s.codper);
 INSERT #Catalogo SELECT DISTINCT RTRIM(gestor) FROM '+QUOTENAME(@Origen)+N'.dbo.gestor WITH(HOLDLOCK) WHERE estado<>''9'';
 INSERT #ClientesGestor SELECT RTRIM(c.gestor),COUNT_BIG(*) FROM '+QUOTENAME(@Origen)+N'.dbo.clientes c WITH(HOLDLOCK)
 WHERE c.estado<>''9'' AND EXISTS(SELECT 1 FROM #UG g WHERE g.CodigoGestor=c.gestor) GROUP BY RTRIM(c.gestor);
 INSERT #Referencias SELECT DISTINCT p.Codigo,c.cosabcli FROM #P p JOIN '+QUOTENAME(@Origen)+N'.dbo.clientes c WITH(HOLDLOCK) ON c.tidocide=''02'' AND c.nudocide=p.Dni WHERE p.Excluida=0;
 IF @conservar=1 INSERT #Legado SELECT DISTINCT u.RepresentanteId,RTRIM(c.gestor) FROM dbo.UserRepresentante u WITH(HOLDLOCK)
 JOIN dbo.CodeRepresentante cr WITH(HOLDLOCK) ON cr.RepresentanteId=u.RepresentanteId JOIN '+QUOTENAME(@Origen)+N'.dbo.clientes c WITH(HOLDLOCK) ON c.cosabcli=cr.Cosabcli
 WHERE NULLIF(LTRIM(RTRIM(c.gestor)),'''') IS NOT NULL AND NOT EXISTS(SELECT 1 FROM #P p WHERE p.Dni=u.Dni OR NULLIF(p.Codigo,'''')=u.CodigoTrabajador);';
-- La columna CodigoTrabajador puede no existir todavia en una vista previa sobre la base original.
IF COL_LENGTH('dbo.UserRepresentante','CodigoTrabajador') IS NULL SET @sourceSql=REPLACE(@sourceSql,N' OR NULLIF(p.Codigo,'''')=u.CodigoTrabajador',N'');
-- Mismos caracteres de borde que String.Trim del analizador; no modifica OPERSAB ni recorta controles interiores.
DECLARE @ws nvarchar(40)=NCHAR(9)+NCHAR(10)+NCHAR(11)+NCHAR(12)+NCHAR(13)+NCHAR(32)+NCHAR(133)+NCHAR(160)+NCHAR(5760)+NCHAR(8192)+NCHAR(8193)+NCHAR(8194)+NCHAR(8195)+NCHAR(8196)+NCHAR(8197)+NCHAR(8198)+NCHAR(8199)+NCHAR(8200)+NCHAR(8201)+NCHAR(8202)+NCHAR(8232)+NCHAR(8233)+NCHAR(8239)+NCHAR(8287)+NCHAR(12288);
EXEC sys.sp_executesql @sourceSql,N'@conservar bit,@ws nvarchar(40)',@Conservar,@ws;
IF EXISTS(SELECT 1 FROM #P p WHERE p.Excluida=0 AND (SELECT COUNT(*) FROM #S s WHERE s.Codigo=p.Codigo)<>1)
 OR EXISTS(SELECT 1 FROM #P p JOIN #S s ON s.Codigo=p.Codigo WHERE p.Excluida=0 AND (ISNULL(s.Tipo,'')<>'02' OR ISNULL(s.Dni,'')<>p.Dni
 OR ISNULL(s.Correo,N'') COLLATE Latin1_General_100_CI_AS<>ISNULL(p.CorreoOrigen,N'') COLLATE Latin1_General_100_CI_AS
 OR s.Nombre COLLATE Latin1_General_100_CI_AS<>p.Nombre COLLATE Latin1_General_100_CI_AS))
 THROW 51212,'Personal OPERSAB cambio o no coincide con codigo/DNI/nombre/correo revisados. Regenere el lote.',1;
CREATE TABLE #ConflictosGestor(Origen varchar(30),Fila int,RepresentanteId int,Nombre nvarchar(1000),CodigoGestor varchar(100),Resultado varchar(40));
INSERT #ConflictosGestor
 SELECT 'EXCEL',p.Fila,NULL,p.Nombre,g.CodigoGestor,'FUERA_DEL_CATALOGO_ACTIVO'
 FROM #UG g JOIN #P p ON p.Fila=g.Fila LEFT JOIN #Catalogo c ON c.Codigo=g.CodigoGestor WHERE c.Codigo IS NULL OR LEN(g.CodigoGestor)>6
 UNION ALL
 SELECT 'CARTERA_FUERA_EXCEL',NULL,l.Id,u.Nombre,l.Codigo,'FUERA_DEL_CATALOGO_ACTIVO'
 FROM #Legado l JOIN dbo.UserRepresentante u ON u.RepresentanteId=l.Id LEFT JOIN #Catalogo c ON c.Codigo=l.Codigo WHERE c.Codigo IS NULL
 UNION ALL
 SELECT 'EXCEL',p.Fila,NULL,p.Nombre,NULL,'CARTERA_SIN_GESTOR_EN_LOTE'
 FROM #P p WHERE p.Excluida=0 AND p.SinCartera=0 AND NOT EXISTS(SELECT 1 FROM #UG g WHERE g.Fila=p.Fila);
IF EXISTS(SELECT 1 FROM #ConflictosGestor)
BEGIN
 SELECT Origen,Fila,RepresentanteId,Nombre,CodigoGestor,Resultado FROM #ConflictosGestor ORDER BY Origen,Fila,RepresentanteId,CodigoGestor;
 DECLARE @detalleGestor nvarchar(max),@errorGestor nvarchar(2048);
 SELECT @detalleGestor=STRING_AGG(CONVERT(nvarchar(max),CONCAT(Nombre,N' [',Origen,N', ',CASE WHEN RepresentanteId IS NULL THEN N'fila ' ELSE N'ID ' END,COALESCE(RepresentanteId,Fila),N']: ',COALESCE(CodigoGestor,N'sin gestor'))),N'; ')
 FROM (SELECT TOP(3) * FROM #ConflictosGestor ORDER BY Origen,Fila,RepresentanteId,CodigoGestor) d;
 SET @errorGestor=CONCAT(N'Gestor inexistente/inactivo o cartera no confirmada. ',LEFT(@detalleGestor,1750),N'. Revise el listado de conflictos; no se aplica ninguna fila.');
 THROW 51213,@errorGestor,1;
END;

CREATE TABLE #U(Id int PRIMARY KEY,Nombre nvarchar(1000),Dni varchar(100),Correo nvarchar(1000),Codigo varchar(100),Activo bit,Admin bit);
DECLARE @read nvarchar(max)=N'INSERT #U SELECT RepresentanteId,Nombre,Dni,LTRIM(RTRIM(Correo_Corporativo)),'
 +CASE WHEN COL_LENGTH('dbo.UserRepresentante','CodigoTrabajador') IS NULL THEN N'CAST(NULL AS varchar(4))' ELSE N'CodigoTrabajador' END+N','
 +CASE WHEN COL_LENGTH('dbo.UserRepresentante','Activo') IS NULL THEN N'CAST(1 AS bit)' ELSE N'Activo' END+N','
 +CASE WHEN COL_LENGTH('dbo.UserRepresentante','EsAdmin') IS NOT NULL THEN N'EsAdmin' WHEN COL_LENGTH('dbo.UserRepresentante','EsAdministradorRepresentantes') IS NOT NULL THEN N'EsAdministradorRepresentantes' ELSE N'CAST(0 AS bit)' END+N' FROM dbo.UserRepresentante WITH(HOLDLOCK);';
EXEC sys.sp_executesql @read;
IF EXISTS(SELECT Dni FROM #U GROUP BY Dni HAVING COUNT(*)>1) OR EXISTS(SELECT LOWER(Correo) FROM #U GROUP BY LOWER(Correo) HAVING COUNT(*)>1)
 THROW 51214,'Hay DNI/correos duplicados en usuarios existentes; no se fusionan ni se eliminan.',1;
CREATE TABLE #Mapa(Codigo varchar(100) PRIMARY KEY,Fila int,Id int,Nuevo bit,CorregirCorreo bit,CorreoAnterior nvarchar(1000));
INSERT #Mapa
 SELECT p.Codigo,p.Fila,COALESCE(u.Id,-p.Fila),CONVERT(bit,CASE WHEN u.Id IS NULL THEN 1 ELSE 0 END),
 CONVERT(bit,CASE WHEN u.Id IS NOT NULL AND LOWER(u.Correo)<>LOWER(p.Correo) THEN 1 ELSE 0 END),u.Correo
 FROM #P p OUTER APPLY(SELECT MIN(Id) Id,COUNT(*) Cantidad FROM #U u WHERE u.Dni=p.Dni OR LOWER(u.Correo)=LOWER(p.Correo) OR NULLIF(u.Codigo,'')=p.Codigo) match
 LEFT JOIN #U u ON u.Id=match.Id WHERE p.Excluida=0;
CREATE TABLE #ConflictosIdentidad(Fila int,Nombre nvarchar(1000),RepresentanteId int,Motivo varchar(60),DniActual varchar(100),DniEsperado varchar(100),CorreoActual nvarchar(1000),CorreoEsperado nvarchar(1000),CodigoActual varchar(100),CodigoEsperado varchar(100),Activo bit);
INSERT #ConflictosIdentidad
 SELECT p.Fila,p.Nombre,u.Id,r.Motivo,u.Dni,p.Dni,u.Correo,p.Correo,u.Codigo,p.Codigo,u.Activo
 FROM #P p JOIN #U u ON u.Dni=p.Dni OR LOWER(u.Correo)=LOWER(p.Correo) OR NULLIF(u.Codigo,'')=p.Codigo
 CROSS APPLY(SELECT COUNT(*) Cantidad FROM #U v WHERE v.Dni=p.Dni OR LOWER(v.Correo)=LOWER(p.Correo) OR NULLIF(v.Codigo,'')=p.Codigo) matches
 CROSS APPLY(VALUES
  ('DNI_DISTINTO',CASE WHEN u.Dni<>p.Dni THEN 1 ELSE 0 END),
  ('USUARIO_INACTIVO',CASE WHEN u.Activo=0 THEN 1 ELSE 0 END),
  ('CODIGO_TRABAJADOR_DISTINTO',CASE WHEN NULLIF(u.Codigo,'') IS NOT NULL AND u.Codigo<>p.Codigo THEN 1 ELSE 0 END),
  ('CORREO_DISTINTO_NO_AUTORIZADO',CASE WHEN LOWER(u.Correo)<>LOWER(p.Correo) AND p.CorregirCorreo=0 THEN 1 ELSE 0 END),
  ('CORREO_CAMBIO_DESPUES_DEL_LOTE',CASE WHEN LOWER(u.Correo)<>LOWER(p.Correo) AND p.CorregirCorreo=1 AND LOWER(u.Correo)<>LOWER(p.CorreoAnterior) THEN 1 ELSE 0 END),
  ('VARIOS_USUARIOS_COINCIDEN',CASE WHEN matches.Cantidad>1 THEN 1 ELSE 0 END)
 ) r(Motivo,Conflicto) WHERE p.Excluida=0 AND r.Conflicto=1;
IF EXISTS(SELECT 1 FROM #ConflictosIdentidad)
BEGIN
 SELECT * FROM #ConflictosIdentidad ORDER BY Fila,RepresentanteId,Motivo;
 DECLARE @detalleIdentidad nvarchar(max),@errorIdentidad nvarchar(2048);
 SELECT @detalleIdentidad=STRING_AGG(CONVERT(nvarchar(max),CONCAT(Nombre,N' [ID ',RepresentanteId,N']: ',Motivo,
  CASE WHEN Motivo LIKE 'CORREO%' THEN CONCAT(N' (actual: ',CorreoActual,N'; esperado: ',CorreoEsperado,N')') ELSE N'' END)),N'; ')
 FROM (SELECT TOP(3) * FROM #ConflictosIdentidad ORDER BY Fila,RepresentanteId,Motivo) d;
 SET @errorIdentidad=CONCAT(N'Identidad, correo o disponibilidad incompatible. ',LEFT(@detalleIdentidad,1750),N'. Revise el listado; no se aplica ninguna fila.');
 THROW 51215,@errorIdentidad,1;
END;
DECLARE @ActorInicial bit=0,@DniActor varchar(8)=NULL;
-- Las cuentas administrativas son adicionales al Excel y nunca se concilian solo por nombre.
IF EXISTS(SELECT 1 FROM #Admins a JOIN #U u ON u.Dni=a.Dni OR LOWER(u.Correo)=LOWER(a.Correo)
 WHERE u.Dni<>a.Dni OR LOWER(u.Correo)<>LOWER(a.Correo) OR u.Activo=0)
 OR EXISTS(SELECT 1 FROM #Admins a JOIN #P p ON p.Dni=a.Dni OR LOWER(p.Correo)=LOWER(a.Correo)
 WHERE p.Dni<>a.Dni OR LOWER(p.Correo)<>LOWER(a.Correo) OR p.Excluida=1)
 THROW 51227,'DNI/correo o estado incompatible con los administradores solicitados. No se fusionan ni reemplazan cuentas.',1;
UPDATE a SET Id=u.Id FROM #Admins a JOIN #U u ON u.Dni=a.Dni AND LOWER(u.Correo)=LOWER(a.Correo);
UPDATE a SET Crear=1 FROM #Admins a WHERE a.Id IS NULL AND NOT EXISTS(SELECT 1 FROM #P p WHERE p.Excluida=0 AND p.Dni=a.Dni);
IF @Actor IS NULL SELECT @Actor=Id FROM #U WHERE Dni=@PrimerDni AND Activo=1;
IF @Actor IS NOT NULL
BEGIN
 IF NOT EXISTS(SELECT 1 FROM #U WHERE Id=@Actor AND Activo=1) THROW 51216,'Actor inexistente/inactivo. Para una base nueva indique Actor=NULL y el DNI del primer administrador.',1;
 SELECT @DniActor=Dni FROM #U WHERE Id=@Actor;
END
ELSE SET @DniActor=@PrimerDni;
IF NOT EXISTS(SELECT 1 FROM #U WHERE Id=@Actor AND Activo=1 AND Admin=1)
BEGIN
 IF EXISTS(SELECT 1 FROM #U WHERE Activo=1 AND Admin=1) OR @PrimerDni IS NULL OR @DniActor<>@PrimerDni
  OR (NOT EXISTS(SELECT 1 FROM #U WHERE Dni=@PrimerDni AND Activo=1) AND NOT EXISTS(SELECT 1 FROM #P WHERE Excluida=0 AND Dni=@PrimerDni)
      AND NOT EXISTS(SELECT 1 FROM #Admins WHERE Dni=@PrimerDni))
  THROW 51217,'Actor sin permiso administrativo. El primer administrador requiere DNI explicito y ausencia de otro administrador activo.',1;
 SET @ActorInicial=1;
END;

CREATE TABLE #CG(Id int PRIMARY KEY,Nombre nvarchar(100),Padre int,Activo bit,Global bit);
CREATE TABLE #CM(Grupo int,Id int,Activo bit,Descendientes bit,PRIMARY KEY(Grupo,Id));
CREATE TABLE #CA(Id int,Codigo varchar(6),Activo bit,PRIMARY KEY(Id,Codigo));
CREATE TABLE #CP(Id int,Renta char(2),Asesor bit,Operador bit,PRIMARY KEY(Id,Renta));
CREATE TABLE #CR(Id int PRIMARY KEY,Titular int,Renta char(2),Accion varchar(20),Modo varchar(7));
CREATE TABLE #CO(Regla int,Id int,PRIMARY KEY(Regla,Id));
IF OBJECT_ID('dbo.GrupoRepresentante','U') IS NOT NULL
BEGIN
 SET @read=N'INSERT #CG SELECT GrupoId,Nombre,GrupoPadreId,Activo,'+CASE WHEN COL_LENGTH('dbo.GrupoRepresentante','PuedeConsultarTodosClientes') IS NULL THEN N'CAST(0 AS bit)' ELSE N'PuedeConsultarTodosClientes' END+N' FROM dbo.GrupoRepresentante WITH(HOLDLOCK);';
 EXEC sys.sp_executesql @read;
END;
IF OBJECT_ID('dbo.GrupoRepresentanteMiembro','U') IS NOT NULL EXEC(N'INSERT #CM SELECT GrupoId,RepresentanteId,Activo,IncluyeDescendientes FROM dbo.GrupoRepresentanteMiembro WITH(HOLDLOCK);');
IF OBJECT_ID('dbo.RepresentanteGestor','U') IS NOT NULL EXEC(N'INSERT #CA SELECT RepresentanteId,CodigoGestor,Activo FROM dbo.RepresentanteGestor WITH(HOLDLOCK);');
IF OBJECT_ID('dbo.RepresentantePerfilRenta','U') IS NOT NULL EXEC(N'INSERT #CP SELECT RepresentanteId,TipoRenta,EsAsesor,EsOperador FROM dbo.RepresentantePerfilRenta WITH(HOLDLOCK);');
IF OBJECT_ID('dbo.ReglaResponsable','U') IS NOT NULL EXEC(N'INSERT #CR SELECT ReglaId,TitularRepresentanteId,TipoRenta,Accion,ModoResolucion FROM dbo.ReglaResponsable WITH(HOLDLOCK) WHERE Activo=1;');
IF OBJECT_ID('dbo.ReglaResponsableOpcion','U') IS NOT NULL EXEC(N'INSERT #CO SELECT ReglaId,ResponsableRepresentanteId FROM dbo.ReglaResponsableOpcion WITH(HOLDLOCK);');
IF EXISTS(SELECT Nombre FROM #CG WHERE Nombre IN(SELECT Nombre FROM #G) GROUP BY Nombre HAVING COUNT(*)>1)
 THROW 51218,'Nombre de grupo existente ambiguo.',1;
UPDATE g SET Id=COALESCE(c.Id,-g.Orden-1) FROM #G g LEFT JOIN #CG c ON c.Nombre=g.Nombre;
UPDATE g SET IdPadre=p.Id FROM #G g LEFT JOIN #G p ON p.Nombre=g.Padre;
IF EXISTS(SELECT 1 FROM #G g JOIN #CG c ON c.Nombre=g.Nombre WHERE c.Activo=0 OR (c.Padre IS NOT NULL AND (g.IdPadre IS NULL OR c.Padre<>g.IdPadre)) OR c.Global=1 AND g.Global=0)
 OR EXISTS(SELECT 1 FROM #CG g JOIN #CM m ON m.Grupo=g.Id WHERE g.Nombre=N'Master' AND m.Activo=1 AND g.Global=0
 AND NOT EXISTS(SELECT 1 FROM #P p JOIN #Mapa x ON x.Codigo=p.Codigo WHERE p.Master=1 AND p.Excluida=0 AND x.Id=m.Id))
 THROW 51219,'Grupo inactivo, padre incompatible o integrantes Master no previstos.',1;
CREATE TABLE #Miembros(GrupoNombre nvarchar(100),Codigo varchar(100),Descendientes bit,PRIMARY KEY(GrupoNombre,Codigo));
INSERT #Miembros SELECT COALESCE(NULLIF(Grupo,N''),Oficina),Codigo,0 FROM #P WHERE Excluida=0;
INSERT #Miembros SELECT N'Master',Codigo,1 FROM #P WHERE Excluida=0 AND Master=1;
IF EXISTS(SELECT 1 FROM #Miembros m JOIN #G g ON g.Nombre=m.GrupoNombre JOIN #Mapa u ON u.Codigo=m.Codigo JOIN #CM c ON c.Grupo=g.Id AND c.Id=u.Id WHERE c.Activo=0)
 OR EXISTS(SELECT 1 FROM #UG g JOIN #Mapa u ON u.Fila=g.Fila JOIN #CA c ON c.Id=u.Id AND c.Codigo=g.CodigoGestor WHERE c.Activo=0)
 OR EXISTS(SELECT 1 FROM #Legado l JOIN #CA c ON c.Id=l.Id AND c.Codigo=l.Codigo WHERE c.Activo=0)
 THROW 51220,'Hay membresias o asignaciones desactivadas; no se reactivan.',1;
IF EXISTS(SELECT 1 FROM #P p JOIN #Mapa m ON m.Codigo=p.Codigo JOIN #CP c ON c.Id=m.Id
 WHERE (c.Renta='RV' AND (c.Asesor<>p.AsesorRv OR c.Operador<>p.OperadorRv)) OR (c.Renta='RF' AND (c.Asesor<>p.AsesorRf OR c.Operador<>p.OperadorRf)))
 THROW 51221,'Perfil descriptivo existente distinto; revisar antes de reemplazarlo.',1;
UPDATE r SET ReglaId=c.Id FROM #R r JOIN #Mapa m ON m.Codigo=r.Codigo JOIN #CR c ON c.Titular=m.Id AND c.Renta=r.Renta AND c.Accion=r.Accion;
IF EXISTS(SELECT 1 FROM #R r JOIN #CR c ON c.Id=r.ReglaId WHERE r.Diferida=1 OR c.Modo<>r.Modo
 OR r.Modo='TITULAR' AND EXISTS(SELECT 1 FROM #CO o WHERE o.Regla=c.Id)
 OR r.Modo='LISTA' AND (EXISTS(SELECT o.Id FROM #CO o WHERE o.Regla=c.Id EXCEPT SELECT m.Id FROM #O o JOIN #Mapa m ON m.Codigo=o.Responsable WHERE o.Codigo=r.Codigo AND o.Renta=r.Renta AND o.Accion=r.Accion)
 OR EXISTS(SELECT m.Id FROM #O o JOIN #Mapa m ON m.Codigo=o.Responsable WHERE o.Codigo=r.Codigo AND o.Renta=r.Renta AND o.Accion=r.Accion EXCEPT SELECT o.Id FROM #CO o WHERE o.Regla=c.Id)))
 THROW 51222,'Una regla existente es incompatible o debe quedar pendiente; no se recortan listas ni se sobrescriben reglas.',1;

-- Previsualizacion estricta: no escribe ni consume identidades de las tablas permanentes.
SELECT a.Nombre,a.Dni,a.Correo,a.Id RepresentanteId,
 CASE WHEN a.Crear=1 THEN 'ALTA_ADMINISTRADOR' WHEN u.Admin=1 THEN 'YA_ES_ADMINISTRADOR'
 WHEN u.Id IS NOT NULL THEN 'ACTIVAR_ESADMIN' ELSE 'ALTA_EN_LOTE_Y_ESADMIN' END Resultado
 FROM #Admins a LEFT JOIN #U u ON u.Id=a.Id ORDER BY a.Orden;
SELECT CASE WHEN @Aplicar=1 THEN 'APLICAR' ELSE 'REVISION_SIN_CAMBIOS' END Modo,JSON_VALUE(@Lote,'$.Fingerprint') Huella,
 (SELECT COUNT(*) FROM #Mapa) PersonasIncluidas,(SELECT COUNT(*) FROM #Mapa WHERE Nuevo=1) Altas,
 (SELECT COUNT(*) FROM #Mapa WHERE CorregirCorreo=1) CorreosACorregir,(SELECT COUNT(*) FROM #UG) AsignacionesGestorExcel,
 (SELECT COUNT(*) FROM #Legado) AsignacionesLegadasFueraExcel,(SELECT COUNT(*) FROM #G) Grupos,
 (SELECT COUNT(*)*2 FROM #Mapa) Perfiles,(SELECT COUNT(*) FROM #R WHERE Diferida=0) Reglas,
 (SELECT COUNT(*) FROM #P WHERE Excluida=1) PendientesDeclarados,@Actor ActorActual,@ActorInicial ProvisionarPrimerAdministrador,
 CONVERT(bit,CASE WHEN EXISTS(SELECT 1 FROM sys.symmetric_keys WHERE name='DATAWEB_KEY') AND EXISTS(SELECT 1 FROM sys.certificates WHERE name='DATAWEB_CERTIFICATE') THEN 1 ELSE 0 END) ClavesCifradoDisponibles;
SELECT p.Fila,p.NombreExcel,p.Codigo,p.Dni,p.Correo,m.Id RepresentanteId,
 CASE WHEN m.Nuevo=1 THEN 'ALTA_USUARIO_DATAWEB' WHEN m.CorregirCorreo=1 THEN 'CORREGIR_CORREO_USUARIO' ELSE 'USUARIO_EXISTENTE' END Resultado,
 CASE WHEN EXISTS(SELECT 1 FROM #UG g WHERE g.Fila=p.Fila) THEN 'GESTORES_VERIFICADOS' ELSE 'SIN_GESTORES_CONFIRMADO' END EstadoGestores,
 (SELECT STRING_AGG(CONVERT(varchar(max),g.CodigoGestor),', ') WITHIN GROUP(ORDER BY g.CodigoGestor) FROM #UG g WHERE g.Fila=p.Fila) Gestores,
 (SELECT COALESCE(SUM(c.ClientesActivos),0) FROM #UG g JOIN #ClientesGestor c ON c.Codigo=g.CodigoGestor WHERE g.Fila=p.Fila) ClientesActivosPorGestores,
 (SELECT COUNT(*) FROM #Referencias r WHERE r.Codigo=p.Codigo) ReferenciasPersonalesClientes
 FROM #P p JOIN #Mapa m ON m.Codigo=p.Codigo ORDER BY p.Fila;
SELECT Fila,NombreExcel,JSON_VALUE(PendingData,'$.CodigoTrabajador') CodigoTrabajador,JSON_VALUE(PendingData,'$.Dni') Dni,JSON_VALUE(PendingData,'$.CorreoCorporativo') CorreoCorporativo,Motivo FROM #P WHERE Excluida=1 ORDER BY Fila;
SELECT u.Id RepresentanteId,u.Nombre,'FUERA_DEL_EXCEL_SE_CONSERVA' Resultado,l.Codigo GestorLegado FROM #U u LEFT JOIN #Legado l ON l.Id=u.Id WHERE NOT EXISTS(SELECT 1 FROM #P p WHERE p.Dni=u.Dni OR NULLIF(p.Codigo,'')=u.Codigo) ORDER BY u.Id;
SELECT Codigo,Renta,Accion,'REGLA_PENDIENTE_COMPLETA' Resultado FROM #R WHERE Diferida=1;
SELECT Codigo,Nombre,'CONTROL_EN_NOMBRE_OPERSAB_REVISAR_FUENTE' Observacion FROM #S WHERE ControlEnNombre=1;
IF @Aplicar=1 EXEC sys.sp_executesql /*__APLICAR_CARGA__*/,N'@Actor int,@DniActor varchar(8),@ActorInicial bit,@Lote nvarchar(max)',@Actor,@DniActor,@ActorInicial,@Lote;
