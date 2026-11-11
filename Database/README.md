# Base de datos de OrdenesOnline.API

Guía vigente, consolidada el 10 de noviembre de 2026. En esta carpeta solo hay dos scripts SQL y esta guía.

| Situación | Qué ejecutar |
| --- | --- |
| Base existente, original o parcialmente actualizada | **Update OrdenesOnline.Api.sql**. Incluye esquema, usuarios, gestores, grupos, Master, perfiles y reglas. |
| Base nueva vacía | **Create OrdenesOnline.Api.sql** para crear el esquema; después el mismo **Update** para los datos y la configuración. |

El Update es autocontenido: se ejecuta en SSMS sin SQLCMD, PowerShell, Excel instalado, JSON externos ni scripts auxiliares. Sustituye todos los Updates, provisionamientos y preparaciones separados que se entregaron antes. El Seed antiguo se conserva únicamente como fixture de regresión, no como paso de instalación.

## Ejecutar sobre la base de prueba actual

1. Abrir `Update OrdenesOnline.Api.sql` en SSMS y seleccionar `DATAWEB` de `SvrBD011`, el destino verificado. OPERSAB debe estar en ese mismo servidor SQL.
2. Ejecutar el archivo completo con `@Aplicar=0`. Solo consulta y utiliza tablas temporales: no crea objetos permanentes, no inserta usuarios y no consume identidades. Revisar sus resultados.
3. Cambiar únicamente `@Aplicar` a `1` y ejecutar otra vez el archivo completo. Esquema y carga se aplican en una sola transacción. Un conflicto revierte todo el intento.
4. Comprobar el resultado final `APLICADO` y los contadores. No volver a ejecutar los scripts antiguos. Repetir el Update no duplica usuarios, grupos, asignaciones ni reglas y no reemplaza contraseñas existentes.
5. Ejecutar/desplegar las versiones compatibles del API y Angular y reiniciar el API. La configuración local entregada usa `Representantes:UsarGestoresExplicitos=true`. Revisar que User Secrets o `Representantes__UsarGestoresExplicitos` no la sobrescriban. El SQL no reinicia IIS ni despliega software.

Los parámetros de servidor/bases ya están completados para el destino revisado. El actor es el representante 34. Si aún no hay administrador activo, `@DniPrimerAdministrador='72372488'` permite provisionar explícitamente solo a esa persona, comprobando su DNI y cuenta. Si otro administrador activo ya existe y el actor no está autorizado, el Update se detiene. No se conceden permisos de administración a Sonia o Cecilia por pertenecer a Master.

La previsualización muestra identidades negativas para usuarios o grupos todavía inexistentes: son identificadores temporales del plan, no IDs que se escribirán en la base.

## Qué incluye el Update

- Completa los objetos base que falten: Token, PropuestaDocuSign, PropuestaDocuSignFirmante, sus índices y los procedimientos de contraseña ausentes. Agrega `Propuesta.estado` nullable cuando no exista, sin inventar estados para el historial.
- Integra el esquema completo de representantes: CodigoTrabajador, Activo/EsAdmin, carteras por gestor, grupos jerárquicos, perfiles descriptivos, reglas/opciones, ausencias y auditoría. Reconoce el nombre anterior CodigoPersonalOpersab y lo renombra conservando valores; si ambos nombres existen, detiene la actualización.
- Incorpora la instantánea conciliada del Excel: **41 personas**, de las cuales **32 ya existen y nueve requieren cuenta en UserRepresentante** en la última revisión del 11 de noviembre. Ramos Maita ya existe y no se duplica. Configura **46 asignaciones de gestor del Excel**, **ocho grupos**, **82 perfiles descriptivos** y **164 reglas**. Estos son totales del lote; los contadores de inserciones serán menores si ya se cargó parte.
- Conserva CodeRepresentante y sus relaciones 1:N. Solo añade referencias personales comprobadas para cuentas creadas por el lote. No reasigna clientes en OPERSAB.
- Con `@ConservarCarterasFueraExcel=1` intenta migrar también las carteras legadas de usuarios fuera del Excel y exige gestores existentes/activos. En la base de prueba, el gestor artificial 026775 impide esa modalidad. Para cargar exclusivamente el Excel usar `@ConservarCarterasFueraExcel=0`; esto conserva usuarios y CodeRepresentante, pero no genera sus asignaciones legadas. No se inventan reglas de responsables para usuarios fuera del Excel.
- César Helfer usa `chelfer@seminariosab.com.pe`. Para Lesly Nuñez se conserva explícitamente `lnunez@seminariosab.com.pe`, por decisión del usuario, aunque sab_personal tenga `leslynunes@seminariosab.com.pe`. Conserva sus IDs y contraseñas y los demás correos corporativos existentes aprobados. En la última vista previa no quedan correcciones de correo por aplicar.
- Registra el lote, el operador administrativo, el login técnico SQL, las exclusiones y los contadores en RepresentanteConfiguracionAuditoria.

El script revalida código, tipo/documento, nombre y correo de personal contra OPERSAB antes de aplicar. También comprueba catálogo activo, identidades/duplicados, grupos existentes, membresías y asignaciones desactivadas y reglas previas. Un conflicto no se normaliza ni se omite silenciosamente. Las reglas incompatibles requieren revisión; no se sobrescriben ni se recortan sus alternativas.

El error 51215 ahora devuelve la fila, persona, ID de usuario, motivo concreto y los valores actuales/esperados. Si el correo cambió después de generar el lote, se debe conciliar y regenerar; no se fuerza una actualización ni se excluye a las demás personas. Esa verificación se mantiene también después de una corrección ya aplicada, para permitir repetir el mismo lote sin duplicar usuarios.

## Personas pendientes

Ángela Zapata se incorpora con CodigoTrabajador 0120, DNI 73233764 y el correo azapata@seminariosab.com.pe confirmado por el usuario. No se modifica el Gmail registrado en sab_personal.

Pastor Rafael queda en stand by por indicación del usuario. Se verificó el cliente 001725 con DNI 07276763 y se conserva rpastor@seminariosab.com.pe como correo confirmado en preparación. No tiene coincidencia en sab_personal; el motivo de exclusión conserva la referencia del cliente y DNI encontrados. No se crea su cuenta ni se inventa un CodigoTrabajador. Pastor Fernando Alejandro es otra persona y no se utiliza como sustituto.

Esos NULL solo aparecen en el plan y la auditoría; no se insertan en las columnas obligatorias de UserRepresentante ni se altera su nulabilidad. Jhoana López sí se incorpora como operadora sin cartera propia porque forma parte de las alternativas RF.

`ALTA_USUARIO_DATAWEB` significa que no existe la cuenta de acceso en UserRepresentante por DNI, correo ni CodigoTrabajador. No significa crear un gestor en OPERSAB. El resultado distingue `EstadoGestores`, la lista de gestores, los clientes activos asignados a esos gestores y las referencias personales de la persona en clientes. Tener cero referencias personales no equivale a tener cero clientes a cargo. Un gestor activo sin clientes también se asigna.

Una regla que dependa de una persona pendiente queda diferida completa y se informa, sin publicar una lista reducida. En el lote actual no hay reglas diferidas. Las exclusiones no eliminan cuentas existentes ni modifican las personas excluidas.

## Grupos y consulta

```text
Master
├── Mesa de Negociacion
├── Oficina Principal
└── Oficina Onyx
    ├── Onyx RV - Canales
    ├── Onyx RV - Heredia
    ├── Onyx RV - Leslye
    └── Onyx RV - Machuca
```

G=Oficina y H=Subgrupo. La persona se incorpora al último nivel informado. No se incorpora a todos los integrantes de Onyx también al padre: eso mezclaría las carteras de sus subgrupos. Un supervisor consulta descendientes solamente cuando su membresía lo autoriza. No hay acceso ascendente, lateral ni transmisión de los permisos que otro integrante recibió de un grupo distinto.

Sonia y Cecilia tienen membresía directa en Master con `PuedeConsultarTodosClientes=1`. Pueden consultar todos los clientes activos, incluso sin gestor o sin titular DATAWEB. Se mantienen el filtro de estado distinto de 9, la búsqueda, los límites y la información de bloqueos. El permiso global no se propaga a compañeros de oficina ni concede por sí solo creación de propuestas, marcado de ingreso o administración.

El alcance normal utiliza una sola fuente: miembros autorizados → RepresentanteGestor → clientes.gestor. Los miembros activos comparten la unión deduplicada de sus carteras para consultar, crear propuestas y marcar Ingresado. No hay flags adicionales para estas dos acciones. Master agrega consulta global sin ampliar por sí solo el alcance operativo. Desactivar usuario/grupo/membresía revoca el alcance correspondiente. La API vuelve a comprobar el usuario activo y el alcance vigente; una selección enviada por el navegador no los concede.

## Responsables, títulos y disponibilidad

| Excel | Regla independiente |
| --- | --- |
| Envio Orden RV | RV + ENVIO_ORDEN |
| Envio OPE RV | RV + ENVIO_OPERACION |
| Envio Orden RF | RF + ENVIO_ORDEN |
| Envio OPE RF | RF + ENVIO_OPERACION |

`=` significa el titular de la fila del Excel, aunque otro usuario prepare la propuesta. Se conserva por separado quién la creó, el titular de cartera, el responsable formal de orden y el ejecutor. Nombre_Operador y Correo_Corporativo guardan el responsable formal histórico; no se reemplazan por el usuario conectado.

Una lista como Aspillaga/Alcorta/Otegui/Lopez produce exactamente esas alternativas verificadas. Las cuatro reglas no son permisos obtenidos por pertenecer a una oficina. Asesor RV/RF y Operador RV/RF son títulos descriptivos: no filtran ni conceden opciones. Las cuentas inactivas y las ausencias vigentes excluyen ejecutores. HabilitadoEjecutar se retira.

Los motivos iniciales de ausencia son Vacaciones, Descanso médico, Licencia y Otro. Se usan intervalos UTC [desde,hasta), con fin posterior al inicio y sin solapamientos. La disponibilidad, las reglas y los permisos se revalidan al confirmar; un cambio obliga a renovar la selección. Inmediata/Manual son referencias y no alteran firmas, prioridad, ejecución, Tipo_Orden ni estados.

## Base nueva y cifrado

El Create contiene quince tablas y cinco procedimientos y rechaza una base que ya tenga objetos del API. Incluye el mismo esquema de representantes que el Update y no carga personas ni ejecuta otros archivos.

Para cargar una base nueva, usar después el mismo Update ajustando sus parámetros al servidor/base nuevos. Si no hay usuarios, indicar `@ActorRepresentanteId=NULL` y el DNI de una persona incluida y verificada en `@DniPrimerAdministrador`. Solo esa persona se provisiona como primer administrador.

Las altas requieren DATAWEB_KEY y DATAWEB_CERTIFICATE correctamente provisionados. Ni Create ni Update inventan, sustituyen o exportan claves. Para reutilizar contraseñas antiguas se deben restaurar las claves originales con su cadena de protección. En la base actual esas claves y el procedimiento de cifrado existen. Las cuentas nuevas reciben una clave aleatoria cifrada que no se muestra; se utiliza el restablecimiento existente para habilitar acceso. La carga no envía mensajes.

## Simplificación de representantes

`EsAdmin` reemplaza a `EsAdministradorRepresentantes`, conservando su valor. `Activo` habilita la cuenta; `EsAdmin` permite administrar la configuración, sin ampliar la cartera. Se eliminan `PuedeCrearPropuestas` y `PuedeMarcarIngresado` de UserRepresentante y sus equivalentes de GrupoRepresentanteMiembro. Marcar Ingresado conserva las validaciones de firma, estado y cartera.

Se retira `Propuesta.CorreoResponsableOperacion`, incluido el guardado desde la API. Se mantienen el ID del ejecutor y NombreResponsableOperacion como referencia histórica; su correo vigente se obtiene de UserRepresentante si se necesita. El Update sustituye el check de responsables anterior antes de eliminar la columna.

`GrupoRepresentante.GrupoPadreId` define la jerarquía entre grupos. `GrupoRepresentanteMiembro.IncluyeDescendientes` define el alcance de esa persona: 0 comparte las carteras del grupo, 1 incluye también los subgrupos activos a cualquier profundidad. No concede acceso al grupo padre ni a grupos hermanos. Master mantiene su consulta global independiente.

Se retiran `VersionFila` de las tablas de configuración de representantes y `HabilitadoEjecutar` de RepresentantePerfilRenta. La revisión de configuración, las transacciones y los bloqueos existentes siguen detectando selecciones desactualizadas. Las VersionFila de DocuSign no pertenecen a esta configuración y se conservan. El Update elimina los defaults asociados a las columnas retiradas; una dependencia adicional incompatible provoca rollback.

Aplicar este Update y publicar API/WEB compatibles en la misma ventana de mantenimiento: las versiones anteriores usan los nombres y columnas retirados. El archivo mantiene Aplicar=0 hasta su revisi?n.

## Recuperar error 15581 con el respaldo de la master key

Diagnóstico confirmado el 10 de noviembre: en SvrBD011/DATAWEB existen la master key, DATAWEB_CERTIFICATE y DATAWEB_KEY. Aunque is_master_key_encrypted_by_server=1, una conexión nueva no puede abrir la clave simétrica y obtiene 15581. El error 15315 es consecuencia de que esa apertura falló. La existencia de las claves y ese indicador no prueban que la cadena pueda descifrarse.

El usuario dispone de la contraseña del respaldo DATAWEB_MasterKey.key, no de la contraseña original de la master key. No son la contraseña SQL ni la contraseña del usuario de la aplicación. Copiar el archivo al disco no lo restaura.

1. Conservar un backup completo de DATAWEB y restaurarlo como una base de comprobación, por ejemplo DATAWEB_ValidarClave. Debe ser una copia completa con certificado, clave simétrica y datos cifrados; una base vacía con una master key nueva no valida los datos existentes.
2. Colocar DATAWEB_MasterKey.key en una ruta del servidor SvrBD011 que pueda leer la cuenta de servicio de SQL Server. Una ruta de Downloads del equipo donde se ejecuta SSMS no sirve si el archivo no está también accesible desde el servidor.
3. Usar una cuenta SQL con CONTROL sobre la base de comprobación. Reemplazar los dos marcadores de contraseña solo en SSMS; no compartirlos en el chat ni guardarlos en el repositorio. Ejecutar el bloque completo, con la base de comprobación ya creada:

```sql
USE [DATAWEB_ValidarClave];
IF CONVERT(sysname,SERVERPROPERTY('ServerName'))<>N'SvrBD011'
 OR DB_NAME()<>N'DATAWEB_ValidarClave'
 THROW 51300,'Servidor/base distintos de la copia de comprobacion.',1;
BEGIN TRY
 RESTORE MASTER KEY
  FROM FILE=N'D:\Respaldos\DATAWEB_MasterKey.key'
  DECRYPTION BY PASSWORD='CONTRASENA_DEL_RESPALDO'
  ENCRYPTION BY PASSWORD='NUEVA_CONTRASENA_DE_LA_MASTER_KEY'
  FORCE;
 OPEN MASTER KEY DECRYPTION BY PASSWORD='NUEVA_CONTRASENA_DE_LA_MASTER_KEY';
 IF EXISTS(SELECT 1 FROM sys.databases WHERE database_id=DB_ID() AND is_master_key_encrypted_by_server=0)
  ALTER MASTER KEY ADD ENCRYPTION BY SERVICE MASTER KEY;
 CLOSE MASTER KEY;
END TRY
BEGIN CATCH
 THROW;
END CATCH;
```

DECRYPTION utiliza la contraseña que protege el archivo de respaldo. ENCRYPTION define la contraseña con la que se protegerá la master key restaurada; conservarla de forma segura. ADD ENCRYPTION BY SERVICE MASTER KEY permite que la instancia abra la master key automáticamente. Estas operaciones no cambian las contraseñas de UserRepresentante.

FORCE es necesario cuando SQL Server no puede abrir la master key actual, pero puede causar pérdida de acceso a claves dependientes si el respaldo es incorrecto o de otra versión. Por eso no se aplica primero a DATAWEB ni se sustituye por CREATE/DROP/REGENERATE de claves. No se restaura la SERVICE MASTER KEY de toda la instancia para este problema.

4. Abrir una conexión nueva de SSMS y comprobar la copia sin imprimir ninguna contraseña:

```sql
USE [DATAWEB_ValidarClave];
IF DB_NAME()<>N'DATAWEB_ValidarClave' THROW 51300,'Base incorrecta.',1;
BEGIN TRY
 OPEN SYMMETRIC KEY DATAWEB_KEY DECRYPTION BY CERTIFICATE DATAWEB_CERTIFICATE;
 DECLARE @total bigint,@fallos bigint;
 SELECT @total=COUNT_BIG(*),
        @fallos=COUNT_BIG(CASE WHEN DECRYPTBYKEY([Password]) IS NULL THEN 1 END)
 FROM dbo.UserRepresentante;
 CLOSE SYMMETRIC KEY DATAWEB_KEY;
 SELECT @total TotalUsuarios,@fallos NoDescifrables;
 IF @total=0 OR @fallos<>0 THROW 51301,'No se valido el respaldo con todos los datos; detener la recuperacion.',1;
END TRY
BEGIN CATCH
 IF EXISTS(SELECT 1 FROM sys.openkeys WHERE key_name='DATAWEB_KEY') CLOSE SYMMETRIC KEY DATAWEB_KEY;
 THROW;
END CATCH;
```

El resultado esperado es la cantidad real de usuarios y NoDescifrables=0. Si hay errores o NULL de descifrado, detenerse y revisar el respaldo; no repetir FORCE sobre DATAWEB.

5. Solo después de validar la copia y conservando el backup completo, repetir la restauración/apertura/protección en DATAWEB, cambiando tanto USE como la comprobación de nombre. Verificar nuevamente desde una conexión nueva. Entonces se puede repetir el procedimiento de contraseña y continuar el Update de representantes.

El procedimiento se reprodujo únicamente con claves y datos sintéticos en LocalDB: sin FORCE falló con 15329; el respaldo correcto con FORCE conservó los datos y la apertura automática funcionó desde una sesión nueva. Eso no valida por sí solo el archivo real del usuario. No se restauraron claves ni se alteró DATAWEB desde esta sesión.

Referencias: [RESTORE MASTER KEY](https://learn.microsoft.com/en-us/sql/t-sql/statements/restore-master-key-transact-sql?view=sql-server-ver17), [ALTER MASTER KEY](https://learn.microsoft.com/en-us/sql/t-sql/statements/alter-master-key-transact-sql?view=sql-server-ver16) y [metadatos al trasladar una base](https://learn.microsoft.com/en-us/sql/relational-databases/databases/manage-metadata-when-making-a-database-available-on-another-server?view=sql-server-2017).

## Historial y compatibilidad

El Update no borra usuarios, propuestas o tablas ajenas al API. Los campos nuevos de propuestas históricas quedan NULL. No se reconstruyen responsables históricos sin evidencia ni se duplican Propuesta.Estado/Tipo_Orden. Se conservan Pendiente, Aceptado, Cancelado e Ingresado; Enviado/Firmado continúan como estados de presentación derivados de DocuSign.

ClienteService, seguimiento y descarga de documentos reutilizan el alcance central. La creación exige reglas completas y responsables elegibles. Un cliente visible por consulta global pero sin titular configurado sigue siendo consultable, aunque no se inventa un titular para crear su propuesta.

El portal Clientes usa DocuSign; el portal Representantes mantiene su integración Zapier y su responsable formal autenticado. No se incorporan ejecutores como firmantes ni se agregan campos a plantillas externas automáticamente. Se conserva la descarga del PDF bajo demanda, en memoria, con el sobre completed y las firmas completas. No se reintroducen columnas/worker de archivado.

DocuSign de tres titulares conserva Titular1/Titular2/Titular3. `DocuSign__JointThreeTemplateId` identifica la plantilla del ambiente. Los casos de uno/dos titulares mantienen sus plantillas; el caso de tres exige su configuración. RecipientId y FechaCambioEstadoUtc se conservan. No se cambian credenciales ni plantillas del proveedor como parte del SQL.

La administración autorizada está en `/Clientes/administracion` y `/api/Representantes/configuracion`. Permite grupos, miembros y alcance, gestores, títulos descriptivos, reglas, ausencias y auditoría. La política administrativa consulta EsAdmin y Activo en DATAWEB. Las revisiones y bloqueos de aplicación evitan guardar sobre configuración obsoleta. El API no ejecuta DDL al iniciar: el trabajo sigue siendo Database First y el SQL se ejecuta explícitamente.

## Mantenimiento y verificación

Los SQL de `tools/RepresentantesImport/Sql` son fuentes internas del generador y regresiones; no son pasos de instalación. Las decisiones previas quedaron reunidas en `docs/historico/Representantes decisiones anteriores.md` y no constituyen instrucciones vigentes.

Para cambiar el Excel, regenerar el Update mediante la herramienta interna y las resoluciones explícitas verificadas. El Update conserva una instantánea fechada, vinculada por huella a sus datos y destinos; no lee un Excel que cambió después de generarlo. Sus validaciones vivas contra OPERSAB evitan aplicar datos fuente que dejaron de coincidir. El archivo `resoluciones.confirmadas.json` no contiene cadenas de conexión ni contraseñas.

Las pruebas SQL crean y eliminan exclusivamente bases LocalDB temporales. Cubren base original sin estado/Token/DocuSign, base vacía, vista previa sin escrituras ni consumo de identidades, rollback de esquema y datos, repetición, conservación de contraseñas/historial/carteras, primer administrador explícito, Master, jerarquía y listas completas. Los resultados reales de ejecución se registran al finalizar la validación; las pruebas no demuestran un despliegue en IIS ni una firma con un proveedor real.
Validación del 11 de noviembre: **246 pruebas .NET/LocalDB aprobadas**, sin fallidas ni omitidas (`artifacts/representantes-validacion/carga-aclarada.trx`). Las cinco pruebas dirigidas de consolidación pasaron tras añadir el diagnóstico de identidad (`identidad-detallada.trx`). La regresión nueva comprueba que un correo cambiado bloquea sin dejar escrituras y que, después de conservarlo explícitamente y regenerar, las cuentas nuevas se crean sin duplicarse al repetir el lote.

El Update regenerado con la decisión sobre Lesly se ejecutó contra SvrBD011/DATAWEB exclusivamente con Aplicar=0 y ConservarCarterasFueraExcel=0 en memoria: se confirmaron 41 personas, nueve altas de UserRepresentante, cero correcciones de correo, 46 asignaciones Excel, ocho grupos, 82 perfiles, 164 reglas y Pastor en stand by. El inventario de tablas, la cantidad de usuarios e IDENT_CURRENT permanecieron intactos. **No se aplicó la carga ni se modificó el esquema compartido.** El parámetro de conservación del archivo sigue siendo revisable antes de ejecutarlo.

La revisión señaló un retorno de carro al final del nombre de Malca en sab_personal. Se informa como CONTROL_EN_NOMBRE_OPERSAB_REVISAR_FUENTE, se audita y se utiliza el mismo recorte de caracteres de borde que hace la aplicación; no se modifica OPERSAB ni se eliminan controles interiores silenciosamente. El lote integrado tiene además una huella SHA-256 de integridad: editar su JSON provoca rechazo; los parámetros iniciales de aplicación/destino/actor se pueden revisar sin tocar el lote.
