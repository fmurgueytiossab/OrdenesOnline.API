SET NOCOUNT ON;
IF (EXISTS(SELECT 1 FROM #Mapa WHERE Nuevo=1) OR EXISTS(SELECT 1 FROM #Admins WHERE Crear=1)) AND
 (NOT EXISTS(SELECT 1 FROM sys.symmetric_keys WHERE name='DATAWEB_KEY') OR NOT EXISTS(SELECT 1 FROM sys.certificates WHERE name='DATAWEB_CERTIFICATE') OR OBJECT_ID('dbo.usp_EncryptText','P') IS NULL)
 THROW 51223,'Faltan las claves/procedimiento de cifrado. Restaurar/provisionar las claves originales; no se inventan ni reemplazan.',1;
DECLARE @altas int=0,@correos int=0,@gestores int=0,@legados int=0,@grupos int=0,@perfiles int=0,@miembros int=0,@reglas int=0,@opciones int=0;
DECLARE @codigo varchar(100),@id int,@nuevo bit,@nombre nvarchar(100),@dni varchar(8),@correo varchar(100),@externo bit;
DECLARE personas CURSOR LOCAL FAST_FORWARD FOR SELECT m.Codigo,m.Id,m.Nuevo,p.Nombre,p.Dni,p.Correo,p.EsExterno FROM #Mapa m JOIN #P p ON p.Codigo=m.Codigo ORDER BY p.Fila;
OPEN personas;
FETCH NEXT FROM personas INTO @codigo,@id,@nuevo,@nombre,@dni,@correo,@externo;
WHILE @@FETCH_STATUS=0
BEGIN
 IF @nuevo=1
 BEGIN
  -- Veinte caracteres aleatorios; nunca se devuelven ni se escriben en auditoria.
  DECLARE @clave nvarchar(20)=CONVERT(varchar(20),CRYPT_GEN_RANDOM(10),2),@cifrado varbinary(max)=NULL;
  EXEC dbo.usp_EncryptText @clave,@cifrado OUTPUT;
  IF @cifrado IS NULL THROW 51224,'No se pudo cifrar la clave inicial. No se aplica el lote.',1;
  INSERT dbo.UserRepresentante(Nombre,Dni,Correo_Corporativo,Password,CodigoTrabajador,EsExterno) VALUES(@nombre,@dni,@correo,@cifrado,@codigo,@externo);
  SET @id=CONVERT(int,SCOPE_IDENTITY());SET @altas+=1;
  UPDATE #Mapa SET Id=@id WHERE Codigo=@codigo;
  SET @clave=NULL;SET @cifrado=NULL;
 END;
 FETCH NEXT FROM personas INTO @codigo,@id,@nuevo,@nombre,@dni,@correo,@externo;
END;
CLOSE personas;DEALLOCATE personas;
DECLARE @adminNombre nvarchar(100),@adminDni varchar(8),@adminCorreo varchar(100),@altasAdmins int=0;
DECLARE administradores CURSOR LOCAL FAST_FORWARD FOR SELECT Nombre,Dni,Correo FROM #Admins WHERE Crear=1 ORDER BY Orden;
OPEN administradores;FETCH NEXT FROM administradores INTO @adminNombre,@adminDni,@adminCorreo;
WHILE @@FETCH_STATUS=0
BEGIN
 DECLARE @claveAdmin nvarchar(20)=CONVERT(varchar(20),CRYPT_GEN_RANDOM(10),2),@cifradoAdmin varbinary(max)=NULL;
 EXEC dbo.usp_EncryptText @claveAdmin,@cifradoAdmin OUTPUT;
 IF @cifradoAdmin IS NULL THROW 51224,'No se pudo cifrar la clave inicial administrativa. No se aplica el lote.',1;
 INSERT dbo.UserRepresentante(Nombre,Dni,Correo_Corporativo,Password,EsExterno) VALUES(@adminNombre,@adminDni,@adminCorreo,@cifradoAdmin,0);
 SET @altasAdmins+=1;SET @claveAdmin=NULL;SET @cifradoAdmin=NULL;
 FETCH NEXT FROM administradores INTO @adminNombre,@adminDni,@adminCorreo;
END;
CLOSE administradores;DEALLOCATE administradores;
IF @Actor IS NULL SELECT @Actor=RepresentanteId FROM dbo.UserRepresentante WHERE Dni=@DniActor AND Activo=1;
IF @ActorInicial=1
BEGIN
 IF @Actor IS NULL OR NOT EXISTS(SELECT 1 FROM dbo.UserRepresentante WHERE RepresentanteId=@Actor AND Dni=@DniActor AND Activo=1)
  THROW 51217,'No se pudo identificar al primer administrador solicitado.',1;
 UPDATE dbo.UserRepresentante SET EsAdmin=1 WHERE RepresentanteId=@Actor AND EsAdmin=0;
 INSERT dbo.RepresentanteConfiguracionAuditoria(ActorRepresentanteId,Entidad,Clave,DespuesJson)
 VALUES(@Actor,'administrador',CONVERT(varchar(80),@Actor),(SELECT @Actor RepresentanteId,@DniActor Dni,ORIGINAL_LOGIN() LoginSql,'Primer administrador explicito del Update' Origen FOR JSON PATH,WITHOUT_ARRAY_WRAPPER));
END;
IF NOT EXISTS(SELECT 1 FROM dbo.UserRepresentante WHERE RepresentanteId=@Actor AND Activo=1 AND EsAdmin=1)
 THROW 51217,'El actor no tiene permiso administrativo vigente.',1;
CREATE TABLE #AdminsElevados(Id int PRIMARY KEY);
UPDATE u SET EsAdmin=1 OUTPUT inserted.RepresentanteId INTO #AdminsElevados
 FROM dbo.UserRepresentante u JOIN #Admins a ON a.Dni=u.Dni AND LOWER(a.Correo)=LOWER(u.Correo_Corporativo)
 WHERE u.Activo=1 AND u.EsAdmin=0;
INSERT dbo.RepresentanteConfiguracionAuditoria(ActorRepresentanteId,Entidad,Clave,DespuesJson)
 SELECT @Actor,'administrador',CONVERT(varchar(80),e.Id),
 (SELECT e.Id RepresentanteId,u.Correo_Corporativo Correo,CONVERT(bit,1) EsAdmin,ORIGINAL_LOGIN() LoginSql,'Administrador inicial solicitado' Origen FOR JSON PATH,WITHOUT_ARRAY_WRAPPER)
 FROM #AdminsElevados e JOIN dbo.UserRepresentante u ON u.RepresentanteId=e.Id;
SELECT u.RepresentanteId,u.Nombre,u.Correo_Corporativo,u.EsAdmin FROM dbo.UserRepresentante u
 JOIN #Admins a ON a.Dni=u.Dni AND LOWER(a.Correo)=LOWER(u.Correo_Corporativo) ORDER BY a.Orden;
UPDATE u SET Correo_Corporativo=p.Correo FROM dbo.UserRepresentante u JOIN #Mapa m ON m.Id=u.RepresentanteId JOIN #P p ON p.Codigo=m.Codigo WHERE m.CorregirCorreo=1;
SET @correos=@@ROWCOUNT;
UPDATE u SET CodigoTrabajador=p.Codigo FROM dbo.UserRepresentante u JOIN #Mapa m ON m.Id=u.RepresentanteId JOIN #P p ON p.Codigo=m.Codigo WHERE u.CodigoTrabajador IS NULL;
INSERT dbo.CodeRepresentante(RepresentanteId,Cosabcli)
 SELECT m.Id,r.Cosabcli FROM #Mapa m JOIN #Referencias r ON r.Codigo=m.Codigo WHERE m.Nuevo=1
 AND NOT EXISTS(SELECT 1 FROM dbo.CodeRepresentante cr WITH(UPDLOCK,HOLDLOCK) WHERE cr.RepresentanteId=m.Id AND cr.Cosabcli=r.Cosabcli);
INSERT dbo.RepresentanteGestor(RepresentanteId,CodigoGestor,ModificadoPorId)
 SELECT m.Id,g.CodigoGestor,@Actor FROM #UG g JOIN #Mapa m ON m.Fila=g.Fila
 WHERE NOT EXISTS(SELECT 1 FROM dbo.RepresentanteGestor r WITH(UPDLOCK,HOLDLOCK) WHERE r.RepresentanteId=m.Id AND r.CodigoGestor=g.CodigoGestor);
SET @gestores=@@ROWCOUNT;
INSERT dbo.RepresentanteGestor(RepresentanteId,CodigoGestor,ModificadoPorId)
 SELECT l.Id,l.Codigo,@Actor FROM #Legado l
 WHERE NOT EXISTS(SELECT 1 FROM dbo.RepresentanteGestor r WITH(UPDLOCK,HOLDLOCK) WHERE r.RepresentanteId=l.Id AND r.CodigoGestor=l.Codigo);
SET @legados=@@ROWCOUNT;

DECLARE @gNombre nvarchar(100),@gPadre nvarchar(100),@gGlobal bit,@gId int,@gPadreId int;
DECLARE grupos CURSOR LOCAL FAST_FORWARD FOR SELECT Nombre,Padre,[Global] FROM #G ORDER BY Orden;
OPEN grupos;FETCH NEXT FROM grupos INTO @gNombre,@gPadre,@gGlobal;
WHILE @@FETCH_STATUS=0
BEGIN
 SELECT @gId=Id FROM #G WHERE Nombre=@gNombre;
 SET @gPadreId=NULL;IF @gPadre IS NOT NULL SELECT @gPadreId=Id FROM #G WHERE Nombre=@gPadre;
 IF @gId<0
 BEGIN
  INSERT dbo.GrupoRepresentante(Nombre,GrupoPadreId,PuedeConsultarTodosClientes,ModificadoPorId) VALUES(@gNombre,@gPadreId,@gGlobal,@Actor);
  SET @gId=CONVERT(int,SCOPE_IDENTITY());SET @grupos+=1;
 END
 ELSE
  UPDATE dbo.GrupoRepresentante SET GrupoPadreId=@gPadreId,PuedeConsultarTodosClientes=@gGlobal,ModificadoPorId=@Actor,FechaModificacionUtc=SYSUTCDATETIME()
  WHERE GrupoId=@gId AND (ISNULL(GrupoPadreId,-1)<>ISNULL(@gPadreId,-1) OR PuedeConsultarTodosClientes<>@gGlobal);
 UPDATE #G SET Id=@gId,IdPadre=@gPadreId WHERE Nombre=@gNombre;
 FETCH NEXT FROM grupos INTO @gNombre,@gPadre,@gGlobal;
END;
CLOSE grupos;DEALLOCATE grupos;
INSERT dbo.GrupoRepresentanteMiembro(GrupoId,RepresentanteId,IncluyeDescendientes,ModificadoPorId)
 SELECT g.Id,u.Id,m.Descendientes,@Actor FROM #Miembros m JOIN #G g ON g.Nombre=m.GrupoNombre JOIN #Mapa u ON u.Codigo=m.Codigo
 WHERE NOT EXISTS(SELECT 1 FROM dbo.GrupoRepresentanteMiembro c WITH(UPDLOCK,HOLDLOCK) WHERE c.GrupoId=g.Id AND c.RepresentanteId=u.Id);
SET @miembros=@@ROWCOUNT;
UPDATE c SET IncluyeDescendientes=1,ModificadoPorId=@Actor,FechaModificacionUtc=SYSUTCDATETIME()
 FROM dbo.GrupoRepresentanteMiembro c JOIN #G g ON g.Id=c.GrupoId JOIN #Miembros m ON m.GrupoNombre=g.Nombre JOIN #Mapa u ON u.Codigo=m.Codigo AND u.Id=c.RepresentanteId
 WHERE m.Descendientes=1 AND c.IncluyeDescendientes=0;
INSERT dbo.RepresentantePerfilRenta(RepresentanteId,TipoRenta,EsAsesor,EsOperador,ModificadoPorId)
 SELECT m.Id,v.Renta,v.Asesor,v.Operador,@Actor FROM #Mapa m JOIN #P p ON p.Codigo=m.Codigo CROSS APPLY(VALUES('RV',p.AsesorRv,p.OperadorRv),('RF',p.AsesorRf,p.OperadorRf)) v(Renta,Asesor,Operador)
 WHERE NOT EXISTS(SELECT 1 FROM dbo.RepresentantePerfilRenta c WITH(UPDLOCK,HOLDLOCK) WHERE c.RepresentanteId=m.Id AND c.TipoRenta=v.Renta);
SET @perfiles=@@ROWCOUNT;
DECLARE @rRenta char(2),@rAccion varchar(20),@rModo varchar(7),@rId int,@rTitular int;
DECLARE reglas CURSOR LOCAL FAST_FORWARD FOR SELECT r.Codigo,m.Id,r.Renta,r.Accion,r.Modo,r.ReglaId FROM #R r JOIN #Mapa m ON m.Codigo=r.Codigo WHERE r.Diferida=0 ORDER BY m.Fila,r.Renta,r.Accion;
OPEN reglas;FETCH NEXT FROM reglas INTO @codigo,@rTitular,@rRenta,@rAccion,@rModo,@rId;
WHILE @@FETCH_STATUS=0
BEGIN
 IF @rId IS NULL
 BEGIN
  INSERT dbo.ReglaResponsable(TitularRepresentanteId,TipoRenta,Accion,ModoResolucion,ModificadoPorId) VALUES(@rTitular,@rRenta,@rAccion,@rModo,@Actor);
  SET @rId=CONVERT(int,SCOPE_IDENTITY());SET @reglas+=1;
  IF @rModo='LISTA'
  BEGIN
   INSERT dbo.ReglaResponsableOpcion(ReglaId,ResponsableRepresentanteId)
    SELECT @rId,m.Id FROM #O o JOIN #Mapa m ON m.Codigo=o.Responsable WHERE o.Codigo=@codigo AND o.Renta=@rRenta AND o.Accion=@rAccion;
   SET @opciones+=@@ROWCOUNT;
  END;
  UPDATE #R SET ReglaId=@rId WHERE Codigo=@codigo AND Renta=@rRenta AND Accion=@rAccion;
 END;
 FETCH NEXT FROM reglas INTO @codigo,@rTitular,@rRenta,@rAccion,@rModo,@rId;
END;
CLOSE reglas;DEALLOCATE reglas;
INSERT dbo.RepresentanteConfiguracionAuditoria(ActorRepresentanteId,Entidad,Clave,DespuesJson)
 VALUES(@Actor,'actualizacion_consolidada',JSON_VALUE(@Lote,'$.Fingerprint'),
 (SELECT ORIGINAL_LOGIN() LoginSql,@Actor ActorRepresentanteId,@altas UsuariosAgregados,@altasAdmins AdministradoresAgregados,@correos CorreosCorregidos,@gestores GestoresExcelAgregados,@legados GestoresLegadosAgregados,
 @grupos GruposAgregados,@miembros MiembrosAgregados,@perfiles PerfilesAgregados,@reglas ReglasAgregadas,@opciones OpcionesAgregadas,
 (SELECT Codigo,Nombre,'CONTROL_EN_NOMBRE_OPERSAB' Observacion FROM #S WHERE ControlEnNombre=1 FOR JSON PATH) ObservacionesOrigen,JSON_QUERY(@Lote) Lote FOR JSON PATH,WITHOUT_ARRAY_WRAPPER));
SELECT 'APLICADO' Resultado,@Actor ActorRepresentanteId,@altas UsuariosAgregados,@altasAdmins AdministradoresAgregados,@correos CorreosCorregidos,@gestores GestoresExcelAgregados,@legados GestoresLegadosAgregados,
 @grupos GruposAgregados,@miembros MiembrosAgregados,@perfiles PerfilesAgregados,@reglas ReglasAgregadas,@opciones OpcionesAgregadas;
