/* Actualizacion incremental DATAWEB. No carga personas ni gestores ni concede administradores.
   Ejecutar solo tras respaldo/revision. Repetible; conserva CodeRepresentante y datos historicos.
   La activacion funcional requiere cargar/validar asignaciones y reglas (ver README).
*/
SET XACT_ABORT ON;
IF OBJECT_ID(N'dbo.UserRepresentante',N'U') IS NULL OR OBJECT_ID(N'dbo.CodeRepresentante',N'U') IS NULL
 OR OBJECT_ID(N'dbo.Propuesta',N'U') IS NULL
 THROW 51100, 'Faltan las tablas base de DATAWEB; no ejecutar UPDATE en una base vacia.', 1;
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID(N'dbo.CodeRepresentante') AND name='Cosabcli' AND (TYPE_NAME(user_type_id)<>'char' OR max_length<>6))
 THROW 51101, 'CodeRepresentante.Cosabcli no coincide con el esquema verificado char(6).', 1;
BEGIN TRY
 BEGIN TRANSACTION;
 -- Compatibilidad con instalaciones que ya aplicaron el nombre anterior.
 IF COL_LENGTH('dbo.UserRepresentante','CodigoPersonalOpersab') IS NOT NULL
 BEGIN
  IF COL_LENGTH('dbo.UserRepresentante','CodigoTrabajador') IS NOT NULL
   THROW 51140,'Existen ambos nombres del codigo de trabajador; conciliar antes de actualizar.',1;
  IF EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('dbo.UserRepresentante') AND name='UX_UserRepresentante_CodigoPersonal')
   DROP INDEX UX_UserRepresentante_CodigoPersonal ON dbo.UserRepresentante;
  EXEC sys.sp_rename N'dbo.UserRepresentante.CodigoPersonalOpersab',N'CodigoTrabajador',N'COLUMN';
 END;
 IF COL_LENGTH('dbo.UserRepresentante','CodigoTrabajador') IS NULL
  ALTER TABLE dbo.UserRepresentante ADD CodigoTrabajador varchar(4) NULL;
 IF COL_LENGTH('dbo.UserRepresentante','Activo') IS NULL
  ALTER TABLE dbo.UserRepresentante ADD Activo bit NOT NULL CONSTRAINT DF_UserRepresentante_Activo DEFAULT(1) WITH VALUES;
 IF COL_LENGTH('dbo.UserRepresentante','EsAdministradorRepresentantes') IS NOT NULL
 BEGIN
  IF COL_LENGTH('dbo.UserRepresentante','EsAdmin') IS NOT NULL
   THROW 51141,'Existen EsAdmin y EsAdministradorRepresentantes; conciliar antes de actualizar.',1;
  EXEC sys.sp_rename N'dbo.UserRepresentante.EsAdministradorRepresentantes',N'EsAdmin',N'COLUMN';
 END;
 IF COL_LENGTH('dbo.UserRepresentante','EsAdmin') IS NULL
  ALTER TABLE dbo.UserRepresentante ADD EsAdmin bit NOT NULL CONSTRAINT DF_UserRepresentante_Admin DEFAULT(0) WITH VALUES;
 IF COL_LENGTH('dbo.UserRepresentante','EsExterno') IS NULL
  ALTER TABLE dbo.UserRepresentante ADD EsExterno bit NOT NULL CONSTRAINT DF_UserRepresentante_Externo DEFAULT(0) WITH VALUES;
 IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('dbo.UserRepresentante') AND name='UX_UserRepresentante_CodigoTrabajador')
  EXEC(N'CREATE UNIQUE INDEX UX_UserRepresentante_CodigoTrabajador ON dbo.UserRepresentante(CodigoTrabajador) WHERE CodigoTrabajador IS NOT NULL;');
 -- Los duplicados requieren correccion explicita; nunca se borran ni se fusionan usuarios.
 IF EXISTS(SELECT Dni FROM dbo.UserRepresentante GROUP BY Dni HAVING COUNT(*)>1)
  OR EXISTS(SELECT LOWER(LTRIM(RTRIM(Correo_Corporativo))) FROM dbo.UserRepresentante GROUP BY LOWER(LTRIM(RTRIM(Correo_Corporativo))) HAVING COUNT(*)>1)
  THROW 51104,'Hay DNI o correos duplicados. Conciliar antes de aplicar la actualizacion.',1;
 IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('dbo.UserRepresentante') AND name='UX_UserRepresentante_Dni')
  CREATE UNIQUE INDEX UX_UserRepresentante_Dni ON dbo.UserRepresentante(Dni);
 IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('dbo.UserRepresentante') AND name='UX_UserRepresentante_Correo')
  CREATE UNIQUE INDEX UX_UserRepresentante_Correo ON dbo.UserRepresentante(Correo_Corporativo);
 IF OBJECT_ID('dbo.RepresentanteGestor','U') IS NULL
 CREATE TABLE dbo.RepresentanteGestor(
  RepresentanteId int NOT NULL, CodigoGestor varchar(6) NOT NULL, Activo bit NOT NULL DEFAULT(1),
  ModificadoPorId int NOT NULL, FechaModificacionUtc datetime2(3) NOT NULL DEFAULT(SYSUTCDATETIME()),
  CONSTRAINT PK_RepresentanteGestor PRIMARY KEY(RepresentanteId,CodigoGestor),
  CONSTRAINT FK_RepresentanteGestor_User FOREIGN KEY(RepresentanteId) REFERENCES dbo.UserRepresentante(RepresentanteId),
  CONSTRAINT FK_RepresentanteGestor_Actor FOREIGN KEY(ModificadoPorId) REFERENCES dbo.UserRepresentante(RepresentanteId),
  CONSTRAINT CK_RepresentanteGestor_Codigo CHECK(LEN(CodigoGestor)>0 AND CodigoGestor=LTRIM(RTRIM(CodigoGestor)))
 );
 IF OBJECT_ID('dbo.GrupoRepresentante','U') IS NULL
 CREATE TABLE dbo.GrupoRepresentante(
  GrupoId int IDENTITY NOT NULL CONSTRAINT PK_GrupoRepresentante PRIMARY KEY,
  Nombre nvarchar(100) NOT NULL, GrupoPadreId int NULL, Activo bit NOT NULL DEFAULT(1),
  ModificadoPorId int NOT NULL, FechaModificacionUtc datetime2(3) NOT NULL DEFAULT(SYSUTCDATETIME()),
  CONSTRAINT FK_GrupoRepresentante_Padre FOREIGN KEY(GrupoPadreId) REFERENCES dbo.GrupoRepresentante(GrupoId),
  CONSTRAINT FK_GrupoRepresentante_Actor FOREIGN KEY(ModificadoPorId) REFERENCES dbo.UserRepresentante(RepresentanteId),
  CONSTRAINT CK_GrupoRepresentante_Padre CHECK(GrupoPadreId IS NULL OR GrupoPadreId<>GrupoId),
  CONSTRAINT CK_GrupoRepresentante_Nombre CHECK(LEN(LTRIM(RTRIM(Nombre)))>0)
 );
 IF COL_LENGTH('dbo.GrupoRepresentante','PuedeConsultarTodosClientes') IS NULL
  ALTER TABLE dbo.GrupoRepresentante ADD PuedeConsultarTodosClientes bit NOT NULL CONSTRAINT DF_GrupoRepresentante_ConsultaGlobal DEFAULT(0) WITH VALUES;
 IF OBJECT_ID('dbo.GrupoRepresentanteMiembro','U') IS NULL
 CREATE TABLE dbo.GrupoRepresentanteMiembro(
  GrupoId int NOT NULL, RepresentanteId int NOT NULL, IncluyeDescendientes bit NOT NULL DEFAULT(0),
  Activo bit NOT NULL DEFAULT(1),
  ModificadoPorId int NOT NULL, FechaModificacionUtc datetime2(3) NOT NULL DEFAULT(SYSUTCDATETIME()),
  CONSTRAINT PK_GrupoRepresentanteMiembro PRIMARY KEY(GrupoId,RepresentanteId),
  CONSTRAINT FK_GrupoMiembro_Grupo FOREIGN KEY(GrupoId) REFERENCES dbo.GrupoRepresentante(GrupoId),
  CONSTRAINT FK_GrupoMiembro_User FOREIGN KEY(RepresentanteId) REFERENCES dbo.UserRepresentante(RepresentanteId),
  CONSTRAINT FK_GrupoMiembro_Actor FOREIGN KEY(ModificadoPorId) REFERENCES dbo.UserRepresentante(RepresentanteId)
 );
 IF OBJECT_ID('dbo.RepresentantePerfilRenta','U') IS NULL
 CREATE TABLE dbo.RepresentantePerfilRenta(
  RepresentanteId int NOT NULL, TipoRenta char(2) NOT NULL, EsAsesor bit NOT NULL DEFAULT(0), EsOperador bit NOT NULL DEFAULT(0),
  ModificadoPorId int NOT NULL, FechaModificacionUtc datetime2(3) NOT NULL DEFAULT(SYSUTCDATETIME()),
  CONSTRAINT PK_RepresentantePerfilRenta PRIMARY KEY(RepresentanteId,TipoRenta),
  CONSTRAINT CK_PerfilRenta_Tipo CHECK(TipoRenta IN ('RV','RF')),
  CONSTRAINT FK_PerfilRenta_User FOREIGN KEY(RepresentanteId) REFERENCES dbo.UserRepresentante(RepresentanteId),
  CONSTRAINT FK_PerfilRenta_Actor FOREIGN KEY(ModificadoPorId) REFERENCES dbo.UserRepresentante(RepresentanteId)
 );
 IF OBJECT_ID('dbo.ReglaResponsable','U') IS NULL
 CREATE TABLE dbo.ReglaResponsable(
  ReglaId int IDENTITY NOT NULL CONSTRAINT PK_ReglaResponsable PRIMARY KEY,
  TitularRepresentanteId int NOT NULL, TipoRenta char(2) NOT NULL, Accion varchar(20) NOT NULL,
  ModoResolucion varchar(7) NOT NULL, Activo bit NOT NULL DEFAULT(1),
  ModificadoPorId int NOT NULL, FechaModificacionUtc datetime2(3) NOT NULL DEFAULT(SYSUTCDATETIME()),
  CONSTRAINT CK_ReglaResponsable_Renta CHECK(TipoRenta IN ('RV','RF')),
  CONSTRAINT CK_ReglaResponsable_Accion CHECK(Accion IN ('ENVIO_ORDEN','ENVIO_OPERACION')),
  CONSTRAINT CK_ReglaResponsable_Modo CHECK(ModoResolucion IN ('TITULAR','LISTA')),
  CONSTRAINT FK_ReglaResponsable_Titular FOREIGN KEY(TitularRepresentanteId) REFERENCES dbo.UserRepresentante(RepresentanteId),
  CONSTRAINT FK_ReglaResponsable_Actor FOREIGN KEY(ModificadoPorId) REFERENCES dbo.UserRepresentante(RepresentanteId)
 );
 IF OBJECT_ID('dbo.ReglaResponsableOpcion','U') IS NULL
 CREATE TABLE dbo.ReglaResponsableOpcion(
  ReglaId int NOT NULL, ResponsableRepresentanteId int NOT NULL,
  CONSTRAINT PK_ReglaResponsableOpcion PRIMARY KEY(ReglaId,ResponsableRepresentanteId),
  CONSTRAINT FK_ReglaOpcion_Regla FOREIGN KEY(ReglaId) REFERENCES dbo.ReglaResponsable(ReglaId),
  CONSTRAINT FK_ReglaOpcion_User FOREIGN KEY(ResponsableRepresentanteId) REFERENCES dbo.UserRepresentante(RepresentanteId)
 );
 IF OBJECT_ID('dbo.MotivoAusencia','U') IS NULL
 CREATE TABLE dbo.MotivoAusencia(
  MotivoAusenciaId int IDENTITY NOT NULL CONSTRAINT PK_MotivoAusencia PRIMARY KEY,
  Codigo varchar(20) NOT NULL CONSTRAINT UQ_MotivoAusencia_Codigo UNIQUE, Nombre nvarchar(80) NOT NULL,
  Activo bit NOT NULL DEFAULT(1)
 );
 IF OBJECT_ID('dbo.RepresentanteAusencia','U') IS NULL
 CREATE TABLE dbo.RepresentanteAusencia(
  AusenciaId int IDENTITY NOT NULL CONSTRAINT PK_RepresentanteAusencia PRIMARY KEY,
  RepresentanteId int NOT NULL, MotivoAusenciaId int NOT NULL, DesdeUtc datetime2(3) NOT NULL, HastaUtc datetime2(3) NOT NULL,
  Cancelada bit NOT NULL DEFAULT(0),
  ModificadoPorId int NOT NULL, FechaModificacionUtc datetime2(3) NOT NULL DEFAULT(SYSUTCDATETIME()),
  CONSTRAINT CK_RepresentanteAusencia_Intervalo CHECK(HastaUtc>DesdeUtc),
  CONSTRAINT FK_Ausencia_User FOREIGN KEY(RepresentanteId) REFERENCES dbo.UserRepresentante(RepresentanteId),
  CONSTRAINT FK_Ausencia_Motivo FOREIGN KEY(MotivoAusenciaId) REFERENCES dbo.MotivoAusencia(MotivoAusenciaId),
  CONSTRAINT FK_Ausencia_Actor FOREIGN KEY(ModificadoPorId) REFERENCES dbo.UserRepresentante(RepresentanteId)
 );
 IF COL_LENGTH('dbo.RepresentanteAusencia','Detalle') IS NULL
  ALTER TABLE dbo.RepresentanteAusencia ADD Detalle nvarchar(500) NULL;
 -- No hay auditoria administrativa equivalente en el esquema/API inspeccionados.
 IF OBJECT_ID('dbo.RepresentanteConfiguracionAuditoria','U') IS NULL
 CREATE TABLE dbo.RepresentanteConfiguracionAuditoria(
  AuditoriaId bigint IDENTITY NOT NULL CONSTRAINT PK_RepresentanteConfiguracionAuditoria PRIMARY KEY,
  ActorRepresentanteId int NOT NULL, Entidad varchar(40) NOT NULL, Clave varchar(80) NOT NULL,
  AntesJson nvarchar(max) NULL, DespuesJson nvarchar(max) NOT NULL, FechaUtc datetime2(3) NOT NULL DEFAULT(SYSUTCDATETIME()),
  CONSTRAINT FK_RepresentanteAuditoria_Actor FOREIGN KEY(ActorRepresentanteId) REFERENCES dbo.UserRepresentante(RepresentanteId)
 );
 -- Activo habilita acciones dentro de la cartera; Master agrega solo consulta.
 DECLARE @TablaSimplificada sysname,@ColumnaSimplificada sysname,@DefaultSimplificado sysname,@EliminarSimplificado nvarchar(max);
 DECLARE columnas_simplificadas CURSOR LOCAL FAST_FORWARD FOR
 SELECT t,c FROM (VALUES
  ('UserRepresentante','PuedeCrearPropuestas'),('UserRepresentante','PuedeMarcarIngresado'),('UserRepresentante','VersionFila'),
  ('RepresentanteGestor','VersionFila'),('GrupoRepresentante','VersionFila'),
  ('GrupoRepresentanteMiembro','VersionFila'),('GrupoRepresentanteMiembro','PuedeCrearPropuesta'),('GrupoRepresentanteMiembro','PuedeMarcarIngresado'),
  ('RepresentantePerfilRenta','VersionFila'),('RepresentantePerfilRenta','HabilitadoEjecutar'),
  ('ReglaResponsable','VersionFila'),('RepresentanteAusencia','VersionFila')
 ) columnas(t,c);
 OPEN columnas_simplificadas;
 FETCH NEXT FROM columnas_simplificadas INTO @TablaSimplificada,@ColumnaSimplificada;
 WHILE @@FETCH_STATUS=0
 BEGIN
  IF COL_LENGTH(N'dbo.'+@TablaSimplificada,@ColumnaSimplificada) IS NOT NULL
  BEGIN
   SET @DefaultSimplificado=NULL;
   SELECT @DefaultSimplificado=d.name FROM sys.default_constraints d JOIN sys.columns c ON c.object_id=d.parent_object_id AND c.column_id=d.parent_column_id
   WHERE d.parent_object_id=OBJECT_ID(N'dbo.'+@TablaSimplificada) AND c.name=@ColumnaSimplificada;
   IF @DefaultSimplificado IS NOT NULL
   BEGIN
    SET @EliminarSimplificado=N'ALTER TABLE dbo.'+QUOTENAME(@TablaSimplificada)+N' DROP CONSTRAINT '+QUOTENAME(@DefaultSimplificado)+N';';
    EXEC sys.sp_executesql @EliminarSimplificado;
   END;
   SET @EliminarSimplificado=N'ALTER TABLE dbo.'+QUOTENAME(@TablaSimplificada)+N' DROP COLUMN '+QUOTENAME(@ColumnaSimplificada)+N';';
   EXEC sys.sp_executesql @EliminarSimplificado;
  END;
  FETCH NEXT FROM columnas_simplificadas INTO @TablaSimplificada,@ColumnaSimplificada;
 END;
 CLOSE columnas_simplificadas;
 DEALLOCATE columnas_simplificadas;
 IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('dbo.ReglaResponsable') AND name='UX_ReglaResponsable_Vigente')
  CREATE UNIQUE INDEX UX_ReglaResponsable_Vigente ON dbo.ReglaResponsable(TitularRepresentanteId,TipoRenta,Accion) WHERE Activo=1;
 IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('dbo.RepresentanteGestor') AND name='IX_RepresentanteGestor_Codigo')
  CREATE INDEX IX_RepresentanteGestor_Codigo ON dbo.RepresentanteGestor(CodigoGestor,Activo);
 IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('dbo.GrupoRepresentanteMiembro') AND name='IX_GrupoMiembro_Representante')
  CREATE INDEX IX_GrupoMiembro_Representante ON dbo.GrupoRepresentanteMiembro(RepresentanteId,Activo);
 IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('dbo.GrupoRepresentante') AND name='IX_GrupoRepresentante_Padre')
  CREATE INDEX IX_GrupoRepresentante_Padre ON dbo.GrupoRepresentante(GrupoPadreId,Activo);
 IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('dbo.RepresentanteAusencia') AND name='IX_Ausencia_Disponibilidad')
  CREATE INDEX IX_Ausencia_Disponibilidad ON dbo.RepresentanteAusencia(RepresentanteId,DesdeUtc,HastaUtc) INCLUDE(Cancelada);
 INSERT dbo.MotivoAusencia(Codigo,Nombre)
 SELECT s.Codigo,s.Nombre FROM (VALUES ('VACACIONES',N'Vacaciones'),('DESCANSO_MEDICO',N'Descanso médico'),('LICENCIA',N'Licencia'),('OTRO',N'Otro')) s(Codigo,Nombre)
 WHERE NOT EXISTS(SELECT 1 FROM dbo.MotivoAusencia m WITH(UPDLOCK,HOLDLOCK) WHERE m.Codigo=s.Codigo);

 IF COL_LENGTH('dbo.Propuesta','CreadoPorRepresentanteId') IS NULL ALTER TABLE dbo.Propuesta ADD CreadoPorRepresentanteId int NULL;
-- Un reintento conserva su solicitud; las propuestas historicas permanecen sin identificador.
IF COL_LENGTH('dbo.Propuesta','SolicitudId') IS NULL
 ALTER TABLE dbo.Propuesta ADD SolicitudId uniqueidentifier NULL;
IF COL_LENGTH('dbo.Propuesta','SolicitudHuella') IS NULL
 ALTER TABLE dbo.Propuesta ADD SolicitudHuella char(64) NULL;
IF EXISTS(SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID('dbo.Propuesta')
 AND (name='SolicitudId' AND (TYPE_NAME(user_type_id)<>'uniqueidentifier' OR is_nullable=0)
   OR name='SolicitudHuella' AND (TYPE_NAME(user_type_id)<>'char' OR max_length<>64 OR is_nullable=0)))
 THROW 51300,'Las columnas de solicitud tienen una definicion incompatible.',1;
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('dbo.Propuesta') AND name='UX_Propuesta_Solicitud')
 EXEC(N'CREATE UNIQUE INDEX UX_Propuesta_Solicitud ON dbo.Propuesta(CreadoPorRepresentanteId,SolicitudId) WHERE SolicitudId IS NOT NULL;');
IF OBJECT_ID('dbo.CK_Propuesta_Solicitud','C') IS NULL
 EXEC(N'ALTER TABLE dbo.Propuesta WITH CHECK ADD CONSTRAINT CK_Propuesta_Solicitud CHECK
 ((SolicitudId IS NULL AND SolicitudHuella IS NULL) OR
  (SolicitudId IS NOT NULL AND SolicitudId<>''00000000-0000-0000-0000-000000000000'' AND CreadoPorRepresentanteId IS NOT NULL AND SolicitudHuella IS NOT NULL));');

 IF COL_LENGTH('dbo.Propuesta','TitularRepresentanteId') IS NULL ALTER TABLE dbo.Propuesta ADD TitularRepresentanteId int NULL;
 IF COL_LENGTH('dbo.Propuesta','ResponsableOrdenRepresentanteId') IS NULL ALTER TABLE dbo.Propuesta ADD ResponsableOrdenRepresentanteId int NULL;
 IF COL_LENGTH('dbo.Propuesta','ResponsableOperacionRepresentanteId') IS NULL ALTER TABLE dbo.Propuesta ADD ResponsableOperacionRepresentanteId int NULL;
 IF COL_LENGTH('dbo.Propuesta','ReglaOrdenId') IS NULL ALTER TABLE dbo.Propuesta ADD ReglaOrdenId int NULL;
 IF COL_LENGTH('dbo.Propuesta','ReglaOperacionId') IS NULL ALTER TABLE dbo.Propuesta ADD ReglaOperacionId int NULL;
 IF COL_LENGTH('dbo.Propuesta','TipoRenta') IS NULL ALTER TABLE dbo.Propuesta ADD TipoRenta char(2) NULL;
 IF COL_LENGTH('dbo.Propuesta','ModalidadReferencia') IS NULL ALTER TABLE dbo.Propuesta ADD ModalidadReferencia varchar(9) NULL;
 -- Retirar el correo duplicado de ejecucion en instalaciones anteriores.
 IF COL_LENGTH('dbo.Propuesta','CorreoResponsableOperacion') IS NOT NULL
 BEGIN
  IF OBJECT_ID('dbo.CK_Propuesta_ResponsablesCompletos','C') IS NOT NULL
   ALTER TABLE dbo.Propuesta DROP CONSTRAINT CK_Propuesta_ResponsablesCompletos;
  ALTER TABLE dbo.Propuesta DROP COLUMN CorreoResponsableOperacion;
 END;
 -- El ejecutor se identifica por ResponsableOperacionRepresentanteId; el nombre se consulta en UserRepresentante.
 IF COL_LENGTH('dbo.Propuesta','NombreResponsableOperacion') IS NOT NULL
 BEGIN
  IF OBJECT_ID('dbo.CK_Propuesta_ResponsablesCompletos','C') IS NOT NULL
   ALTER TABLE dbo.Propuesta DROP CONSTRAINT CK_Propuesta_ResponsablesCompletos;
  ALTER TABLE dbo.Propuesta DROP COLUMN NombreResponsableOperacion;
 END;
 IF COL_LENGTH('dbo.Propuesta','IngresadoPorRepresentanteId') IS NULL ALTER TABLE dbo.Propuesta ADD IngresadoPorRepresentanteId int NULL;
 IF COL_LENGTH('dbo.Propuesta','FechaIngresoUtc') IS NULL ALTER TABLE dbo.Propuesta ADD FechaIngresoUtc datetime2(3) NULL;
 IF COL_LENGTH('dbo.Propuesta','CanceladoPorRepresentanteId') IS NULL ALTER TABLE dbo.Propuesta ADD CanceladoPorRepresentanteId int NULL;
 DECLARE @campo sysname,@ref sysname,@sql nvarchar(max);
 DECLARE fk_cursor CURSOR LOCAL FAST_FORWARD FOR SELECT * FROM (VALUES
  ('CreadoPorRepresentanteId','UserRepresentante'),('TitularRepresentanteId','UserRepresentante'),
  ('ResponsableOrdenRepresentanteId','UserRepresentante'),('ResponsableOperacionRepresentanteId','UserRepresentante'),
  ('IngresadoPorRepresentanteId','UserRepresentante'),('CanceladoPorRepresentanteId','UserRepresentante'),
  ('ReglaOrdenId','ReglaResponsable'),('ReglaOperacionId','ReglaResponsable')) f(campo,tabla);
 OPEN fk_cursor; FETCH NEXT FROM fk_cursor INTO @campo,@ref;
 WHILE @@FETCH_STATUS=0 BEGIN
  IF OBJECT_ID('dbo.FK_Propuesta_'+@campo,'F') IS NULL BEGIN
   SET @sql=N'ALTER TABLE dbo.Propuesta ADD CONSTRAINT '+QUOTENAME('FK_Propuesta_'+@campo)+N' FOREIGN KEY('+QUOTENAME(@campo)+N') REFERENCES dbo.'+QUOTENAME(@ref)+N'('+CASE WHEN @ref='UserRepresentante' THEN N'RepresentanteId' ELSE N'ReglaId' END+N');';
   EXEC sys.sp_executesql @sql;
  END;
  FETCH NEXT FROM fk_cursor INTO @campo,@ref;
 END;
 CLOSE fk_cursor; DEALLOCATE fk_cursor;
 IF OBJECT_ID('dbo.CK_Propuesta_ReferenciaRenta','C') IS NULL
 EXEC(N'ALTER TABLE dbo.Propuesta ADD CONSTRAINT CK_Propuesta_ReferenciaRenta CHECK
  ((TipoRenta IS NULL OR TipoRenta IN (''RV'',''RF'')) AND (ModalidadReferencia IS NULL OR ModalidadReferencia IN (''Inmediata'',''Manual'')));');
 IF OBJECT_ID('dbo.CK_Propuesta_ResponsablesCompletos','C') IS NULL
 EXEC(N'ALTER TABLE dbo.Propuesta WITH CHECK ADD CONSTRAINT CK_Propuesta_ResponsablesCompletos CHECK
 ((TitularRepresentanteId IS NULL AND ResponsableOrdenRepresentanteId IS NULL AND ResponsableOperacionRepresentanteId IS NULL
   AND ReglaOrdenId IS NULL AND ReglaOperacionId IS NULL AND TipoRenta IS NULL AND ModalidadReferencia IS NULL)
  OR (CreadoPorRepresentanteId IS NOT NULL AND TitularRepresentanteId IS NOT NULL AND ResponsableOrdenRepresentanteId IS NOT NULL
   AND ResponsableOperacionRepresentanteId IS NOT NULL AND ReglaOrdenId IS NOT NULL AND ReglaOperacionId IS NOT NULL
   AND TipoRenta IS NOT NULL AND ModalidadReferencia IS NOT NULL));');
 EXEC(N'CREATE OR ALTER TRIGGER dbo.TR_GrupoRepresentante_SinCiclos ON dbo.GrupoRepresentante AFTER INSERT,UPDATE AS
 BEGIN
  SET NOCOUNT ON;
  IF NOT UPDATE(GrupoPadreId) RETURN;
  DECLARE @ciclo int;
  ;WITH Ancestros AS (
   SELECT GrupoId Origen,GrupoPadreId Padre,CAST(''|''+CONVERT(varchar(12),GrupoId)+''|'' AS varchar(max)) Ruta,0 Nivel FROM inserted
   UNION ALL
   SELECT a.Origen,g.GrupoPadreId,a.Ruta+CONVERT(varchar(12),g.GrupoId)+''|'',a.Nivel+1
   FROM Ancestros a JOIN dbo.GrupoRepresentante g ON g.GrupoId=a.Padre
   WHERE a.Nivel<100 AND a.Ruta NOT LIKE ''%|''+CONVERT(varchar(12),g.GrupoId)+''|%''
  ) SELECT @ciclo=COUNT(*) FROM Ancestros WHERE Padre IS NOT NULL AND (Ruta LIKE ''%|''+CONVERT(varchar(12),Padre)+''|%'' OR Nivel=100)
   OPTION(MAXRECURSION 101);
  IF @ciclo>0 THROW 51102,''La jerarquia contiene un ciclo o excede cien niveles.'',1;
 END;');
 COMMIT TRANSACTION;
END TRY
BEGIN CATCH
 IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
 THROW;
END CATCH;
