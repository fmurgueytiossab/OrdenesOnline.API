# Base de datos de OrdenesOnline.API

En esta carpeta están los scripts de creación y actualización de OrdenesOnline.API.

| Situación | Qué ejecutar |
| --- | --- |
| Copia de DATAWEB de Producción restaurada en Test | **Update OrdenesOnline.Api.sql** para completar el esquema del autor de cancelación y las tablas de auditoría de firma y acceso. |
| Base nueva vacía | **Create OrdenesOnline.Api.sql** para crear el esquema. Si se necesita la carga inicial histórica, usar [Aprovisionamiento integral DATAWEB.sql](../tools/RepresentantesImport/Sql/Legado/Aprovisionamiento%20integral%20DATAWEB.sql). |

El Update se ejecuta en SSMS sobre el esquema base existente. El aprovisionamiento histórico queda en el importador de representantes.

## Si se elimina y se crea nuevamente la base

Crear la base vacia y ejecutar el Create actualizado. Antes de cargar usuarios, restaurar/provisionar DATAWEB_KEY y DATAWEB_CERTIFICATE y su cadena de proteccion; las definiciones de procedimientos no crean claves criptograficas.

El aprovisionamiento inicial contiene las dos cuentas administrativas solicitadas. Fernando Murgueytio (`fmurgueytio@seminariosab.com.pe`) y Lorena Romero (`lromero@seminariosab.com.pe`) se incluyen separadamente del Excel, con los DNI verificados de sus cuentas actuales y `EsAdmin=1`.

El archivo entregado tiene `@ActorRepresentanteId=NULL` y el DNI de Fernando en `@DniPrimerAdministrador`. El actor se resuelve por identidad; los IDs 34 y 35 de la base anterior no se reutilizan. En una base nueva crea las cuentas con contrasenas iniciales aleatorias cifradas y utiliza el restablecimiento habitual para acceder. El script no muestra contrasenas ni envia mensajes. Si las cuentas ya existen y sus identidades coinciden, conserva IDs, nombres y contrasenas; un conflicto de DNI/correo o una cuenta inactiva detiene toda la carga.

Para la carga inicial, ejecutar el archivo de aprovisionamiento con `@Aplicar=0`. Tras revisar los resultados, repetir con `@Aplicar=1`.

## Actualizar una copia de DATAWEB restaurada en Test

1. Restaurar el respaldo y seleccionar `DATAWEB` de `SvrBD011` (`10.80.1.11`) en SSMS.
2. Ejecutar `Update OrdenesOnline.Api.sql` con `@Aplicar=0`. `REVISION_ESQUEMA` muestra los indicadores de la columna de autor de cancelación, su clave foránea y cada tabla de auditoría. `AL_DIA` indica que todos están presentes.
3. Si aparecen cambios pendientes, repetir con `@Aplicar=1`. `ESQUEMA_APLICADO` confirma que la misma transacción agregó los objetos faltantes. Se conservan los datos existentes.
4. Publicar las versiones compatibles de API y frontend una vez comprobado el esquema.

La revisión de DATAWEB en SvrBD011 confirmó que `dbo.Propuesta.CanceladoPorRepresentanteId` y su clave foránea ya existen. La copia revisada tiene pendientes `dbo.PropuestaDocuSignEvento` y `dbo.RepresentanteAccesoAuditoria`.

En el modo de carga inicial, la vista previa muestra identidades negativas para usuarios o grupos todavía inexistentes. Son identificadores temporales del plan.

## Auditoría de firma y acceso

El Update de Test crea las tablas de auditoría que falten. Las bases nuevas reciben las tablas con **Create OrdenesOnline.Api.sql**.

- `dbo.PropuestaDocuSignEvento` guarda cada transición con los estados anterior y nuevo, el origen y la fecha UTC. Los cambios por firmante incluyen `RecipientId` y su función. `PropuestaDocuSignId` permite llegar a la propuesta y al sobre. Los reintentos que conservan el estado no agregan filas.
- `dbo.RepresentanteAccesoAuditoria` guarda el ID de la cuenta cuando se identifica, el tipo de evento, el resultado y la fecha UTC. Guarda un fallo con ID nulo si el correo no corresponde a una cuenta. Registra la recuperación completada al confirmar el cambio de contraseña y el consumo del token en la misma transacción. La tabla excluye contraseñas, tokens y correos introducidos.

Los historiales se generan a partir de la publicación. Las propuestas y accesos anteriores se conservan tal como están.

## Correccion de reintentos de envio (16 de noviembre)

El esquema base incluye `Propuesta.SolicitudId`, `SolicitudHuella`, su check y el índice único por creador y solicitud. El ID del ejecutor identifica al responsable de operación. Estos cambios ya están incluidos en **Create OrdenesOnline.Api.sql** y en el aprovisionamiento histórico.

El navegador conserva en sessionStorage la identidad de cada envio no confirmado, separada por cuenta, y la reutiliza tras un error o recarga al enviar los mismos datos. La API devuelve la propuesta registrada y nunca vuelve a enviar su sobre por ese reintento. Reutilizar la identidad con otros datos devuelve 409. El indice SQL tambien protege solicitudes simultaneas. Las propuestas historicas conservan ambos campos NULL. Clientes antiguos que no envien `SolicitudId` mantienen compatibilidad, por lo que se deben desplegar juntos API y frontend actualizados.

Se elimina el corte de ocho segundos del formulario y se bloquea el doble clic mientras el POST esta pendiente. Un error de red/servidor no se presenta como prueba de que nada se guardo. La respuesta distingue propuesta guardada, envio para firma confirmado y reintento recuperado; un envio no confirmado requiere revisar Mis ordenes/DocuSign y no genera automaticamente otro sobre. Las ordenes nuevas intencionales pueden tener datos iguales y una nueva solicitud; no se deduplican por cliente, monto o intervalo de tiempo.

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

El alcance normal utiliza una sola fuente: miembros autorizados → RepresentanteGestor → clientes.gestor. Los miembros activos comparten la unión deduplicada de sus carteras para consultar clientes y crear propuestas. El seguimiento, la cancelación y el marcado Ingresado dependen de los roles guardados en cada propuesta. No hay flags adicionales por cuenta para estas acciones. Master agrega consulta global sin ampliar por sí solo el alcance operativo. Desactivar usuario/grupo/membresía revoca el alcance correspondiente. La API vuelve a comprobar el usuario activo y el alcance vigente; una selección enviada por el navegador no los concede.

Para crear una propuesta, incluso sobre la cartera propia, el preparador debe tener al menos una membresia activa en un grupo activo con todos sus ancestros habilitados. `EsAdmin` permite administrar la configuracion y no omite este requisito. Sin membresia habilitada, la cartera propia puede seguir consultandose pero no permite crear; el formulario lo comunica mediante toast y deshabilita Enviar orden. Ambos endpoints de creacion vuelven a validar el grupo antes de guardar. Pertenecer a Master cumple el requisito de membresia, pero no concede creacion global sobre las carteras de otras personas. Las nuevas cuentas administrativas de Fernando y Lorena requieren que se les asigne un grupo desde el modulo de grupos antes de enviar propuestas.

## Seguimiento de propuestas por creador y ejecutor

Mis órdenes muestra las propuestas del día en Lima desde su registro al creador, al gestor del cliente guardado en `TitularRepresentanteId` y al ejecutor asignado. La asignación concede acceso a esa propuesta, incluso sin cartera propia del cliente. La cartera compartida y el acceso global de Master se aplican a la consulta de clientes. Las propuestas antiguas sin IDs de creador ni responsables se vinculan al creador por su nombre y correo corporativo registrados.

Los tres roles pueden cancelar una propuesta pendiente, enviada, firmada o ingresada desde Mis órdenes. La API valida la cuenta y la asignación. Si el sobre sigue abierto en DocuSign, se anula antes de registrar la cancelación. El estado de firma, el usuario y la fecha del ingreso original se conservan. La columna Estado muestra quién realizó el ingreso cuando se conoce. El botón Cancelar orden se oculta al confirmarse la cancelación. El filtro ofrece Pendiente, Enviado, Firmado, Ingresado y Cancelado.

El creador ve `Esperando ingreso por Miguel` cuando está firmada y el ejecutor puede marcarla como ingresada. La columna Estado muestra `Ingresado por` para órdenes ingresadas y `Cancelado por` para órdenes canceladas desde Mis órdenes. El detalle conserva el historial del ingreso y su hora en Lima. Los nombres se consultan en `UserRepresentante` mediante los IDs guardados en la propuesta.

La cancelación desde Mis órdenes guarda `Propuesta.CanceladoPorRepresentanteId` junto con el cambio de estado. El esquema actualizado incluye la columna en Create y Update. Las cancelaciones anteriores y las automáticas de DocuSign quedan sin autor de Órdenes Online. En bases existentes, aplicar el esquema con Update antes de publicar la API que usa la columna.

El endpoint de ingreso verifica la cuenta activa y el ejecutor asignado. El UPDATE SQL vuelve a exigir ese ID, el estado Aceptado, el sobre vigente completed y el total exacto de firmas requeridas. El ingreso guarda IngresadoPorRepresentanteId y FechaIngresoUtc. Repetirlo o recibir dos solicitudes concurrentes no modifica nuevamente el actor ni la fecha. La pantalla actualiza la lista desde el servidor despues del exito; el refresco periodico existente actualiza las otras sesiones.

## Responsables, títulos y disponibilidad

| Excel | Regla independiente |
| --- | --- |
| Envio Orden RV | RV + ENVIO_ORDEN |
| Envio OPE RV | RV + ENVIO_OPERACION |
| Envio Orden RF | RF + ENVIO_ORDEN |
| Envio OPE RF | RF + ENVIO_OPERACION |

`=` significa el titular de la fila del Excel, aunque otro usuario prepare la propuesta. Se conserva por separado quién la creó, el titular de cartera, el responsable formal de orden y el ejecutor. Nombre_Operador y Correo_Corporativo guardan el responsable formal histórico; no se reemplazan por el usuario conectado.

Una lista como Aspillaga/Alcorta/Otegui/Lopez produce exactamente esas alternativas verificadas. Las cuatro reglas no son permisos obtenidos por pertenecer a una oficina. Asesor RV/RF y Operador RV/RF son títulos descriptivos: no filtran ni conceden opciones. Los responsables de orden y ejecucion configurados se muestran aunque esten ausentes o inactivos, con `Disponible=false` y `MotivoNoDisponible`; no se permite seleccionarlos ni guardarlos. Una ausencia vigente muestra su motivo (por ejemplo Descanso medico); las futuras y canceladas no bloquean. HabilitadoEjecutar se retira.

En Nueva orden, un unico responsable no disponible conserva su nombre visible y muestra el motivo debajo, con el campo deshabilitado. Las listas muestran las alternativas no disponibles deshabilitadas. Enviar orden permanece deshabilitado mientras no haya una seleccion valida de titular y ambos responsables disponibles; los demas datos del formulario siguen editables. Los avisos utilizan el servicio compartido `PortalFeedbackService` (MatSnackBar), sin un mensaje rojo en el panel. La API revalida la disponibilidad al confirmar.

Los motivos se presentan como `No disponible — Descanso medico` (o el motivo correspondiente). El servicio compartido muestra los errores durante diez segundos y las confirmaciones de exito durante seis, con la opcion Cerrar.

Los motivos iniciales de ausencia son Vacaciones, Descanso médico, Licencia y Otro. Se usan intervalos UTC [desde,hasta), con fin posterior al inicio y sin solapamientos. La disponibilidad, las reglas y los permisos se revalidan al confirmar; un cambio obliga a renovar la selección. Inmediata/Manual son referencias y no alteran firmas, prioridad, ejecución, Tipo_Orden ni estados.

## Base nueva y cifrado

El Create contiene quince tablas y cinco procedimientos, y requiere una base vacía de objetos del API. Crea el esquema vigente.

Para cargar una base nueva, usar después el archivo de aprovisionamiento con los parámetros del servidor y la base correspondientes. Permite iniciar con Fernando como actor por DNI y crea tanto a Fernando como a Lorena con `EsAdmin=1`. Estas dos cuentas son independientes del lote del Excel. Repetir la carga conserva sus contraseñas.

Las altas requieren DATAWEB_KEY y DATAWEB_CERTIFICATE correctamente provisionados. Para reutilizar contraseñas antiguas se deben restaurar las claves originales con su cadena de protección. Las cuentas nuevas reciben una clave aleatoria cifrada y utilizan el restablecimiento existente para habilitar el acceso.

## Simplificación de representantes

`EsAdmin` reemplaza a `EsAdministradorRepresentantes`, conservando su valor. `Activo` habilita la cuenta; `EsAdmin` permite administrar la configuración, sin ampliar la cartera. Se eliminan `PuedeCrearPropuestas` y `PuedeMarcarIngresado` de UserRepresentante y sus equivalentes de GrupoRepresentanteMiembro. Marcar Ingresado exige firma completa, estado valido y que la cuenta activa sea el ejecutor asignado.

Se retira `Propuesta.CorreoResponsableOperacion`, incluido el guardado desde la API. Tambien se retira Propuesta.NombreResponsableOperacion. Se conserva ResponsableOperacionRepresentanteId; el seguimiento obtiene el nombre vigente desde UserRepresentante y lo devuelve en su DTO sin guardar otra copia. Si el representante cambia de nombre, el seguimiento muestra el nombre actualizado. Su correo vigente se obtiene de UserRepresentante si se necesita. El Update sustituye el check de responsables anterior antes de eliminar la columna.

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

ClienteService y seguimiento reutilizan el alcance central. La creación exige reglas completas y responsables elegibles. Un cliente visible por consulta global pero sin titular configurado sigue siendo consultable, aunque no se inventa un titular para crear su propuesta.

El portal Clientes usa DocuSign y el portal Representantes mantiene su integración Zapier y su responsable formal autenticado. Los firmantes corresponden a los titulares. Se retiró la descarga del PDF del portal.

DocuSign de tres titulares conserva Titular1/Titular2/Titular3. `DocuSign__JointThreeTemplateId` identifica la plantilla del ambiente. Los casos de uno/dos titulares mantienen sus plantillas; el caso de tres exige su configuración. RecipientId y FechaCambioEstadoUtc se conservan. No se cambian credenciales ni plantillas del proveedor como parte del SQL.

El **Resumen de representantes** está en `/Clientes/administracion` y `/Representantes/administracion`: es exclusivamente de consulta, sin formularios de escritura ni botones Editar. Muestra usuarios, gestores, grupos, integrantes, reglas, perfiles, ausencias y auditoría. Cada pestaña tiene búsqueda y filtros apropiados (estado, persona, grupo, renta, acción o fechas), conserva sus criterios al cambiar de pestaña y permite limpiarlos. Las ocho pestañas comparten una tabla con numeración, paginación 5/10/20 sobre los resultados filtrados, encabezado fijo y desplazamiento independiente con el paginador fuera del listado. Los integrantes del panel derecho de Grupos usan el mismo componente y conservan la edición de membresías. La API de configuración mantiene su autorización mediante EsAdmin y Activo; las escrituras de los módulos especializados reutilizan su validación y auditoría. El API no ejecuta DDL al iniciar: el trabajo sigue siendo Database First y el SQL se ejecuta explícitamente.

## Módulos de ausencias

En ambos portales, el menú incluye **Mi disponibilidad** (`/Clientes/ausencias` o `/Representantes/ausencias`). Cada usuario activo consulta su historial, registra una ausencia solo por hoy o por un rango de fechas, elige un motivo activo y puede cancelar sus ausencias vigentes o futuras. Si empieza hoy, el inicio es la hora del registro en el servidor; si empieza un día futuro, comienza a medianoche de Lima de ese día. El último día elegido está incluido y el fin exclusivo corresponde al comienzo del día siguiente. Se persiste en UTC y la pantalla muestra la hora de Lima, incluyendo hora/minuto/segundo en Desde. No se permite registrar desde un día pasado, solapar períodos ni cancelar registros ajenos o finalizados.

Con EsAdmin=1, las ausencias se consultan dentro de **Resumen de representantes → ausencias**, con filtros por representante, estado y fechas y búsqueda por nombre, motivo o detalle. Los estados distinguen vigente, programada, finalizada y cancelada. El intervalo de días usa Lima y considera la fecha final inclusiva; una ausencia que termina al empezar el día no coincide con ese día. El módulo separado y su enlace se retiraron. Sus URL anteriores (`/Clientes/ausencias/registro` y `/Representantes/ausencias/registro`) redirigen a la pestaña de ausencias del resumen, conservando la protección administrativa. El endpoint administrativo de ausencias sigue disponible para compatibilidad; ocultar el enlace no es el control de acceso.

| Método | Ruta API | Acceso |
| --- | --- | --- |
| GET | `/api/Representantes/ausencias` | Administrador; filtros representanteId, desde, hasta y estado |
| GET | `/api/Representantes/ausencias/mias` | Usuario activo; solo sus registros y motivos disponibles |
| POST | `/api/Representantes/ausencias/mias` | Usuario activo; Revision, MotivoAusenciaId, Periodo HOY/FECHAS y fechas cuando corresponda |
| POST | `/api/Representantes/ausencias/mias/{id}/cancelar` | Propietario; requiere Revision vigente |

Registrar una ausencia no cambia UserRepresentante.Activo ni impide iniciar sesión. La ausencia vigente excluye al representante de las alternativas de ejecución RV/RF; al finalizar el intervalo vuelve a estar disponible automáticamente si la cuenta sigue activa. La cancelación conserva el registro y requiere confirmación en un modal. Las escrituras usan el bloqueo y la auditoría existentes, y la identidad se obtiene de la sesión. El motivo con Codigo=OTRO requiere Detalle de hasta 500 caracteres: se guarda en RepresentanteAusencia y se muestra en el historial propio y el registro administrativo. La confirmación de guardado se muestra mediante el toast existente.

Validación de los módulos: 257 pruebas generales de backend/LocalDB y 11 pruebas dirigidas de ausencias aprobadas (incluida la prueba adicional de identidad autenticada); 70 pruebas de frontend y compilación de producción aprobadas. Se verificaron aislamiento de registros propios, rechazo de otro RepresentanteId, EsAdmin vigente, fecha de Lima cuando UTC ya cambió de día, rangos inclusivos, solapamientos, cancelación, auditoría y exclusión/retorno del ejecutor al vencer la ausencia. No se hicieron escrituras en DATAWEB compartida ni despliegue IIS; para probar desde la aplicación hay que ejecutar/publicar las versiones actualizadas del API y WEB.

## Módulo administrativo de grupos

El menú **Grupos de representantes** está disponible exclusivamente para cuentas activas con EsAdmin=1, en `/Clientes/grupos` y `/Representantes/grupos`. Permite crear grupos y subgrupos, editar nombre/padre/estado, consultar integrantes directos, mostrar integrantes de subgrupos y buscar personas por nombre o correo. Cada fila identifica el grupo al que pertenece la persona. El administrador puede añadir, reactivar o desactivar membresías y configurar IncluyeDescendientes por persona.

| Método | Ruta API | Operación |
| --- | --- | --- |
| GET | `/api/Representantes/grupos` | Grupos, integrantes y representantes disponibles |
| POST | `/api/Representantes/grupos` | Crear grupo con Revision, Nombre, GrupoPadreId, Activo y consulta global opcional |
| PUT | `/api/Representantes/grupos/{id}` | Editar grupo con revisión vigente |
| PUT | `/api/Representantes/grupos/{id}/miembros/{representanteId}` | Guardar Activo e IncluyeDescendientes de la membresía |

Todos los endpoints exigen el permiso administrativo vigente, también validado en el servicio. Las escrituras reutilizan RepresentantesConfiguracionService, el bloqueo transaccional, la revisión y la auditoría existentes. Se rechazan nombres duplicados, padres inexistentes, ciclos y configuraciones obsoletas. La desactivación conserva registros e historial. Una edición que omite PuedeConsultarTodosClientes conserva el valor existente; Master sigue concediendo solo consulta global por sí mismo. La pantalla distingue una membresía inactiva, un usuario inactivo y un grupo bloqueado por su jerarquía.

Se reutilizan GrupoRepresentante y GrupoRepresentanteMiembro sin cambios de esquema. El mapeo EF de GrupoRepresentante desactiva OUTPUT directo para guardar correctamente con el trigger existente TR_GrupoRepresentante_SinCiclos; no se elimina ese trigger. Referencia técnica: [EF Core: tablas con triggers y OUTPUT](https://learn.microsoft.com/en-us/ef/core/providers/sql-server/misc#savechanges-triggers-and-the-output-clause).

## Gestión de representantes

Las cuentas activas con `EsAdmin=1` pueden consultar, crear, editar y dar de baja representantes desde `/Clientes/gestion-representantes` y `/Representantes/gestion-representantes`.

| Método | Ruta API | Operación |
| --- | --- | --- |
| GET | `/api/Representantes/administracion` | Listar cuentas activas e inactivas y obtener la revisión vigente |
| POST | `/api/Representantes/administracion` | Crear con `Revision`, `Nombre`, `CorreoCorporativo`, `Dni` y `CodigoTrabajador` opcional |
| POST / PUT | `/api/Representantes/administracion/{id}` | Editar los datos con la revisión vigente |
| POST | `/api/Representantes/administracion/{id}/baja` | Desactivar el acceso con la revisión vigente |
| POST | `/api/Representantes/administracion/{id}/reactivar` | Restablecer el acceso con la revisión vigente |

Las altas crean cuentas activas de representante. La contraseña inicial se cifra con `dbo.usp_EncryptText` y la persona configura su propia contraseña mediante «¿Olvidó su contraseña?». La baja desactiva el acceso y conserva la cuenta, sus asignaciones y referencias históricas. Al reactivar, la persona vuelve a iniciar sesión con sus credenciales. Los cambios se auditan en `RepresentanteConfiguracionAuditoria` y reutilizan el esquema existente de `UserRepresentante`.

## Módulo administrativo de reglas de responsables

El menú **Reglas de responsables** está disponible exclusivamente para cuentas activas con EsAdmin=1, en `/Clientes/reglas-responsables` y `/Representantes/reglas-responsables`. Permite consultar por titular, RF/RV y acción (ENVIO_ORDEN o ENVIO_OPERACION), buscar por titular/responsable/ID y consultar versiones anteriores. Limpiar filtros restablece todos los criterios, historial y página. Los valores de las opciones RF/RV se asignan explícitamente para que elegirlos desde el dropdown aplique el filtro.

Nueva regla abre un modal con selección de titular, renta y acción. Si ya hay una regla vigente para esa combinación, bloquea la creación y ofrece Editar esta regla. Editar regla abre un modal con un único titular/renta/acción mostrados como contexto fijo; no permite navegar a otra combinación. Solo se cambia la resolución, lista de responsables y estado. Guardar usa la clave original capturada de la fila, y conserva la validación de revisión del servidor. Las cuatro filas posibles de cada titular corresponden a RF-orden, RF-operación, RV-orden y RV-operación, no son duplicados. Los botones finales son Crear regla o Guardar cambios y los resultados se muestran con toast. La cabecera mantiene Nueva regla y no incluye Actualizar ni el antiguo Configurar regla.

El administrador puede cambiar TITULAR (=) a LISTA o viceversa y añadir/quitar personas mediante casillas de selección. TITULAR siempre significa el titular de la cartera, aunque otra persona prepare la propuesta. LISTA exige al menos un usuario activo, sin duplicados ni IDs inexistentes. Al cambiar a TITULAR se envía una lista vacía. Una ausencia vigente no elimina personas de la configuración: solo las excluye temporalmente de las opciones de ejecución, igual que en el resto de la aplicación. Los títulos de asesor/operador no filtran estas listas.

| Método | Ruta API | Operación |
| --- | --- | --- |
| GET | `/api/Representantes/reglas-responsables` | Reglas vigentes/históricas, opciones y representantes disponibles |
| POST / PUT | `/api/Representantes/reglas-responsables/{titularId}/{renta}/{accion}` | Guardar Revision, ModoResolucion, Opciones y Activo para esa combinación; el frontend usa POST para compatibilidad con IIS |

Se reutiliza la escritura de RepresentantesConfiguracionService con permisos vigentes, revisión, transacción, bloqueo exclusivo y auditoría. Cada cambio desactiva la versión vigente y genera un ReglaId nuevo con sus propias opciones. Las versiones y opciones antiguas se conservan para las propuestas que las referencian; no se reemplazan los responsables ni los IDs de propuestas anteriores. Los cambios de RF no afectan RV ni otra acción. Desactivar una regla deja la combinación sin regla vigente y bloquea las nuevas propuestas que la necesiten.

Si otro administrador cambia la configuración, guardar con una revisión anterior devuelve 409. Cerrar la edición descarta el formulario y vuelve a cargar las reglas vigentes antes de editar otra vez. Las versiones históricas se muestran como solo consulta. No se modificaron ReglaResponsable ni ReglaResponsableOpcion. La publicación de API y WEB se realiza por separado; no se desplegó en IIS ni se escribieron reglas en DATAWEB compartida durante la implementación.

La revisión del editor/creación pasó 112 pruebas frontend y 3 de reglas en LocalDB. Incluye creación de combinaciones faltantes, bloqueo de creación sobre una vigente con acceso a edición explícita, clave original fija al guardar, edición deshabilitada si la regla deja de estar vigente, limpieza de todos los filtros e interacción real con el dropdown RF/RV. Chromium con API ficticia confirmó ambos modales, las rutas de guardado de cada combinación, los filtros y el ajuste móvil. Se generó el build de Test y se sincronizó con `artifacts/publish/Test/wwwroot`. Esta revisión solo cambia la interfaz: reutiliza la API existente y no requiere SQL ni escrituras en DATAWEB compartida.

Validación del módulo: 264 pruebas backend/LocalDB y 88 pruebas de frontend aprobadas. Las nuevas pruebas verifican LISTA → TITULAR → LISTA, incorporación y retirada de opciones, independencia RF/RV y acción, rechazo de listas vacías/duplicadas/usuarios inactivos, revisión obsoleta, EsAdmin vigente y ausencias temporales. Una propuesta persistida conserva el ReglaId y ejecutor originales después de las ediciones.

## Controles y actualización del detalle de ausencias

Los módulos reutilizan los selectores, checkboxes, calendarios y botones Angular Material utilizados por Nueva orden y Mis órdenes. Las ediciones de reglas, grupos y membresías y la confirmación de cancelar una ausencia se abren en el modal compartido con foco atrapado, cierre por Escape y retorno de foco. Se unificaron los hover de tablas y botones y el listado de grupos tiene scroll independiente. El sidebar presenta Nueva orden y Mis órdenes antes de los módulos nuevos.

El esquema base incluye `RepresentanteAusencia.Detalle nvarchar(500) NULL`. En una instalación anterior a ese cambio, se puede agregar con la siguiente instrucción:

```sql
USE [DATAWEB];
IF COL_LENGTH('dbo.RepresentanteAusencia', 'Detalle') IS NULL
    ALTER TABLE dbo.RepresentanteAusencia ADD Detalle nvarchar(500) NULL;
```

La columna es nullable para conservar ausencias históricas sin explicación. Las ausencias nuevas con motivo OTRO requieren texto tanto en el frontend como en la API. Los demás motivos no guardan detalle. No se modificó DATAWEB compartida durante esta entrega.

Verificación de esta revisión: 265 pruebas backend/LocalDB y 93 pruebas frontend aprobadas, incluyendo modales, componentes Material, toast, calendarios, motivo Otro, resumen sin escrituras y orden del sidebar. La compilación de producción pasó. Se revisó la compilación real en Chromium con API ficticia aislada: dropdown sobre modal, conservación de membresía activa, scroll de grupos, resumen de consulta y ajuste del modal a 390 px de ancho. Las capturas de prueba están en artifacts/ui-preview; son datos sintéticos y no prueban un despliegue en IIS.

## Ajustes de presentación y HTTP 405 en IIS (11/11/2026)

Se retiraron los botones Actualizar de los encabezados de los módulos nuevos y los tres accesos duplicados del resumen. Las reglas muestran «El mismo titular» sin el símbolo del Excel. Se separó el selector de resolución de la selección de responsables. Motivo ocupa 300 px en escritorio y se adapta al móvil; la confirmación de cancelación tiene un ancho máximo de 480 px, está centrada en ambos ejes y separa sus botones. El resumen sigue siendo de consulta y presenta usuarios con filas numeradas, tamaños de página 5/10/20 y navegación fuera del área de scroll, tomando como referencia la tabla reutilizable de WebBase.

La revisión posterior muestra las listas de varios responsables en un desplegable de consulta y los nombres únicos directamente, tanto en Reglas como en el resumen. El selector de resolución mide 320 px como máximo según el espacio disponible. Cancelar edición queda a la izquierda y Guardar nueva versión a la derecha. Añadir integrante se separa 24 px de la tabla y queda a la derecha. Los guardados de grupos/reglas/membresías y los errores de Mi disponibilidad usan toast. El registro de ausencias queda integrado en el resumen según se describe arriba. Las redirecciones antiguas son absolutas para conservar `?tab=ausencias` en ambos portales.

Esta revisión de frontend pasó 99 pruebas, incluida la navegación autenticada desde ambas URL anteriores, filtros de cada pestaña, paginación sobre resultados y límites diarios de ausencias en Lima. El build de Test pasó. Chromium con API ficticia confirmó los desplegables, posiciones, toast, filtros, redirección y ajuste a móvil de 390 px. El dist de Test y `artifacts/publish/Test/wwwroot` contienen los mismos archivos actualizados. No se modificó DATAWEB ni se desplegó el sitio remoto en esta revisión.

El host de pruebas respondió a una solicitud PUT sin credenciales con HTTP 405, página HTML de Microsoft-IIS/10.0 y `Allow: GET, HEAD, OPTIONS, TRACE`. El preflight CORS sí permitió PUT. El controlador local declara PUT para grupos y membresías; la respuesta observada procede de IIS, no es un rechazo de EsAdmin. Esto es compatible con una interferencia de WebDAV, aunque el módulo concreto no puede confirmarse sin la configuración o traza del servidor.

El detalle obtenido posteriormente desde el servidor confirmó **500.19 / 0x80070021**, en `C:\inetpub\OrdenesTest\web.config`, línea `<modules>`, porque esa sección está bloqueada en el nivel superior. La exclusión de WebDAV añadida al web.config causaba ese fallo y se retiró por completo. La configuración vuelve al handler normal ASP.NET Core, sin sobrescribir módulos o WebDAV del servidor.

Para resolver también el 405 sin desbloquear IIS, el frontend guarda grupos, membresías y reglas mediante POST. La API admite POST en las mismas rutas de guardado y conserva PUT para compatibilidad. Ambos verbos usan exactamente el mismo método, política AdministrarRepresentantes, revisión, validaciones y auditoría. No se agregó reintento automático ni se cambió la membresía real de Cecilia.

Se regeneran el API de Test en `artifacts/publish/Test` (con `ASPNETCORE_ENVIRONMENT=Test`) y el frontend mediante `npm run build -- --configuration test`, en `dist/OrdenesOnline-Web/browser`. El frontend actualizado se copia también a `artifacts/publish/Test/wwwroot` y se verifica que su bundle coincide y apunta exclusivamente al API de pruebas. Para esta entrega basta copiar el contenido completo de `artifacts/publish/Test` al sitio `C:\inetpub\OrdenesTest`, incluyendo **el web.config corregido del API y wwwroot**, reemplazando el archivo defectuoso del servidor. No copiar los archivos Angular encima del web.config del API. En publicaciones futuras, actualizar wwwroot con el build de test después de publicar el backend. Este cambio no requiere SQL ni desbloquear secciones de IIS. Después de publicar, comprobar acceso al sitio y edición de membresías; una compilación local no confirma la recuperación del sitio remoto.

Referencias: [Microsoft: resolver HTTP 405 en IIS](https://learn.microsoft.com/en-us/troubleshoot/iis/http-error-405-website) y [500.19 / 0x80070021 por secciones bloqueadas](https://learn.microsoft.com/es-es/troubleshoot/developer/webapps/iis/site-behavior-performance/http-error-500-19-webpage).

Verificación local de la corrección de IIS: 94 pruebas frontend y 9 pruebas de rutas administrativas/grupos/reglas (incluyendo LocalDB) aprobadas; compilación frontend de test y publicación API de Test aprobadas. Se confirmó que el web.config publicado no incluye modules ni exclusiones de WebDAV. La revisión visual anterior en Chromium con datos ficticios confirmó 28 px de separación entre resolución y responsables, Motivo de 300 px, cancelación de 480 px centrada en escritorio y móvil (390 px), 20 px entre botones y tabla de usuarios paginada. Estas comprobaciones no sustituyen la prueba posterior a publicar en IIS.

## Mantenimiento y verificación

Revisión del 16/11/2026: en Clientes/ordenes, por la última indicación, Responsables de la propuesta se presenta al final de los datos de la orden, justo antes de Monto estimado. Las reglas se consultan al elegir cliente e instrumento, cuando ya se puede resolver la cartera y la renta. Si solo hay un titular, responsable formal o ejecutor, se selecciona automáticamente y se presenta en un input readonly legible, sin dropdown ni apariencia deshabilitada. Solo los roles con varias opciones presentan selector. Para propuestas, `valores.tival` clasifica exclusivamente 1/2 como RV y 8/9 como RF; otros tipos requieren una definición explícita y devuelven un error de validación. El catálogo `GET /api/Valor` aplica el mismo conjunto de cuatro tival en SQL y sigue excluyendo estado 9. Repetir el evento del mismo instrumento no borra la elección del ejecutor. La modalidad referencial muestra Inmediata por defecto y permite Manual; limpiar el formulario o completar un envío restablece Inmediata. No dispara una ejecución automática.

La revisión pasó 101 pruebas frontend y 24 pruebas dirigidas del backend (incluyendo persistencia en LocalDB, hora actual, fecha de Lima cuando UTC ya cambió de día, períodos futuros, solapamientos y responsables). El API y el frontend de Test se regeneran en sus rutas habituales, sincronizando el dist con `artifacts/publish/Test/wwwroot`. Chromium con API ficticia confirmó la selección real en ambos autocompletados, consulta RF/RV, selección del ejecutor, ambas modalidades, orden del panel antes de Enviar y presentación de la hora en Lima en escritorio/móvil. El cambio no requiere DDL ni altera registros históricos. Para recibir el nuevo comportamiento se deben publicar tanto el API como el frontend. No se desplegó IIS ni se escribieron datos de la base compartida.

La revisión posterior de tablas/clasificación pasó 104 pruebas frontend y 11 dirigidas del backend, incluyendo consultas reales del repositorio OPERSAB sobre LocalDB para los cuatro tival confirmados y el rechazo de instrumentos inactivos, ambiguos o sin clasificación. Chromium con API ficticia comprobó paginación en las ocho pestañas, 5/10/20 filas, scroll con encabezado fijo, edición de integrantes después de cambiar de página y ajuste a 390 px. El API y el build de Test se regeneraron; esta revisión tampoco requiere SQL ni modificaciones de datos compartidos.

La revisión de campos readonly/catálogo pasó 106 pruebas frontend y 11 dirigidas del backend. La prueba SQL del repositorio verifica tanto la clasificación como el catálogo: solo aparecen tipos 1/2/8/9 activos. Chromium con API ficticia comprobó los tres responsables únicos legibles y readonly, listas con varios ejecutores, selección entre varios titulares, ubicación inmediatamente anterior al monto estimado y ajuste móvil. El API y frontend de Test se regeneraron y se sincronizó el frontend en `artifacts/publish/Test/wwwroot`. No se requiere SQL ni se escribió en DATAWEB/OPERSAB compartidas.

Los SQL de `tools/RepresentantesImport/Sql` son fuentes internas del generador y regresiones; no son pasos de instalación. Las decisiones previas quedaron reunidas en `docs/historico/Representantes decisiones anteriores.md` y no constituyen instrucciones vigentes.

Para cambiar el Excel, regenerar el Update mediante la herramienta interna y las resoluciones explícitas verificadas. El Update conserva una instantánea fechada, vinculada por huella a sus datos y destinos; no lee un Excel que cambió después de generarlo. Sus validaciones vivas contra OPERSAB evitan aplicar datos fuente que dejaron de coincidir. El archivo `resoluciones.confirmadas.json` no contiene cadenas de conexión ni contraseñas.

Las pruebas SQL crean y eliminan exclusivamente bases LocalDB temporales. Cubren base original sin estado/Token/DocuSign, base vacía, vista previa sin escrituras ni consumo de identidades, rollback de esquema y datos, repetición, conservación de contraseñas/historial/carteras, primer administrador explícito, Master, jerarquía y listas completas. Los resultados reales de ejecución se registran al finalizar la validación; las pruebas no demuestran un despliegue en IIS ni una firma con un proveedor real.
Validación del 11 de noviembre: **246 pruebas .NET/LocalDB aprobadas**, sin fallidas ni omitidas (`artifacts/representantes-validacion/carga-aclarada.trx`). Las cinco pruebas dirigidas de consolidación pasaron tras añadir el diagnóstico de identidad (`identidad-detallada.trx`). La regresión nueva comprueba que un correo cambiado bloquea sin dejar escrituras y que, después de conservarlo explícitamente y regenerar, las cuentas nuevas se crean sin duplicarse al repetir el lote.

El Update regenerado con la decisión sobre Lesly se ejecutó contra SvrBD011/DATAWEB exclusivamente con Aplicar=0 y ConservarCarterasFueraExcel=0 en memoria: se confirmaron 41 personas, nueve altas de UserRepresentante, cero correcciones de correo, 46 asignaciones Excel, ocho grupos, 82 perfiles, 164 reglas y Pastor en stand by. El inventario de tablas, la cantidad de usuarios e IDENT_CURRENT permanecieron intactos. **No se aplicó la carga ni se modificó el esquema compartido.** El parámetro de conservación del archivo sigue siendo revisable antes de ejecutarlo.

La revisión señaló un retorno de carro al final del nombre de Malca en sab_personal. Se informa como CONTROL_EN_NOMBRE_OPERSAB_REVISAR_FUENTE, se audita y se utiliza el mismo recorte de caracteres de borde que hace la aplicación; no se modifica OPERSAB ni se eliminan controles interiores silenciosamente. El lote integrado tiene además una huella SHA-256 de integridad: editar su JSON provoca rechazo; los parámetros iniciales de aplicación/destino/actor se pueden revisar sin tocar el lote.
