/* Esquema solamente. No concede acceso a personas ni modifica OPERSAB.
   Ejecutar en DATAWEB tras Update 20261109 Representantes.sql.
   Tambien integrado en la version actual del Update 20261109 y del Create.
*/
SET XACT_ABORT ON;
IF OBJECT_ID('dbo.GrupoRepresentante','U') IS NULL
 THROW 51160,'Aplique primero el esquema de representantes.',1;
BEGIN TRY
 BEGIN TRANSACTION;
 IF COL_LENGTH('dbo.GrupoRepresentante','PuedeConsultarTodosClientes') IS NULL
  ALTER TABLE dbo.GrupoRepresentante ADD PuedeConsultarTodosClientes bit NOT NULL
   CONSTRAINT DF_GrupoRepresentante_ConsultaGlobal DEFAULT(0) WITH VALUES;
 COMMIT TRANSACTION;
END TRY
BEGIN CATCH
 IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
 THROW;
END CATCH;
