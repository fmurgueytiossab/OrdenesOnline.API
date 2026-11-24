-- OrdenesOnline.API | Actualización puntual para DATAWEB restaurada en Test.
-- Aplicar=0 revisa. Si hay pendientes, Aplicar=1 agrega solo la columna o la clave faltantes.
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Aplicar bit=0;
DECLARE @ServidorEsperado sysname=N'SvrBD011';
DECLARE @BaseDataweb sysname=N'DATAWEB';

IF DB_NAME()<>@BaseDataweb OR ISNULL(CONVERT(sysname,SERVERPROPERTY('ServerName')),N'')<>@ServidorEsperado
    THROW 51200,'Seleccione DATAWEB en SvrBD011 antes de ejecutar el Update.',1;
IF @@TRANCOUNT<>0
    THROW 51203,'Ejecute el Update sin una transaccion externa abierta.',1;

DECLARE @Propuesta int=OBJECT_ID(N'dbo.Propuesta','U');
DECLARE @Representante int=OBJECT_ID(N'dbo.UserRepresentante','U');
DECLARE @RepresentanteId int=COLUMNPROPERTY(@Representante,N'RepresentanteId','ColumnId');
IF @Propuesta IS NULL OR @RepresentanteId IS NULL
    THROW 51202,'Falta dbo.Propuesta o dbo.UserRepresentante.RepresentanteId en la copia.',1;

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

    IF @Aplicar=1
    BEGIN
        IF @AgregarColumna=1 ALTER TABLE dbo.Propuesta ADD CanceladoPorRepresentanteId int NULL;
        IF @AgregarFk=1 EXEC sys.sp_executesql N'ALTER TABLE dbo.Propuesta WITH CHECK
            ADD CONSTRAINT FK_Propuesta_CanceladoPorRepresentanteId FOREIGN KEY(CanceladoPorRepresentanteId)
            REFERENCES dbo.UserRepresentante(RepresentanteId);';
    END;

    COMMIT TRANSACTION;
    SELECT CASE WHEN @AgregarColumna=0 AND @AgregarFk=0 THEN 'AL_DIA'
                WHEN @Aplicar=0 THEN 'REVISION_ESQUEMA' ELSE 'ESQUEMA_APLICADO' END AS Resultado,
        @ServidorEsperado AS Servidor, DB_NAME() AS BaseDatos,
        N'dbo.Propuesta.CanceladoPorRepresentanteId' AS Columna,
        @AgregarColumna AS AgregarColumna, @AgregarFk AS AgregarClaveForanea;
END TRY
BEGIN CATCH
    IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
