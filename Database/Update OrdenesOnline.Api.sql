-- OrdenesOnline.API | Autor de cancelación y auditoría de firma y acceso en DATAWEB de Test.
-- @Aplicar=0 muestra los objetos pendientes. @Aplicar=1 agrega los que falten.
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Aplicar bit=0;
DECLARE @ServidorEsperado sysname=N'SvrBD011';
DECLARE @BaseDataweb sysname=N'DATAWEB';
DECLARE @ServidorActual sysname=CONVERT(sysname,SERVERPROPERTY('ServerName'));
DECLARE @BaseActual sysname=DB_NAME();

IF @BaseActual<>@BaseDataweb OR ISNULL(@ServidorActual,N'')<>@ServidorEsperado
BEGIN
    DECLARE @ErrorDestino nvarchar(2048)=CONCAT(
        N'Destino esperado: servidor ',@ServidorEsperado,N', base ',@BaseDataweb,
        N'. Destino actual: servidor ',COALESCE(@ServidorActual,N'(desconocido)'),N', base ',@BaseActual,N'.');
    THROW 51200,@ErrorDestino,1;
END;
IF @@TRANCOUNT<>0
    THROW 51203,'Ejecute el Update sin una transaccion externa abierta.',1;

DECLARE @Propuesta int=OBJECT_ID(N'dbo.Propuesta','U');
DECLARE @Representante int=OBJECT_ID(N'dbo.UserRepresentante','U');
DECLARE @RepresentanteId int=COLUMNPROPERTY(@Representante,N'RepresentanteId','ColumnId');
IF @Propuesta IS NULL OR @RepresentanteId IS NULL
   OR COL_LENGTH(N'dbo.PropuestaDocuSign',N'PropuestaDocuSignId') IS NULL
    THROW 51202,'Falta el esquema base de Propuesta, UserRepresentante o PropuestaDocuSign.',1;

BEGIN TRY
    BEGIN TRANSACTION;
    DECLARE @Bloqueo int, @Modo varchar(9)=CASE WHEN @Aplicar=1 THEN 'Exclusive' ELSE 'Shared' END;
    EXEC @Bloqueo=sys.sp_getapplock @Resource=N'OrdenesOnline.Representantes',@LockMode=@Modo,
        @LockOwner=N'Transaction',@LockTimeout=10000;
    IF @Bloqueo<0 THROW 51204,'Configuracion ocupada.',1;

    DECLARE @Autor int=COLUMNPROPERTY(@Propuesta,N'CanceladoPorRepresentanteId','ColumnId');
    DECLARE @AgregarColumna bit=CASE WHEN @Autor IS NULL THEN 1 ELSE 0 END;
    IF @AgregarColumna=0 AND NOT EXISTS (
        SELECT 1 FROM sys.columns WHERE object_id=@Propuesta AND column_id=@Autor
          AND user_type_id=TYPE_ID(N'int') AND is_nullable=1 AND is_computed=0 AND default_object_id=0)
        THROW 51228,'Propuesta.CanceladoPorRepresentanteId debe ser int NULL sin valor predeterminado.',1;

    DECLARE @AgregarFk bit=CASE WHEN EXISTS (
        SELECT 1 FROM sys.foreign_keys fk
        JOIN sys.foreign_key_columns fc ON fc.constraint_object_id=fk.object_id
        WHERE fk.parent_object_id=@Propuesta AND fc.parent_column_id=@Autor
          AND fk.referenced_object_id=@Representante AND fc.referenced_column_id=@RepresentanteId
          AND fk.is_disabled=0 AND fk.is_not_trusted=0 AND fk.is_not_for_replication=0
          AND fk.delete_referential_action=0 AND fk.update_referential_action=0
          AND NOT EXISTS (SELECT 1 FROM sys.foreign_key_columns other
                          WHERE other.constraint_object_id=fk.object_id AND other.constraint_column_id>1)
    ) THEN 0 ELSE 1 END;

    IF @AgregarFk=1 AND (
        OBJECT_ID(N'dbo.FK_Propuesta_CanceladoPorRepresentanteId','F') IS NOT NULL
        OR EXISTS (SELECT 1 FROM sys.foreign_key_columns WHERE parent_object_id=@Propuesta AND parent_column_id=@Autor))
        THROW 51229,'Existe una clave foranea incompatible o deshabilitada para el autor de cancelacion.',1;

    DECLARE @AgregarHistorialDocuSign bit=CASE WHEN OBJECT_ID(N'dbo.PropuestaDocuSignEvento','U') IS NULL THEN 1 ELSE 0 END;
    DECLARE @AgregarAuditoriaAcceso bit=CASE WHEN OBJECT_ID(N'dbo.RepresentanteAccesoAuditoria','U') IS NULL THEN 1 ELSE 0 END;

    IF @Aplicar=1
    BEGIN
        IF @AgregarColumna=1 ALTER TABLE dbo.Propuesta ADD CanceladoPorRepresentanteId int NULL;
        IF @AgregarFk=1 EXEC sys.sp_executesql N'ALTER TABLE dbo.Propuesta WITH CHECK
            ADD CONSTRAINT FK_Propuesta_CanceladoPorRepresentanteId FOREIGN KEY(CanceladoPorRepresentanteId)
            REFERENCES dbo.UserRepresentante(RepresentanteId);';
    END;

    IF @Aplicar=1 AND @AgregarHistorialDocuSign=1
    BEGIN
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
    END;

    IF @Aplicar=1 AND @AgregarAuditoriaAcceso=1
    BEGIN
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
    END;

    COMMIT TRANSACTION;
    SELECT CASE WHEN @AgregarColumna=0 AND @AgregarFk=0 AND @AgregarHistorialDocuSign=0 AND @AgregarAuditoriaAcceso=0 THEN 'AL_DIA'
                WHEN @Aplicar=0 THEN 'REVISION_ESQUEMA' ELSE 'ESQUEMA_APLICADO' END AS Resultado,
        @ServidorActual AS Servidor, @BaseActual AS BaseDatos,
        @AgregarColumna AS AgregarColumna, @AgregarFk AS AgregarClaveForanea,
        @AgregarHistorialDocuSign AS AgregarHistorialDocuSign, @AgregarAuditoriaAcceso AS AgregarAuditoriaAcceso;
END TRY
BEGIN CATCH
    IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
