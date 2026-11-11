-- Objetos base requeridos por el API. Sin cambios a claves ni contrasenas existentes.

IF COL_LENGTH('dbo.Propuesta','estado') IS NULL ALTER TABLE dbo.Propuesta ADD estado varchar(20) NULL;

IF OBJECT_ID(N'dbo.Token',N'U') IS NULL
BEGIN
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
END;

IF OBJECT_ID(N'dbo.PropuestaDocuSign',N'U') IS NULL
BEGIN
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
END;

IF OBJECT_ID(N'dbo.PropuestaDocuSignFirmante',N'U') IS NULL
BEGIN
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
END;

-- Compatibilidad de instalaciones previas de DocuSign: conserva la fecha y amplia a tres titulares.
IF COL_LENGTH('dbo.PropuestaDocuSign','FechaEstadoUtc') IS NOT NULL
BEGIN
 IF COL_LENGTH('dbo.PropuestaDocuSign','FechaCambioEstadoUtc') IS NOT NULL
  THROW 51226,'Existen ambas columnas de fecha DocuSign; conciliar antes de actualizar.',1;
 EXEC sys.sp_rename N'dbo.PropuestaDocuSign.FechaEstadoUtc',N'FechaCambioEstadoUtc',N'COLUMN';
END;
IF COL_LENGTH('dbo.PropuestaDocuSign','FechaCambioEstadoUtc') IS NULL OR COL_LENGTH('dbo.PropuestaDocuSignFirmante','RecipientId') IS NULL
 THROW 51226,'Esquema DocuSign previo incompatible; no se inventan fechas ni destinatarios.',1;
IF EXISTS(SELECT 1 FROM sys.check_constraints WHERE parent_object_id=OBJECT_ID('dbo.PropuestaDocuSign') AND name='CK_PropuestaDocuSign_FirmasRequeridas' AND definition NOT LIKE '%3%')
BEGIN
 ALTER TABLE dbo.PropuestaDocuSign DROP CONSTRAINT CK_PropuestaDocuSign_FirmasRequeridas;
 ALTER TABLE dbo.PropuestaDocuSign WITH CHECK ADD CONSTRAINT CK_PropuestaDocuSign_FirmasRequeridas CHECK(FirmasRequeridas IN(1,2,3));
END;
IF EXISTS(SELECT 1 FROM sys.check_constraints WHERE parent_object_id=OBJECT_ID('dbo.PropuestaDocuSignFirmante') AND name='CK_PropuestaDocuSignFirmante_Funcion' AND definition NOT LIKE '%Titular3%')
BEGIN
 ALTER TABLE dbo.PropuestaDocuSignFirmante DROP CONSTRAINT CK_PropuestaDocuSignFirmante_Funcion;
 ALTER TABLE dbo.PropuestaDocuSignFirmante WITH CHECK ADD CONSTRAINT CK_PropuestaDocuSignFirmante_Funcion CHECK(Funcion IN('Cliente','Titular1','Titular2','Titular3'));
END;

IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('dbo.Token') AND name='IX_Token_TokenHash')
    CREATE UNIQUE INDEX [IX_Token_TokenHash] ON [dbo].[Token] ([TokenHash]);

IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('dbo.Token') AND name='IX_Token_UserId_Type')
    CREATE INDEX [IX_Token_UserId_Type] ON [dbo].[Token] ([UserId],[Type]);

IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('dbo.PropuestaDocuSign') AND name='UX_PropuestaDocuSign_Sobre')
    CREATE UNIQUE INDEX UX_PropuestaDocuSign_Sobre
        ON dbo.PropuestaDocuSign (AccountId, EnvelopeId);

IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('dbo.PropuestaDocuSign') AND name='UX_PropuestaDocuSign_PropuestaVigente')
    CREATE UNIQUE INDEX UX_PropuestaDocuSign_PropuestaVigente
        ON dbo.PropuestaDocuSign (PropuestaId)
        WHERE EsVigente = 1;

IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('dbo.PropuestaDocuSign') AND name='IX_PropuestaDocuSign_Historial')
    CREATE INDEX IX_PropuestaDocuSign_Historial
        ON dbo.PropuestaDocuSign (PropuestaId, FechaRegistroUtc DESC);

IF OBJECT_ID(N'dbo.usp_EncryptText',N'P') IS NULL
    EXEC(N'CREATE PROCEDURE [dbo].[usp_EncryptText]
    @TextToEncrypt NVARCHAR(MAX), @EncryptedText VARBINARY(MAX) OUTPUT
AS
BEGIN
    OPEN SYMMETRIC KEY DATAWEB_KEY DECRYPTION BY CERTIFICATE DATAWEB_CERTIFICATE;
    SET @EncryptedText = ENCRYPTBYKEY(KEY_GUID(''DATAWEB_KEY''), @TextToEncrypt);
    CLOSE SYMMETRIC KEY DATAWEB_KEY;
END;');

IF OBJECT_ID(N'dbo.usp_DecryptText',N'P') IS NULL
    EXEC(N'CREATE PROCEDURE [dbo].[usp_DecryptText]
    @EncryptedText VARBINARY(MAX), @decryptedText NVARCHAR(MAX) OUTPUT
AS
BEGIN
    OPEN SYMMETRIC KEY DATAWEB_KEY DECRYPTION BY CERTIFICATE DATAWEB_CERTIFICATE;
    SET @decryptedText = CONVERT(NVARCHAR(MAX), DECRYPTBYKEY(@EncryptedText));
    CLOSE SYMMETRIC KEY DATAWEB_KEY;
END;');

IF OBJECT_ID(N'dbo.usp_getRepresentantePassword',N'P') IS NULL
    EXEC(N'CREATE PROCEDURE [dbo].[usp_getRepresentantePassword] @correo VARCHAR(50)
AS
BEGIN
    DECLARE @encryptedPassword VARBINARY(MAX), @decryptedPassword NVARCHAR(MAX);
    SELECT @encryptedPassword = [Password] FROM dbo.UserRepresentante WHERE Correo_Corporativo=@correo;
    EXECUTE dbo.usp_DecryptText @encryptedPassword, @decryptedPassword OUTPUT;
    SELECT @decryptedPassword;
END;');

IF OBJECT_ID(N'dbo.usp_isValidRepresentantePassword',N'P') IS NULL
    EXEC(N'CREATE PROCEDURE [dbo].[usp_isValidRepresentantePassword] @correo VARCHAR(50), @password VARCHAR(100)
AS
BEGIN
    DECLARE @encryptedPassword VARBINARY(MAX), @decryptedPassword NVARCHAR(20);
    SELECT @encryptedPassword = [Password] FROM dbo.UserRepresentante WHERE Correo_Corporativo=@correo;
    EXECUTE dbo.usp_DecryptText @encryptedPassword, @decryptedPassword OUTPUT;
    SELECT IsValid = CASE WHEN @decryptedPassword=@password THEN 1 ELSE 0 END, RepresentanteId
    FROM dbo.UserRepresentante WHERE Correo_Corporativo=@correo;
END;');

IF OBJECT_ID(N'dbo.usp_updateRepresentantePassword',N'P') IS NULL
    EXEC(N'CREATE PROCEDURE [dbo].[usp_updateRepresentantePassword] @correo VARCHAR(50), @password NVARCHAR(MAX)
AS
BEGIN
    DECLARE @encryptedPassword VARBINARY(MAX), @sql NVARCHAR(MAX);
    EXECUTE dbo.usp_EncryptText @password, @encryptedPassword OUTPUT;
    UPDATE dbo.UserRepresentante SET [Password]=@encryptedPassword WHERE Correo_Corporativo=@correo;
    RETURN @@ROWCOUNT;
END;');
