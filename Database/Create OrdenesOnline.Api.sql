/*
    OrdenesOnline.API - CREATE consolidado, version 2026-11-16.
    Seleccionar primero una base SQL Server vacia destinada al API.
    Este archivo crea diecisiete tablas y cinco procedimientos, incluidos representantes/grupos/reglas, consulta global y auditoría. No crea bases ni carga personas.
    Rechaza una instalacion que ya contenga cualquiera de estos objetos.
    Todo se crea en una transaccion; no es un script de actualizacion. Para datos y configuracion se utiliza el unico Update OrdenesOnline.Api.sql.

    Cifrado de contrasenas: usa DATAWEB_KEY y DATAWEB_CERTIFICATE ya provisionados.
    No inventa ni reemplaza esas claves. Para reutilizar el dataset cifrado se deben
    restaurar los objetos criptograficos originales y su cadena de proteccion.
    Las definiciones de Encrypt/Decrypt son las facilitadas para esta instalacion.
    Opersab es otra conexion: sus tablas no se crean aqui.
*/
SET XACT_ABORT ON;

IF EXISTS (
    SELECT 1 FROM sys.objects o JOIN sys.schemas s ON s.schema_id=o.schema_id
    WHERE s.name=N'dbo' AND o.name IN
        (N'Propuesta',N'UserRepresentante',N'CodeRepresentante',N'Token',
         N'RepresentanteGestor',N'GrupoRepresentante',N'GrupoRepresentanteMiembro',N'RepresentantePerfilRenta',
         N'ReglaResponsable',N'ReglaResponsableOpcion',N'MotivoAusencia',N'RepresentanteAusencia',N'RepresentanteConfiguracionAuditoria',
         N'PropuestaDocuSign',N'PropuestaDocuSignFirmante',N'PropuestaDocuSignEvento',N'RepresentanteAccesoAuditoria',
         N'usp_EncryptText',N'usp_DecryptText',
         N'usp_getRepresentantePassword',N'usp_isValidRepresentantePassword',N'usp_updateRepresentantePassword')
)
    THROW 51000, 'Ya existen objetos de OrdenesOnline.API. Este script es de creacion inicial, no de actualizacion.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    CREATE TABLE [dbo].[Propuesta]
    (
        [PropuestaId] [int] IDENTITY(1,1) NOT NULL,
        [Fecha_Registro] [datetime] NOT NULL,
        [Nombre_Operador] [varchar](100) NOT NULL,
        [Correo_Corporativo] [varchar](100) NOT NULL,
        [Cosabcli] [varchar](6) NOT NULL,
        [Tipo] [varchar](6) NOT NULL,
        [Instrumento] [varchar](100) NOT NULL,
        [Tipo_Orden] [varchar](10) NOT NULL,
        [Cantidad] [int] NOT NULL,
        [Precio] [decimal](18,4) NULL,
        [monto] [decimal](18,2) NULL,
        [Vigencia] [varchar](30) NOT NULL,
        [Mercado] [varchar](10) NOT NULL,
        [estado] [varchar](20) NULL,
        CONSTRAINT [PK_Propuesta] PRIMARY KEY CLUSTERED ([PropuestaId] ASC)
    ) ON [PRIMARY];

    CREATE TABLE [dbo].[UserRepresentante]
    (
        [RepresentanteId] [int] IDENTITY(1,1) NOT NULL,
        [Correo_Corporativo] [varchar](100) NOT NULL,
        [Password] [varbinary](max) NOT NULL,
        [Nombre] [varchar](100) NOT NULL,
        [Dni] [varchar](8) NOT NULL,
        CONSTRAINT [PK_UserRepresentante] PRIMARY KEY CLUSTERED ([RepresentanteId] ASC)
    ) ON [PRIMARY] TEXTIMAGE_ON [PRIMARY];

    CREATE TABLE [dbo].[CodeRepresentante]
    (
        [RepresentanteId] [int] NOT NULL,
        [Cosabcli] [char](6) NOT NULL,
        CONSTRAINT [PK_RepresentanteCode] PRIMARY KEY CLUSTERED ([RepresentanteId] ASC,[Cosabcli] ASC),
        CONSTRAINT [FK_RepresentanteCode_User] FOREIGN KEY ([RepresentanteId])
            REFERENCES [dbo].[UserRepresentante] ([RepresentanteId])
    ) ON [PRIMARY];

    -- Requerida por ActionTokenRepository: recuperacion de contrasena y revision por token.
    CREATE TABLE [dbo].[Token]
    (
        [TokenId] [int] IDENTITY(1,1) NOT NULL,
        [UserId] [int] NOT NULL,
        [PropuestaId] [int] NULL,
        [TokenHash] [char](64) NOT NULL,
        [Type] [varchar](20) NOT NULL,
        [CreatedAt] [datetime2](3) NOT NULL,
        [ExpiresAt] [datetime2](3) NOT NULL,
        [IsUsed] [bit] NOT NULL CONSTRAINT [DF_Token_IsUsed] DEFAULT (0),
        [IsRevoked] [bit] NOT NULL CONSTRAINT [DF_Token_IsRevoked] DEFAULT (0),
        CONSTRAINT [PK_Token] PRIMARY KEY CLUSTERED ([TokenId]),
        CONSTRAINT [FK_Token_UserRepresentante] FOREIGN KEY ([UserId]) REFERENCES [dbo].[UserRepresentante] ([RepresentanteId]),
        CONSTRAINT [FK_Token_Propuesta] FOREIGN KEY ([PropuestaId]) REFERENCES [dbo].[Propuesta] ([PropuestaId]),
        CONSTRAINT [CK_Token_Type] CHECK ([Type] IN ('proposal_review','password_reset'))
    );
    CREATE UNIQUE INDEX [IX_Token_TokenHash] ON [dbo].[Token] ([TokenHash]);
    CREATE INDEX [IX_Token_UserId_Type] ON [dbo].[Token] ([UserId],[Type]);

    CREATE TABLE dbo.PropuestaDocuSign
    (
        PropuestaDocuSignId bigint IDENTITY(1,1) NOT NULL,
        PropuestaId int NOT NULL,
        EnvelopeId uniqueidentifier NOT NULL,
        AccountId uniqueidentifier NOT NULL,
        TemplateId uniqueidentifier NOT NULL,
        EstadoSobre varchar(30) NOT NULL,
        FirmasRequeridas tinyint NOT NULL,
        EsVigente bit NOT NULL
            CONSTRAINT DF_PropuestaDocuSign_EsVigente DEFAULT (1),
        FechaRegistroUtc datetime2(3) NOT NULL
            CONSTRAINT DF_PropuestaDocuSign_FechaRegistroUtc DEFAULT (SYSUTCDATETIME()),
        FechaEnvioUtc datetime2(3) NULL,
        FechaCompletadoUtc datetime2(3) NULL,
        FechaCambioEstadoUtc datetime2(3) NULL,
        VersionFila rowversion NOT NULL,

        CONSTRAINT PK_PropuestaDocuSign
            PRIMARY KEY (PropuestaDocuSignId),
        CONSTRAINT FK_PropuestaDocuSign_Propuesta
            FOREIGN KEY (PropuestaId) REFERENCES dbo.propuesta (PropuestaId),
        CONSTRAINT CK_PropuestaDocuSign_FirmasRequeridas
            CHECK (FirmasRequeridas IN (1, 2, 3))
    );

    CREATE UNIQUE INDEX UX_PropuestaDocuSign_Sobre
        ON dbo.PropuestaDocuSign (AccountId, EnvelopeId);

    CREATE UNIQUE INDEX UX_PropuestaDocuSign_PropuestaVigente
        ON dbo.PropuestaDocuSign (PropuestaId)
        WHERE EsVigente = 1;

    CREATE INDEX IX_PropuestaDocuSign_Historial
        ON dbo.PropuestaDocuSign (PropuestaId, FechaRegistroUtc DESC);

    CREATE TABLE dbo.PropuestaDocuSignFirmante
    (
        PropuestaDocuSignFirmanteId bigint IDENTITY(1,1) NOT NULL,
        PropuestaDocuSignId bigint NOT NULL,
        RecipientId varchar(64) NOT NULL,
        Funcion varchar(30) NOT NULL,
        Nombre nvarchar(200) NOT NULL,
        Celular varchar(20) NOT NULL,
        EstadoFirmante varchar(30) NOT NULL,
        FechaFirmaUtc datetime2(3) NULL,
        FechaRegistroUtc datetime2(3) NOT NULL
            CONSTRAINT DF_PropuestaDocuSignFirmante_FechaRegistroUtc DEFAULT (SYSUTCDATETIME()),
        VersionFila rowversion NOT NULL,

        CONSTRAINT PK_PropuestaDocuSignFirmante
            PRIMARY KEY (PropuestaDocuSignFirmanteId),
        CONSTRAINT FK_PropuestaDocuSignFirmante_Sobre
            FOREIGN KEY (PropuestaDocuSignId)
            REFERENCES dbo.PropuestaDocuSign (PropuestaDocuSignId),
        CONSTRAINT UQ_PropuestaDocuSignFirmante_Recipient
            UNIQUE (PropuestaDocuSignId, RecipientId),
        CONSTRAINT UQ_PropuestaDocuSignFirmante_Funcion
            UNIQUE (PropuestaDocuSignId, Funcion),
        CONSTRAINT CK_PropuestaDocuSignFirmante_Funcion
            CHECK (Funcion IN ('Cliente', 'Titular1', 'Titular2', 'Titular3')),
        CONSTRAINT CK_PropuestaDocuSignFirmante_Recipient
            CHECK (LEN(LTRIM(RTRIM(RecipientId))) > 0),
        CONSTRAINT CK_PropuestaDocuSignFirmante_Nombre
            CHECK (LEN(LTRIM(RTRIM(Nombre))) > 0),
        CONSTRAINT CK_PropuestaDocuSignFirmante_Celular
            CHECK (LEN(LTRIM(RTRIM(Celular))) > 0)
    );


    CREATE TABLE dbo.PropuestaDocuSignEvento
    (
        EventoId bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_PropuestaDocuSignEvento PRIMARY KEY,
        PropuestaDocuSignId bigint NOT NULL,
        RecipientId varchar(64) NULL,
        Funcion varchar(30) NULL,
        EstadoAnterior varchar(30) NULL,
        EstadoNuevo varchar(30) NOT NULL,
        Origen varchar(16) NOT NULL,
        FechaUtc datetime2(3) NOT NULL CONSTRAINT DF_PropuestaDocuSignEvento_FechaUtc DEFAULT (SYSUTCDATETIME()),
        FechaProveedorUtc datetime2(3) NULL,
        CONSTRAINT FK_PropuestaDocuSignEvento_Sobre FOREIGN KEY (PropuestaDocuSignId)
            REFERENCES dbo.PropuestaDocuSign(PropuestaDocuSignId),
        CONSTRAINT CK_PropuestaDocuSignEvento_Cambio CHECK (EstadoAnterior IS NULL OR EstadoAnterior <> EstadoNuevo),
        CONSTRAINT CK_PropuestaDocuSignEvento_Origen CHECK (Origen IN ('registro', 'envio', 'docusign'))
    );
    CREATE INDEX IX_PropuestaDocuSignEvento_Sobre ON dbo.PropuestaDocuSignEvento(PropuestaDocuSignId, EventoId);

    CREATE TABLE dbo.RepresentanteAccesoAuditoria
    (
        EventoId bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_RepresentanteAccesoAuditoria PRIMARY KEY,
        RepresentanteId int NULL,
        Evento varchar(24) NOT NULL,
        Exitoso bit NOT NULL,
        FechaUtc datetime2(3) NOT NULL CONSTRAINT DF_RepresentanteAccesoAuditoria_FechaUtc DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT FK_RepresentanteAccesoAuditoria_Representante FOREIGN KEY (RepresentanteId)
            REFERENCES dbo.UserRepresentante(RepresentanteId),
        CONSTRAINT CK_RepresentanteAccesoAuditoria_Evento CHECK (
            (Evento = 'login' AND (Exitoso = 0 OR RepresentanteId IS NOT NULL))
            OR (Evento = 'recuperacion_completada' AND Exitoso = 1 AND RepresentanteId IS NOT NULL))
    );
    CREATE INDEX IX_RepresentanteAccesoAuditoria_Representante ON dbo.RepresentanteAccesoAuditoria(RepresentanteId, EventoId);

    -- SQL dinamico mantiene CREATE PROCEDURE como primer comando de su lote,
    -- sin GO y dentro de la misma transaccion de instalacion.
    EXEC(N'CREATE PROCEDURE [dbo].[usp_EncryptText]
    @TextToEncrypt NVARCHAR(MAX), @EncryptedText VARBINARY(MAX) OUTPUT
AS
BEGIN
    OPEN SYMMETRIC KEY DATAWEB_KEY DECRYPTION BY CERTIFICATE DATAWEB_CERTIFICATE;
    SET @EncryptedText = ENCRYPTBYKEY(KEY_GUID(''DATAWEB_KEY''), @TextToEncrypt);
    CLOSE SYMMETRIC KEY DATAWEB_KEY;
END;');

    EXEC(N'CREATE PROCEDURE [dbo].[usp_DecryptText]
    @EncryptedText VARBINARY(MAX), @decryptedText NVARCHAR(MAX) OUTPUT
AS
BEGIN
    OPEN SYMMETRIC KEY DATAWEB_KEY DECRYPTION BY CERTIFICATE DATAWEB_CERTIFICATE;
    SET @decryptedText = CONVERT(NVARCHAR(MAX), DECRYPTBYKEY(@EncryptedText));
    CLOSE SYMMETRIC KEY DATAWEB_KEY;
END;');

    EXEC(N'CREATE PROCEDURE [dbo].[usp_getRepresentantePassword] @correo VARCHAR(50)
AS
BEGIN
    DECLARE @encryptedPassword VARBINARY(MAX), @decryptedPassword NVARCHAR(MAX);
    SELECT @encryptedPassword = [Password] FROM dbo.UserRepresentante WHERE Correo_Corporativo=@correo;
    EXECUTE dbo.usp_DecryptText @encryptedPassword, @decryptedPassword OUTPUT;
    SELECT @decryptedPassword;
END;');

    EXEC(N'CREATE PROCEDURE [dbo].[usp_isValidRepresentantePassword] @correo VARCHAR(50), @password VARCHAR(100)
AS
BEGIN
    DECLARE @encryptedPassword VARBINARY(MAX), @decryptedPassword NVARCHAR(20);
    SELECT @encryptedPassword = [Password] FROM dbo.UserRepresentante WHERE Correo_Corporativo=@correo;
    EXECUTE dbo.usp_DecryptText @encryptedPassword, @decryptedPassword OUTPUT;
    SELECT IsValid = CASE WHEN @decryptedPassword=@password THEN 1 ELSE 0 END, RepresentanteId
    FROM dbo.UserRepresentante WHERE Correo_Corporativo=@correo;
END;');

    EXEC(N'CREATE PROCEDURE [dbo].[usp_updateRepresentantePassword] @correo VARCHAR(50), @password NVARCHAR(MAX)
AS
BEGIN
    DECLARE @encryptedPassword VARBINARY(MAX), @sql NVARCHAR(MAX);
    EXECUTE dbo.usp_EncryptText @password, @encryptedPassword OUTPUT;
    UPDATE dbo.UserRepresentante SET [Password]=@encryptedPassword WHERE Correo_Corporativo=@correo;
    RETURN @@ROWCOUNT;
END;');

    -- Extension Representantes 20261109 (misma definicion que UPDATE).
    EXEC(N'/* Actualizacion incremental DATAWEB. No carga personas ni gestores ni concede administradores.
   Ejecutar solo tras respaldo/revision. Repetible; conserva CodeRepresentante y datos historicos.
   La activacion funcional requiere cargar/validar asignaciones y reglas (ver README).
*/
SET XACT_ABORT ON;
IF OBJECT_ID(N''dbo.UserRepresentante'',N''U'') IS NULL OR OBJECT_ID(N''dbo.CodeRepresentante'',N''U'') IS NULL
 OR OBJECT_ID(N''dbo.Propuesta'',N''U'') IS NULL
 THROW 51100, ''Faltan las tablas base de DATAWEB; no ejecutar UPDATE en una base vacia.'', 1;
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID(N''dbo.CodeRepresentante'') AND name=''Cosabcli'' AND (TYPE_NAME(user_type_id)<>''char'' OR max_length<>6))
 THROW 51101, ''CodeRepresentante.Cosabcli no coincide con el esquema verificado char(6).'', 1;
BEGIN TRY
 BEGIN TRANSACTION;
 -- Compatibilidad con instalaciones que ya aplicaron el nombre anterior.
 IF COL_LENGTH(''dbo.UserRepresentante'',''CodigoPersonalOpersab'') IS NOT NULL
 BEGIN
  IF COL_LENGTH(''dbo.UserRepresentante'',''CodigoTrabajador'') IS NOT NULL
   THROW 51140,''Existen ambos nombres del codigo de trabajador; conciliar antes de actualizar.'',1;
  IF EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(''dbo.UserRepresentante'') AND name=''UX_UserRepresentante_CodigoPersonal'')
   DROP INDEX UX_UserRepresentante_CodigoPersonal ON dbo.UserRepresentante;
  EXEC sys.sp_rename N''dbo.UserRepresentante.CodigoPersonalOpersab'',N''CodigoTrabajador'',N''COLUMN'';
 END;
 IF COL_LENGTH(''dbo.UserRepresentante'',''CodigoTrabajador'') IS NULL
  ALTER TABLE dbo.UserRepresentante ADD CodigoTrabajador varchar(4) NULL;
 IF COL_LENGTH(''dbo.UserRepresentante'',''Activo'') IS NULL
  ALTER TABLE dbo.UserRepresentante ADD Activo bit NOT NULL CONSTRAINT DF_UserRepresentante_Activo DEFAULT(1) WITH VALUES;
 IF COL_LENGTH(''dbo.UserRepresentante'',''EsAdministradorRepresentantes'') IS NOT NULL
 BEGIN
  IF COL_LENGTH(''dbo.UserRepresentante'',''EsAdmin'') IS NOT NULL
   THROW 51141,''Existen EsAdmin y EsAdministradorRepresentantes; conciliar antes de actualizar.'',1;
  EXEC sys.sp_rename N''dbo.UserRepresentante.EsAdministradorRepresentantes'',N''EsAdmin'',N''COLUMN'';
 END;
 IF COL_LENGTH(''dbo.UserRepresentante'',''EsAdmin'') IS NULL
  ALTER TABLE dbo.UserRepresentante ADD EsAdmin bit NOT NULL CONSTRAINT DF_UserRepresentante_Admin DEFAULT(0) WITH VALUES;
 IF COL_LENGTH(''dbo.UserRepresentante'',''EsExterno'') IS NULL
  ALTER TABLE dbo.UserRepresentante ADD EsExterno bit NOT NULL CONSTRAINT DF_UserRepresentante_Externo DEFAULT(0) WITH VALUES;
 IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(''dbo.UserRepresentante'') AND name=''UX_UserRepresentante_CodigoTrabajador'')
  EXEC(N''CREATE UNIQUE INDEX UX_UserRepresentante_CodigoTrabajador ON dbo.UserRepresentante(CodigoTrabajador) WHERE CodigoTrabajador IS NOT NULL;'');
 -- Los duplicados requieren correccion explicita; nunca se borran ni se fusionan usuarios.
 IF EXISTS(SELECT Dni FROM dbo.UserRepresentante GROUP BY Dni HAVING COUNT(*)>1)
  OR EXISTS(SELECT LOWER(LTRIM(RTRIM(Correo_Corporativo))) FROM dbo.UserRepresentante GROUP BY LOWER(LTRIM(RTRIM(Correo_Corporativo))) HAVING COUNT(*)>1)
  THROW 51104,''Hay DNI o correos duplicados. Conciliar antes de aplicar la actualizacion.'',1;
 IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(''dbo.UserRepresentante'') AND name=''UX_UserRepresentante_Dni'')
  CREATE UNIQUE INDEX UX_UserRepresentante_Dni ON dbo.UserRepresentante(Dni);
 IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(''dbo.UserRepresentante'') AND name=''UX_UserRepresentante_Correo'')
  CREATE UNIQUE INDEX UX_UserRepresentante_Correo ON dbo.UserRepresentante(Correo_Corporativo);
 IF OBJECT_ID(''dbo.RepresentanteGestor'',''U'') IS NULL
 CREATE TABLE dbo.RepresentanteGestor(
  RepresentanteId int NOT NULL, CodigoGestor varchar(6) NOT NULL, Activo bit NOT NULL DEFAULT(1),
  ModificadoPorId int NOT NULL, FechaModificacionUtc datetime2(3) NOT NULL DEFAULT(SYSUTCDATETIME()),
  CONSTRAINT PK_RepresentanteGestor PRIMARY KEY(RepresentanteId,CodigoGestor),
  CONSTRAINT FK_RepresentanteGestor_User FOREIGN KEY(RepresentanteId) REFERENCES dbo.UserRepresentante(RepresentanteId),
  CONSTRAINT FK_RepresentanteGestor_Actor FOREIGN KEY(ModificadoPorId) REFERENCES dbo.UserRepresentante(RepresentanteId),
  CONSTRAINT CK_RepresentanteGestor_Codigo CHECK(LEN(CodigoGestor)>0 AND CodigoGestor=LTRIM(RTRIM(CodigoGestor)))
 );
 IF OBJECT_ID(''dbo.GrupoRepresentante'',''U'') IS NULL
 CREATE TABLE dbo.GrupoRepresentante(
  GrupoId int IDENTITY NOT NULL CONSTRAINT PK_GrupoRepresentante PRIMARY KEY,
  Nombre nvarchar(100) NOT NULL, GrupoPadreId int NULL, Activo bit NOT NULL DEFAULT(1),
  ModificadoPorId int NOT NULL, FechaModificacionUtc datetime2(3) NOT NULL DEFAULT(SYSUTCDATETIME()),
  CONSTRAINT FK_GrupoRepresentante_Padre FOREIGN KEY(GrupoPadreId) REFERENCES dbo.GrupoRepresentante(GrupoId),
  CONSTRAINT FK_GrupoRepresentante_Actor FOREIGN KEY(ModificadoPorId) REFERENCES dbo.UserRepresentante(RepresentanteId),
  CONSTRAINT CK_GrupoRepresentante_Padre CHECK(GrupoPadreId IS NULL OR GrupoPadreId<>GrupoId),
  CONSTRAINT CK_GrupoRepresentante_Nombre CHECK(LEN(LTRIM(RTRIM(Nombre)))>0)
 );
 IF COL_LENGTH(''dbo.GrupoRepresentante'',''PuedeConsultarTodosClientes'') IS NULL
  ALTER TABLE dbo.GrupoRepresentante ADD PuedeConsultarTodosClientes bit NOT NULL CONSTRAINT DF_GrupoRepresentante_ConsultaGlobal DEFAULT(0) WITH VALUES;
 IF OBJECT_ID(''dbo.GrupoRepresentanteMiembro'',''U'') IS NULL
 CREATE TABLE dbo.GrupoRepresentanteMiembro(
  GrupoId int NOT NULL, RepresentanteId int NOT NULL, IncluyeDescendientes bit NOT NULL DEFAULT(0),
  Activo bit NOT NULL DEFAULT(1),
  ModificadoPorId int NOT NULL, FechaModificacionUtc datetime2(3) NOT NULL DEFAULT(SYSUTCDATETIME()),
  CONSTRAINT PK_GrupoRepresentanteMiembro PRIMARY KEY(GrupoId,RepresentanteId),
  CONSTRAINT FK_GrupoMiembro_Grupo FOREIGN KEY(GrupoId) REFERENCES dbo.GrupoRepresentante(GrupoId),
  CONSTRAINT FK_GrupoMiembro_User FOREIGN KEY(RepresentanteId) REFERENCES dbo.UserRepresentante(RepresentanteId),
  CONSTRAINT FK_GrupoMiembro_Actor FOREIGN KEY(ModificadoPorId) REFERENCES dbo.UserRepresentante(RepresentanteId)
 );
 IF OBJECT_ID(''dbo.RepresentantePerfilRenta'',''U'') IS NULL
 CREATE TABLE dbo.RepresentantePerfilRenta(
  RepresentanteId int NOT NULL, TipoRenta char(2) NOT NULL, EsAsesor bit NOT NULL DEFAULT(0), EsOperador bit NOT NULL DEFAULT(0),
  ModificadoPorId int NOT NULL, FechaModificacionUtc datetime2(3) NOT NULL DEFAULT(SYSUTCDATETIME()),
  CONSTRAINT PK_RepresentantePerfilRenta PRIMARY KEY(RepresentanteId,TipoRenta),
  CONSTRAINT CK_PerfilRenta_Tipo CHECK(TipoRenta IN (''RV'',''RF'')),
  CONSTRAINT FK_PerfilRenta_User FOREIGN KEY(RepresentanteId) REFERENCES dbo.UserRepresentante(RepresentanteId),
  CONSTRAINT FK_PerfilRenta_Actor FOREIGN KEY(ModificadoPorId) REFERENCES dbo.UserRepresentante(RepresentanteId)
 );
 IF OBJECT_ID(''dbo.ReglaResponsable'',''U'') IS NULL
 CREATE TABLE dbo.ReglaResponsable(
  ReglaId int IDENTITY NOT NULL CONSTRAINT PK_ReglaResponsable PRIMARY KEY,
  TitularRepresentanteId int NOT NULL, TipoRenta char(2) NOT NULL, Accion varchar(20) NOT NULL,
  ModoResolucion varchar(7) NOT NULL, Activo bit NOT NULL DEFAULT(1),
  ModificadoPorId int NOT NULL, FechaModificacionUtc datetime2(3) NOT NULL DEFAULT(SYSUTCDATETIME()),
  CONSTRAINT CK_ReglaResponsable_Renta CHECK(TipoRenta IN (''RV'',''RF'')),
  CONSTRAINT CK_ReglaResponsable_Accion CHECK(Accion IN (''ENVIO_ORDEN'',''ENVIO_OPERACION'')),
  CONSTRAINT CK_ReglaResponsable_Modo CHECK(ModoResolucion IN (''TITULAR'',''LISTA'')),
  CONSTRAINT FK_ReglaResponsable_Titular FOREIGN KEY(TitularRepresentanteId) REFERENCES dbo.UserRepresentante(RepresentanteId),
  CONSTRAINT FK_ReglaResponsable_Actor FOREIGN KEY(ModificadoPorId) REFERENCES dbo.UserRepresentante(RepresentanteId)
 );
 IF OBJECT_ID(''dbo.ReglaResponsableOpcion'',''U'') IS NULL
 CREATE TABLE dbo.ReglaResponsableOpcion(
  ReglaId int NOT NULL, ResponsableRepresentanteId int NOT NULL,
  CONSTRAINT PK_ReglaResponsableOpcion PRIMARY KEY(ReglaId,ResponsableRepresentanteId),
  CONSTRAINT FK_ReglaOpcion_Regla FOREIGN KEY(ReglaId) REFERENCES dbo.ReglaResponsable(ReglaId),
  CONSTRAINT FK_ReglaOpcion_User FOREIGN KEY(ResponsableRepresentanteId) REFERENCES dbo.UserRepresentante(RepresentanteId)
 );
 IF OBJECT_ID(''dbo.MotivoAusencia'',''U'') IS NULL
 CREATE TABLE dbo.MotivoAusencia(
  MotivoAusenciaId int IDENTITY NOT NULL CONSTRAINT PK_MotivoAusencia PRIMARY KEY,
  Codigo varchar(20) NOT NULL CONSTRAINT UQ_MotivoAusencia_Codigo UNIQUE, Nombre nvarchar(80) NOT NULL,
  Activo bit NOT NULL DEFAULT(1)
 );
 IF OBJECT_ID(''dbo.RepresentanteAusencia'',''U'') IS NULL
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
 IF COL_LENGTH(''dbo.RepresentanteAusencia'',''Detalle'') IS NULL
  ALTER TABLE dbo.RepresentanteAusencia ADD Detalle nvarchar(500) NULL;
 -- No hay auditoria administrativa equivalente en el esquema/API inspeccionados.
 IF OBJECT_ID(''dbo.RepresentanteConfiguracionAuditoria'',''U'') IS NULL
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
  (''UserRepresentante'',''PuedeCrearPropuestas''),(''UserRepresentante'',''PuedeMarcarIngresado''),(''UserRepresentante'',''VersionFila''),
  (''RepresentanteGestor'',''VersionFila''),(''GrupoRepresentante'',''VersionFila''),
  (''GrupoRepresentanteMiembro'',''VersionFila''),(''GrupoRepresentanteMiembro'',''PuedeCrearPropuesta''),(''GrupoRepresentanteMiembro'',''PuedeMarcarIngresado''),
  (''RepresentantePerfilRenta'',''VersionFila''),(''RepresentantePerfilRenta'',''HabilitadoEjecutar''),
  (''ReglaResponsable'',''VersionFila''),(''RepresentanteAusencia'',''VersionFila'')
 ) columnas(t,c);
 OPEN columnas_simplificadas;
 FETCH NEXT FROM columnas_simplificadas INTO @TablaSimplificada,@ColumnaSimplificada;
 WHILE @@FETCH_STATUS=0
 BEGIN
  IF COL_LENGTH(N''dbo.''+@TablaSimplificada,@ColumnaSimplificada) IS NOT NULL
  BEGIN
   SET @DefaultSimplificado=NULL;
   SELECT @DefaultSimplificado=d.name FROM sys.default_constraints d JOIN sys.columns c ON c.object_id=d.parent_object_id AND c.column_id=d.parent_column_id
   WHERE d.parent_object_id=OBJECT_ID(N''dbo.''+@TablaSimplificada) AND c.name=@ColumnaSimplificada;
   IF @DefaultSimplificado IS NOT NULL
   BEGIN
    SET @EliminarSimplificado=N''ALTER TABLE dbo.''+QUOTENAME(@TablaSimplificada)+N'' DROP CONSTRAINT ''+QUOTENAME(@DefaultSimplificado)+N'';'';
    EXEC sys.sp_executesql @EliminarSimplificado;
   END;
   SET @EliminarSimplificado=N''ALTER TABLE dbo.''+QUOTENAME(@TablaSimplificada)+N'' DROP COLUMN ''+QUOTENAME(@ColumnaSimplificada)+N'';'';
   EXEC sys.sp_executesql @EliminarSimplificado;
  END;
  FETCH NEXT FROM columnas_simplificadas INTO @TablaSimplificada,@ColumnaSimplificada;
 END;
 CLOSE columnas_simplificadas;
 DEALLOCATE columnas_simplificadas;
 IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(''dbo.ReglaResponsable'') AND name=''UX_ReglaResponsable_Vigente'')
  CREATE UNIQUE INDEX UX_ReglaResponsable_Vigente ON dbo.ReglaResponsable(TitularRepresentanteId,TipoRenta,Accion) WHERE Activo=1;
 IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(''dbo.RepresentanteGestor'') AND name=''IX_RepresentanteGestor_Codigo'')
  CREATE INDEX IX_RepresentanteGestor_Codigo ON dbo.RepresentanteGestor(CodigoGestor,Activo);
 IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(''dbo.GrupoRepresentanteMiembro'') AND name=''IX_GrupoMiembro_Representante'')
  CREATE INDEX IX_GrupoMiembro_Representante ON dbo.GrupoRepresentanteMiembro(RepresentanteId,Activo);
 IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(''dbo.GrupoRepresentante'') AND name=''IX_GrupoRepresentante_Padre'')
  CREATE INDEX IX_GrupoRepresentante_Padre ON dbo.GrupoRepresentante(GrupoPadreId,Activo);
 IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(''dbo.RepresentanteAusencia'') AND name=''IX_Ausencia_Disponibilidad'')
  CREATE INDEX IX_Ausencia_Disponibilidad ON dbo.RepresentanteAusencia(RepresentanteId,DesdeUtc,HastaUtc) INCLUDE(Cancelada);
 INSERT dbo.MotivoAusencia(Codigo,Nombre)
 SELECT s.Codigo,s.Nombre FROM (VALUES (''VACACIONES'',N''Vacaciones''),(''DESCANSO_MEDICO'',N''Descanso médico''),(''LICENCIA'',N''Licencia''),(''OTRO'',N''Otro'')) s(Codigo,Nombre)
 WHERE NOT EXISTS(SELECT 1 FROM dbo.MotivoAusencia m WITH(UPDLOCK,HOLDLOCK) WHERE m.Codigo=s.Codigo);

 IF COL_LENGTH(''dbo.Propuesta'',''CreadoPorRepresentanteId'') IS NULL ALTER TABLE dbo.Propuesta ADD CreadoPorRepresentanteId int NULL;
-- Un reintento conserva su solicitud; las propuestas historicas permanecen sin identificador.
IF COL_LENGTH(''dbo.Propuesta'',''SolicitudId'') IS NULL
 ALTER TABLE dbo.Propuesta ADD SolicitudId uniqueidentifier NULL;
IF COL_LENGTH(''dbo.Propuesta'',''SolicitudHuella'') IS NULL
 ALTER TABLE dbo.Propuesta ADD SolicitudHuella char(64) NULL;
IF EXISTS(SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID(''dbo.Propuesta'')
 AND (name=''SolicitudId'' AND (TYPE_NAME(user_type_id)<>''uniqueidentifier'' OR is_nullable=0)
   OR name=''SolicitudHuella'' AND (TYPE_NAME(user_type_id)<>''char'' OR max_length<>64 OR is_nullable=0)))
 THROW 51300,''Las columnas de solicitud tienen una definicion incompatible.'',1;
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(''dbo.Propuesta'') AND name=''UX_Propuesta_Solicitud'')
 EXEC(N''CREATE UNIQUE INDEX UX_Propuesta_Solicitud ON dbo.Propuesta(CreadoPorRepresentanteId,SolicitudId) WHERE SolicitudId IS NOT NULL;'');
IF OBJECT_ID(''dbo.CK_Propuesta_Solicitud'',''C'') IS NULL
 EXEC(N''ALTER TABLE dbo.Propuesta WITH CHECK ADD CONSTRAINT CK_Propuesta_Solicitud CHECK
 ((SolicitudId IS NULL AND SolicitudHuella IS NULL) OR
  (SolicitudId IS NOT NULL AND SolicitudId<>''''00000000-0000-0000-0000-000000000000'''' AND CreadoPorRepresentanteId IS NOT NULL AND SolicitudHuella IS NOT NULL));'');

 IF COL_LENGTH(''dbo.Propuesta'',''TitularRepresentanteId'') IS NULL ALTER TABLE dbo.Propuesta ADD TitularRepresentanteId int NULL;
 IF COL_LENGTH(''dbo.Propuesta'',''ResponsableOrdenRepresentanteId'') IS NULL ALTER TABLE dbo.Propuesta ADD ResponsableOrdenRepresentanteId int NULL;
 IF COL_LENGTH(''dbo.Propuesta'',''ResponsableOperacionRepresentanteId'') IS NULL ALTER TABLE dbo.Propuesta ADD ResponsableOperacionRepresentanteId int NULL;
 IF COL_LENGTH(''dbo.Propuesta'',''ReglaOrdenId'') IS NULL ALTER TABLE dbo.Propuesta ADD ReglaOrdenId int NULL;
 IF COL_LENGTH(''dbo.Propuesta'',''ReglaOperacionId'') IS NULL ALTER TABLE dbo.Propuesta ADD ReglaOperacionId int NULL;
 IF COL_LENGTH(''dbo.Propuesta'',''TipoRenta'') IS NULL ALTER TABLE dbo.Propuesta ADD TipoRenta char(2) NULL;
 IF COL_LENGTH(''dbo.Propuesta'',''ModalidadReferencia'') IS NULL ALTER TABLE dbo.Propuesta ADD ModalidadReferencia varchar(9) NULL;
 -- Retirar el correo duplicado de ejecucion en instalaciones anteriores.
 IF COL_LENGTH(''dbo.Propuesta'',''CorreoResponsableOperacion'') IS NOT NULL
 BEGIN
  IF OBJECT_ID(''dbo.CK_Propuesta_ResponsablesCompletos'',''C'') IS NOT NULL
   ALTER TABLE dbo.Propuesta DROP CONSTRAINT CK_Propuesta_ResponsablesCompletos;
  ALTER TABLE dbo.Propuesta DROP COLUMN CorreoResponsableOperacion;
 END;
 -- El ejecutor se identifica por ResponsableOperacionRepresentanteId; el nombre se consulta en UserRepresentante.
 IF COL_LENGTH(''dbo.Propuesta'',''NombreResponsableOperacion'') IS NOT NULL
 BEGIN
  IF OBJECT_ID(''dbo.CK_Propuesta_ResponsablesCompletos'',''C'') IS NOT NULL
   ALTER TABLE dbo.Propuesta DROP CONSTRAINT CK_Propuesta_ResponsablesCompletos;
  ALTER TABLE dbo.Propuesta DROP COLUMN NombreResponsableOperacion;
 END;
 IF COL_LENGTH(''dbo.Propuesta'',''IngresadoPorRepresentanteId'') IS NULL ALTER TABLE dbo.Propuesta ADD IngresadoPorRepresentanteId int NULL;
 IF COL_LENGTH(''dbo.Propuesta'',''FechaIngresoUtc'') IS NULL ALTER TABLE dbo.Propuesta ADD FechaIngresoUtc datetime2(3) NULL;
 IF COL_LENGTH(''dbo.Propuesta'',''CanceladoPorRepresentanteId'') IS NULL ALTER TABLE dbo.Propuesta ADD CanceladoPorRepresentanteId int NULL;
 DECLARE @campo sysname,@ref sysname,@sql nvarchar(max);
 DECLARE fk_cursor CURSOR LOCAL FAST_FORWARD FOR SELECT * FROM (VALUES
  (''CreadoPorRepresentanteId'',''UserRepresentante''),(''TitularRepresentanteId'',''UserRepresentante''),
  (''ResponsableOrdenRepresentanteId'',''UserRepresentante''),(''ResponsableOperacionRepresentanteId'',''UserRepresentante''),
  (''IngresadoPorRepresentanteId'',''UserRepresentante''),(''CanceladoPorRepresentanteId'',''UserRepresentante''),
  (''ReglaOrdenId'',''ReglaResponsable''),(''ReglaOperacionId'',''ReglaResponsable'')) f(campo,tabla);
 OPEN fk_cursor; FETCH NEXT FROM fk_cursor INTO @campo,@ref;
 WHILE @@FETCH_STATUS=0 BEGIN
  IF OBJECT_ID(''dbo.FK_Propuesta_''+@campo,''F'') IS NULL BEGIN
   SET @sql=N''ALTER TABLE dbo.Propuesta ADD CONSTRAINT ''+QUOTENAME(''FK_Propuesta_''+@campo)+N'' FOREIGN KEY(''+QUOTENAME(@campo)+N'') REFERENCES dbo.''+QUOTENAME(@ref)+N''(''+CASE WHEN @ref=''UserRepresentante'' THEN N''RepresentanteId'' ELSE N''ReglaId'' END+N'');'';
   EXEC sys.sp_executesql @sql;
  END;
  FETCH NEXT FROM fk_cursor INTO @campo,@ref;
 END;
 CLOSE fk_cursor; DEALLOCATE fk_cursor;
 IF OBJECT_ID(''dbo.CK_Propuesta_ReferenciaRenta'',''C'') IS NULL
 EXEC(N''ALTER TABLE dbo.Propuesta ADD CONSTRAINT CK_Propuesta_ReferenciaRenta CHECK
  ((TipoRenta IS NULL OR TipoRenta IN (''''RV'''',''''RF'''')) AND (ModalidadReferencia IS NULL OR ModalidadReferencia IN (''''Inmediata'''',''''Manual'''')));'');
 IF OBJECT_ID(''dbo.CK_Propuesta_ResponsablesCompletos'',''C'') IS NULL
 EXEC(N''ALTER TABLE dbo.Propuesta WITH CHECK ADD CONSTRAINT CK_Propuesta_ResponsablesCompletos CHECK
 ((TitularRepresentanteId IS NULL AND ResponsableOrdenRepresentanteId IS NULL AND ResponsableOperacionRepresentanteId IS NULL
   AND ReglaOrdenId IS NULL AND ReglaOperacionId IS NULL AND TipoRenta IS NULL AND ModalidadReferencia IS NULL)
  OR (CreadoPorRepresentanteId IS NOT NULL AND TitularRepresentanteId IS NOT NULL AND ResponsableOrdenRepresentanteId IS NOT NULL
   AND ResponsableOperacionRepresentanteId IS NOT NULL AND ReglaOrdenId IS NOT NULL AND ReglaOperacionId IS NOT NULL
   AND TipoRenta IS NOT NULL AND ModalidadReferencia IS NOT NULL));'');
 EXEC(N''CREATE OR ALTER TRIGGER dbo.TR_GrupoRepresentante_SinCiclos ON dbo.GrupoRepresentante AFTER INSERT,UPDATE AS
 BEGIN
  SET NOCOUNT ON;
  IF NOT UPDATE(GrupoPadreId) RETURN;
  DECLARE @ciclo int;
  ;WITH Ancestros AS (
   SELECT GrupoId Origen,GrupoPadreId Padre,CAST(''''|''''+CONVERT(varchar(12),GrupoId)+''''|'''' AS varchar(max)) Ruta,0 Nivel FROM inserted
   UNION ALL
   SELECT a.Origen,g.GrupoPadreId,a.Ruta+CONVERT(varchar(12),g.GrupoId)+''''|'''',a.Nivel+1
   FROM Ancestros a JOIN dbo.GrupoRepresentante g ON g.GrupoId=a.Padre
   WHERE a.Nivel<100 AND a.Ruta NOT LIKE ''''%|''''+CONVERT(varchar(12),g.GrupoId)+''''|%''''
  ) SELECT @ciclo=COUNT(*) FROM Ancestros WHERE Padre IS NOT NULL AND (Ruta LIKE ''''%|''''+CONVERT(varchar(12),Padre)+''''|%'''' OR Nivel=100)
   OPTION(MAXRECURSION 101);
  IF @ciclo>0 THROW 51102,''''La jerarquia contiene un ciclo o excede cien niveles.'''',1;
 END;'');
 COMMIT TRANSACTION;
END TRY
BEGIN CATCH
 IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
 THROW;
END CATCH;
');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
