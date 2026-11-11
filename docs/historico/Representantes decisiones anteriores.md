# Historial anterior a la consolidacion SQL

Documento historico. Sus comandos y estados de avance fueron sustituidos por Database/README.md y Database/Update OrdenesOnline.Api.sql. No es una guia de instalacion vigente.

---

## Archivo anterior: Implementacion representantes 20261109.md

# Implementación de representantes, gestores, grupos y responsables

Fecha inicial: 9 de noviembre de 2026. Actualización de Master y jerarquía: 10 de noviembre. Repositorios: OrdenesOnline.API y OrdenesOnline.WEB. Detalle vigente en `Master oficinas y reglas 20261110.md`.

El código, los scripts y las pantallas están implementados. La activación en un ambiente compartido y la carga del Excel no se han realizado. Las escrituras de validación se limitaron a bases LocalDB temporales con datos ficticios. No hubo despliegues ni envíos reales a DocuSign, Zapier o correo.

## 1. Evidencia y alcance

Se inspeccionaron las conexiones configuradas y se consultaron únicamente metadatos, catálogos y datos de conciliación de DATAWEB/OPERSAB. Estas lecturas no demuestran que la conexión compartida sea una base externa de pruebas. No se ejecutó allí ninguno de los scripts de modificación.

Se comprobaron los siguientes tipos reales:

| Objeto | Evidencia utilizada |
| --- | --- |
| DATAWEB.UserRepresentante | RepresentanteId int, Nombre/Correo_Corporativo varchar(100), Dni varchar(8), Password varbinary(max) |
| DATAWEB.CodeRepresentante | PK compuesta RepresentanteId + Cosabcli char(6); relación 1:N conservada |
| DATAWEB.Propuesta | Nombre_Operador y Correo_Corporativo varchar(100), Cosabcli varchar(6), Tipo_Orden varchar(10), estado varchar(20) nullable |
| DATAWEB.Token | Identidad UserId y hash de token; no contiene la auditoría de todas las propuestas |
| OPERSAB.clientes | cosabcli varchar(6), gestor varchar(6), tidocide char(2), nudocide varchar(15) |
| OPERSAB.gestor | gestor varchar(6), nombre varchar(50), estado char(1); catálogo maestro, sin inferir asignaciones personales desde codper |
| OPERSAB.sab_personal | codper varchar(4), apepat/apemat/nombre varchar(30), nudocide varchar(15), email varchar(100) |
| OPERSAB.valores | tival varchar(2), mnemo y estado; la renta se resuelve en el servidor |

Existen DATAWEB.Gestor y OPERSAB.sab_operadores_default. Ninguna resuelve la combinación titular + renta + acción requerida por este módulo: Gestor no es la asociación UserRepresentante–gestor y sab_operadores_default contiene valores globales por compañía/operador/clase de renta. No se alteran ni se usan como reemplazo silencioso de una regla faltante.

La búsqueda de consumidores incluyó entidades, contexto, repositorios, servicios, controladores, DTO, scripts, pruebas y el frontend. CodeRepresentante continúa usándose para el DTO del representante, el alcance anterior durante la transición y los scripts/pruebas existentes.

## 2. Scripts y equivalencia de esquemas

| Archivo | Uso |
| --- | --- |
| `Database/Update 20261109 Representantes.sql` | Actualización incremental, transaccional y repetible de una DATAWEB existente |
| `Database/Create OrdenesOnline.Api.sql` | Instalación en una base vacía; integra la misma extensión SQL dentro de su transacción |
| `Database/Prepare RepresentanteGestor desde CodeRepresentante.sql` | Vista previa y carga controlada de las asignaciones que se resolvían con el mecanismo anterior |
| `Database/Provisionar administrador representantes.sql` | Vista previa y provisión explícita/auditada del primer administrador; no se llama desde el API |
| `Database/Seed OrdenesOnline.Api.sql` | Dataset anterior, conservado; no contiene las 42 personas ni los ejemplos ficticios del requerimiento |

El UPDATE no elimina tablas, no cambia contraseñas, no rellena identidades de propuestas históricas y no modifica CodeRepresentante. Detecta duplicados de DNI/correo antes de incorporar sus restricciones de unicidad y aborta la transacción si los encuentra. No fusiona personas ni corrige valores de origen.

El CREATE rechaza objetos existentes. Su extensión y el UPDATE se comparan en pruebas por columnas, tipos, nulabilidad, defaults, checks, índices y relaciones. El UPDATE repetido no duplica catálogos. El script de preparación también se prueba en vista previa y dos aplicaciones consecutivas.

### Tablas nuevas

Todas las FK de esta lista son internas a DATAWEB. Los códigos externos se verifican por consulta a OPERSAB, sin FK entre bases.

| Tabla | Columnas principales y relaciones |
| --- | --- |
| RepresentanteGestor | PK(RepresentanteId int, CodigoGestor varchar(6)); Activo bit; FK a UserRepresentante; índice por CodigoGestor/Activo |
| GrupoRepresentante | GrupoId int identity PK; Nombre nvarchar(100); GrupoPadreId int nullable FK a sí misma; Activo y PuedeConsultarTodosClientes bit; índice de padre/activo; check de autorreferencia y trigger contra ciclos |
| GrupoRepresentanteMiembro | PK(GrupoId int, RepresentanteId int); ambas FK; IncluyeDescendientes, PuedeCrearPropuesta, PuedeMarcarIngresado y Activo bit; índice representante/activo |
| RepresentantePerfilRenta | PK(RepresentanteId int, TipoRenta char(2)); EsAsesor/EsOperador bit descriptivos; HabilitadoEjecutar bit nullable como restricción explícita; check RV/RF |
| ReglaResponsable | ReglaId int identity PK; TitularRepresentanteId FK; TipoRenta char(2); Accion varchar(20); ModoResolucion varchar(7); Activo bit; índice único filtrado de regla activa por titular/renta/acción |
| ReglaResponsableOpcion | PK(ReglaId int, ResponsableRepresentanteId int); FK a regla y usuario; alternativas sin duplicados |
| MotivoAusencia | MotivoAusenciaId int identity PK; Codigo varchar(20) único; Nombre nvarchar(80); Activo bit; cuatro motivos iniciales |
| RepresentanteAusencia | AusenciaId int identity PK; FK representante/motivo; DesdeUtc/HastaUtc datetime2(3); Cancelada bit; check de intervalo e índice para disponibilidad |
| RepresentanteConfiguracionAuditoria | AuditoriaId bigint identity PK; ActorRepresentanteId FK; Entidad varchar(40), Clave varchar(80), AntesJson/DespuesJson nvarchar(max), FechaUtc datetime2(3) |

Las tablas de asignación, grupos, membresías, perfil, reglas y ausencia incluyen ModificadoPorId int FK, FechaModificacionUtc datetime2(3) y VersionFila rowversion. Las opciones son parte de versiones de regla que no se sobrescriben. Los motivos iniciales son Vacaciones, Descanso médico, Licencia y Otro.

La novena tabla guarda cambios administrativos, no eventos ni estados paralelos de Propuesta. Se agregó porque no se encontró auditoría equivalente en los consumidores del API ni en los objetos de auditoría/historial inspeccionados. No almacena Password, JWT ni secretos de conexión. La importación registra también ORIGINAL_LOGIN() como identidad técnica del proceso SQL.

### Tablas existentes

**UserRepresentante:** se agregan CodigoTrabajador varchar(4) nullable, Activo bit default 1, EsAdministradorRepresentantes bit default 0, PuedeCrearPropuestas/PuedeMarcarIngresado bit default 1, EsExterno bit default 0 y VersionFila rowversion. Se agregan índices únicos de DNI, correo y código de personal no nulo. No se agrega Cosabcli ni se cambian contraseñas.

Los permisos de los usuarios actuales conservan su valor habilitado para su cartera propia. Las nuevas membresías tienen permisos operativos deshabilitados por defecto: compartir consulta no habilita acciones.

El nombre aprobado es CodigoTrabajador y corresponde a sab_personal.codper (CODRESP del Excel), no a Cosabcli. Si ya se aplicó la versión anterior del esquema, el UPDATE renombra la columna conservando sus valores y reconstruye su índice con el nombre nuevo. Si ambas columnas existen, detiene la operación para evitar escoger o fusionar datos silenciosamente.

Este renombre se verificó con compilación y 12 pruebas de instalación, persistencia e importación en LocalDB. Se comprobó la conservación del valor previo, la ejecución repetida y el rechazo de esquemas con ambos nombres. No se ejecutó sobre una base compartida.

**Propuesta:** se agregan doce columnas inicialmente nullable:

- CreadoPorRepresentanteId, TitularRepresentanteId, ResponsableOrdenRepresentanteId y ResponsableOperacionRepresentanteId, int con FK.
- ReglaOrdenId y ReglaOperacionId, int con FK a las versiones aplicadas.
- TipoRenta char(2) y ModalidadReferencia varchar(9), con checks de valores.
- NombreResponsableOperacion nvarchar(100) y CorreoResponsableOperacion varchar(100), copias históricas de ejecución.
- IngresadoPorRepresentanteId int FK y FechaIngresoUtc datetime2(3), para atribuir la acción real de marcar ingresado.

Un check impide persistir parcialmente el conjunto de nuevos responsables. Los registros anteriores mantienen sus campos nuevos en NULL. Nombre_Operador y Correo_Corporativo existentes son las copias históricas del responsable formal de orden. No se agregan copias redundantes de esos dos campos, aprobadores, EstadoPreparacion ni PENDIENTE_AUTORIZACION.

El modelo Estado se hizo nullable para coincidir con la columna existente. Un histórico sin estado puede leerse y mostrarse como desconocido sin modificar el valor guardado.

**CodeRepresentante y Token:** no cambian de estructura ni de significado. Se conservan sus datos y consumidores. Token.UserId no se reemplaza por la identidad del responsable formal; CreadoPorRepresentanteId conserva al precreador incluso en propuestas DocuSign que no usan tokens de revisión.

## 3. Carteras y permisos

La activación se controla con `Representantes:UsarGestoresExplicitos`, cuyo valor inicial es false para permitir preparar y verificar los datos antes de cambiar el alcance.

- **false:** se conserva la cadena CodeRepresentante.Cosabcli → clientes.gestor → clientes activos. Se respetan también cuenta activa y permisos operativos del usuario.
- **true:** se usa exclusivamente RepresentanteGestor como fuente de asignaciones. No hay fallback por usuario a CodeRepresentante ni unión oculta de ambas fuentes.

El alcance nuevo toma los representantes consultables del grupo, obtiene sus gestores propios y consulta clientes de OPERSAB con esos códigos y estado distinto de 9. Se eliminan repeticiones de gestores/clientes. No se copian clientes a DATAWEB ni se cambia clientes.gestor.

Los miembros comparten carteras propias. Un miembro que pertenece a dos grupos no transmite a uno de ellos los accesos recibidos del otro. Un supervisor puede incluir todos los descendientes activos de su grupo; no hereda padres ni ramas laterales. Al desactivar un grupo se deshabilita su rama para compartir, conservando la cartera propia de cada usuario activo.

Desde el 10 de noviembre, la membresía directa en un grupo con PuedeConsultarTodosClientes=1 permite consultar también todos los clientes activos, incluso sin gestor ni titular DATAWEB. Esta regla está prevista para Master con Sonia y Cecilia, sin concederles automáticamente acciones sobre otras carteras. Los filtros de estado/búsqueda y bloqueos siguen vigentes. Ver el documento de Master para el esquema incremental y la configuración específica.

La consulta, la creación y el marcado de ingreso tienen conjuntos autorizados separados. Para crear en una cartera compartida se requiere el permiso del usuario y el permiso explícito de la membresía que concede ese alcance. La misma separación se aplica al marcado de ingreso. El seguimiento solo ofrece el botón cuando hay permiso y firmas completas; la API comprueba nuevamente ambas condiciones.

## 4. Identidades, reglas y disponibilidad

Ejemplo ficticio, sin carga en scripts:

| Campo de Propuesta | Valor |
| --- | --- |
| CreadoPorRepresentanteId | Fernando |
| TitularRepresentanteId | Jorge, dueño de la cartera |
| ResponsableOrdenRepresentanteId | Manuel, autorizado por la regla de Jorge |
| Nombre_Operador / Correo_Corporativo | Nombre y correo corporativo de Manuel al registrar |
| ResponsableOperacionRepresentanteId | Sofía |
| NombreResponsableOperacion / CorreoResponsableOperacion | Datos de Sofía al registrar |
| ModalidadReferencia | Inmediata o Manual |
| Estado | Pendiente al crear; sigue el flujo existente |

La sesión sigue siendo la de Fernando. Manuel no recibe una aprobación especial ni debe iniciar sesión para aceptar cada propuesta. La regla autoriza la selección formal; no atribuye a Manuel la acción técnica realizada por Fernando.

La regla se resuelve por titular + RV/RF + ENVIO_ORDEN/ENVIO_OPERACION. TITULAR representa el signo `=` y LISTA contiene relaciones por identificador. Una opción se puede autoseleccionar; varias exigen selección explícita. Ante varios titulares de la cartera, también se exige elegir uno autorizado.

La renta se obtiene de valores.tival. Se verificaron las definiciones de sp_web_GetTenenciaRFxCliente y sp_web_GetTenenciaRVxCliente y el catálogo tabgen.TIVAL:

- RF: 7, 8, 9 y Q.
- RV: tipos observados 1, 2, E y M, incluidos por la consulta RV existente.
- 5, 6 y cualquier tipo desconocido: error explícito; no se les inventa clasificación en este flujo.

Para ejecución se excluyen cuentas inactivas, ausencias vigentes y perfiles con HabilitadoEjecutar=false. EsAsesor/EsOperador no conceden ni deniegan permisos por sí solos. Un perfil sin restricción adicional no sustituye una regla: la persona sigue necesitando estar incluida en ella.

Las ausencias usan intervalos [DesdeUtc,HastaUtc), se muestran en Lima y no requieren registrar cada día como disponible. No se permiten solapamientos; una corrección se hace cancelando el intervalo anterior y registrando uno nuevo. Se conserva el historial y no se reasignan propuestas existentes automáticamente.

La consulta de responsables devuelve una revisión vinculada al usuario, cliente, instrumento, reglas y elegibilidad. Al confirmar, se vuelve a resolver dentro de una transacción serializable. Un bloqueo compartido de aplicación protege la comprobación y persistencia; las modificaciones administrativas y la importación toman el mismo bloqueo en modo exclusivo. Un cambio de regla/permiso/ausencia provoca conflicto y exige actualizar la selección, sin enviar una propuesta con datos obsoletos.

La confirmación también mantiene una transacción de solo lectura serializable en OPERSAB durante la validación y persistencia en DATAWEB, para que no cambien en medio la asignación del cliente o la clasificación consultada. Se libera antes del envío externo. No es una escritura en OPERSAB ni una transacción distribuida de modificación de dos bases.

Inmediata/Manual se guardan como referencia; no modifican Tipo_Orden, firmas, prioridades o estados. Asignar un ejecutor tampoco le concede una cartera o un permiso de marcado de ingreso automáticamente.

## 5. Compatibilidad de integraciones y estados

Se mantienen Pendiente, Aceptado, Cancelado e Ingresado en Propuesta. Enviado y Firmado siguen siendo estados de presentación derivados del sobre y las firmas, no nuevos estados por cambiar de responsable. Se conservaron las condiciones atómicas de firmas completas para ingreso y las protecciones frente a webhooks repetidos.

PropuestaClienteService persiste el responsable formal seleccionado antes del envío para firma. DocuSignClient ya obtiene NombreRepresentante de NombreOperador, por lo que recibe el nombre histórico correcto. No se cambian roles, destinatarios ni plantillas de uno/dos/tres titulares. El ejecutor no se agrega como firmante.

El portal Representantes conserva su flujo actual y Zapier: el usuario autenticado sigue siendo su responsable formal. Allí solo se incorpora trazabilidad del creador y se respeta el permiso explícito de creación. No se agrega una selección nueva a ese portal. Los campos que Zapier recibe siguen siendo coherentes entre nombre, correo y DNI del mismo responsable. El flujo de Clientes continúa utilizando DocuSign.

No se agregan automáticamente nuevas etiquetas a plantillas externas. La modalidad y el ejecutor se consultan en seguimiento, sin convertirlos en nuevos procesos de emisión.

## 6. Servicios, endpoints y Angular

Componentes nuevos:

- Domain: ocho entidades de configuración, auditoría, DTO, CarteraPolicy y contratos de repositorios/servicio.
- Infrastructure: AppDbContext.Representantes, RepresentantesConfiguracionRepository y OpersabRepresentantesRepository.
- Application: RepresentantesConfiguracionService, que contiene validación administrativa y resolución/persistencia de responsables.
- API: RepresentantesConfiguracionController y política AdministrarRepresentantes con comprobación de permisos actuales en DATAWEB. Un rol enviado por el navegador no concede administración.

Componentes existentes ajustados: AppDbContext, Representante/Propuesta, RepresentanteDTO y DTO de propuesta/seguimiento, RepresentanteRepository, RepresentanteClientScopeRepository, PropuestaSeguimientoRepository, PropuestaClienteService, PropuestaService, PropuestaSeguimientoService, PropuestaController y Program. ClienteService.Search y DocuSignDocumentoService reutilizan el alcance central ampliado sin duplicar consultas de autorización.

Base de las nuevas rutas: `/api/Representantes/configuracion`.

| Método/ruta | Uso y autorización |
| --- | --- |
| GET sesion | Usuario autenticado: activación y permiso administrativo |
| GET cartera | Usuario autenticado: su alcance autorizado de consulta/acciones |
| GET responsables?cosabcli=...&instrumento=... | Usuario autenticado; valida cartera y devuelve titulares/opciones elegibles |
| GET raíz | Solo administrador: configuración sin contraseñas |
| GET gestores | Solo administrador: catálogo OPERSAB activo |
| GET disponibilidad | Solo administrador: cuenta activa y ausencias a la hora de consulta; la elegibilidad por regla/renta se obtiene en responsables |
| GET auditoria | Solo administrador: últimos 200 cambios |
| POST cambios | Solo administrador; tipo gestor/grupo/miembro/perfil/regla/ausencia/usuario; revisión obligatoria |

Los endpoints existentes POST PropuestaCliente, GET PropuestaCliente/seguimiento, POST PropuestaCliente/{id}/ingresado y descarga de documentos conservan rutas y validan el alcance que corresponde. POST Propuesta mantiene su comportamiento de portal y rechaza usuarios sin permiso de creación.

Frontend en `C:\Users\Fernando\Documents\OrdenesOnline.WEB`:

- Clientes/ordenes: panel de titular, renta, responsable formal, ejecutor y modalidad; consulta al elegir cliente/instrumento y descarta respuestas/selecciones obsoletas.
- OrderForm: emite cambios de instrumento; el formulario del otro portal conserva sus campos y funcionamiento.
- Clientes/seguimiento: detalle de responsable formal, ejecución, modalidad y renta; históricos faltantes se muestran como no informados.
- Clientes/administracion: pestañas de gestores, grupos, integrantes/permisos, reglas, perfiles, ausencias, usuarios y auditoría. Guarda con revisión y muestra errores del servidor.
- Layout: enlace administrativo solo para usuarios autorizados; la ruta tiene guard y la API mantiene la autorización independiente.

## 7. Conciliación e importación

Herramienta: `tools/RepresentantesImport/RepresentantesImport.csproj`.

La ejecución normal solo consulta y genera `Conciliacion representantes.json`. Requiere las variables ConnectionStrings__Opersab y ConnectionStrings__DefaultConnection del ambiente elegido, sin incluirlas en argumentos ni reportes.

```powershell
dotnet run --project tools/RepresentantesImport -- --excel "C:\Users\Fernando\Downloads\Representantes y gestores V4.xlsx" --output "artifacts\representantes-conciliacion"
```

Se verifican los encabezados del formato V4 antes de interpretar sus columnas. Se concilia código de personal, tipo/documento, correo corporativo, usuarios existentes, cuentas y gestores del catálogo. El nombre se obtiene de los campos de sab_personal. Una persona con varios cosabcli conserva un solo usuario. Para cuentas existentes no se agregan cuentas de referencia silenciosamente a CodeRepresentante.

Archivo de resolución inicial: `tools/RepresentantesImport/resolutions.example.json`. Se debe completar una copia con correspondencias verificadas:

- aliases: texto exacto de una alternativa del Excel → codper verificado. Otegui/OTAEGUI no se resuelve automáticamente.
- corporateEmails: fila → correo corporativo confirmado cuando no hay uno utilizable en la fuente.
- confirmedLeadingZeroRows: filas donde se corroboró que el documento de siete dígitos perdió un cero inicial. El reporte conserva ambas versiones.
- confirmedWithoutPortfolioRows: filas confirmadas como personas sin cartera propia. Esto permite incorporar operadores sin inventarles códigos de gestor.

Después se repite la conciliación con `--resolutions ruta.json`. El reporte identifica los destinos sin credenciales y su fecha; la huella vincula los datos y ambos destinos, para impedir reutilizar una aprobación en otra base con datos iguales. No se aplica un lote con pendientes no declarados ni una huella diferente de la revisada. La aplicación explícita usa `--apply --actor ID_ADMIN --expected-hash HUELLA`; no se ejecutó automáticamente sobre la base compartida. Las cuentas nuevas reciben una clave aleatoria no revelada y usan el restablecimiento existente; no hay mensajes automáticos. Las contraseñas y documentos existentes se conservan. Los correos solo se corrigen con `confirmedExistingEmailUpdateRows`, identidad corroborada por DNI/código y correo corporativo válido; se informa y audita el valor anterior y el nuevo.

Si se autoriza continuar dejando personas pendientes, `pendingPeople` declara fila, código, documento original, nombre original exacto y motivo. Esas filas conservan los hallazgos y los datos ausentes como NULL en `PendingData`; no se crean ni modifican sus cuentas. Las demás filas siguen exigiendo validación completa. Una regla que dependa de un responsable pendiente se difiere completa y se informa/audita: nunca se publica una lista recortada. Si esa regla ya existe activa, se detiene la carga para revisión. Las exclusiones no cambian la nulabilidad de UserRepresentante.

La carga es transaccional, conserva relaciones existentes, verifica conflictos, registra su actor técnico/administrativo y admite repetición sin duplicar personas, gestores, perfiles, grupos o reglas. Desde el 10 de noviembre interpreta G como Oficina y H como subgrupo: Master → oficina → subgrupo. Incorpora cada persona al último nivel informado; `masterReaderCodes` permite añadir las membresías globales explícitas de Sonia y Cecilia. No concede permisos operativos por importar un título o una oficina.

**Primera lectura, anterior a la actualización manual del Excel y DATAWEB:** 42 filas, todas con algún pendiente; una identidad coincidía con un usuario existente. Se observaron 18 diferencias documentales, siete filas que requerían confirmar si carecían de cartera propia, dos sin correo corporativo válido y una sin código de personal identificable. Estos conjuntos se superponen. Es un resultado histórico, no el estado actual. Las alternativas de nombres siguen requiriendo el archivo de correspondencias para la importación integral.

Hubo una incidencia transitoria SQL 4060 al refrescar el reporte. Tras el reintento solicitado por el usuario, la misma conexión volvió a funcionar: servidor configurado 10.80.1.11, servidor efectivo SvrBD011, bases OPERSAB y DATAWEB ONLINE y accesibles. Se regeneró correctamente el reporte con la versión actual de la herramienta, incluidos destinos, fecha y huella vinculada al ambiente. No se cambiaron credenciales ni se realizó una carga para resolver la incidencia.

### Conciliación de gestores desde el Excel actualizado

`Prepare RepresentanteGestor desde CodeRepresentante.sql` es una transición del alcance legado. Solo recorre `UserRepresentante -> CodeRepresentante -> clientes.gestor`; no lee Excel. Su resultado `SIN_GESTORES_RESUELTOS` no significa que la persona carezca de un gestor en el catálogo: puede tener una cuenta de referencia cuyo campo gestor esté vacío. Tampoco puede advertir sobre personas del Excel sin usuario ni sobre usuarios ausentes del libro.

Para la asignación basada en las columnas GESTOR del Excel, usar el modo independiente:

```powershell
dotnet run --project tools/RepresentantesImport -- --excel "C:\Users\Fernando\Downloads\Representantes y gestores V4.xlsx" --output "artifacts\representantes-diagnostico\revision" --prepare-gestores
```

Este modo consulta ambas bases sin escrituras y genera `Conciliacion gestores.json`, `Conciliacion gestores.md` y `Prepare RepresentanteGestor desde Excel generado.sql`. La plantilla versionada es `Database/Prepare RepresentanteGestor desde Excel.sql`. Requiere el esquema nuevo ya instalado y, para generar el SQL, ambas bases en el mismo servidor efectivo. El SQL queda vinculado al servidor/base revisados y comienza con `Aplicar=0` y actor sin completar.

Se informa cada fila del Excel, aunque no tenga usuario DATAWEB ni cuenta personal en clientes, y todos los usuarios sin coincidencia en el libro. Se distinguen identidad sin resolver, usuario inexistente/ambiguo, gestor ausente en Excel, gestor inválido/inactivo en catálogo, asignación inactiva y cuentas de referencia sin gestor. `LISTO` corresponde exclusivamente a la asignación de gestores; no certifica reglas de responsables, perfiles, grupos ni correos de una importación integral.

Para este paso se identifica a la persona por CODRESP contra `sab_personal.codper` y su documento contra DATAWEB, nunca por coincidencia aproximada de nombre. Un cero inicial omitido en Excel se informa como advertencia cuando código y documento de personal permiten corroborarlo; no se cambia ningún DNI. Un correo distinto se informa, pero no se reemplaza ni se usa para fusionar usuarios. No se necesita una cuenta personal en `clientes` para asignar un gestor válido del Excel a una identidad existente.

Las exclusiones se declaran en una copia de `tools/RepresentantesImport/gestor-exceptions.example.json` y se pasan con `--exceptions ruta.json`. El formato es:

```json
[
  {
    "Fila": 3,
    "CodigoTrabajador": "0002",
    "DocumentoExcel": "23456789",
    "NombreExcel": "Nombre exacto de la fila",
    "Motivo": "Persona sin cartera propia; excluir de este lote de gestores"
  }
]
```

La fila, código, documento original y nombre deben coincidir con el libro analizado, y el motivo es obligatorio. No se acepta una cantidad tolerada de errores ni se omiten filas automáticamente. Las excepciones siguen visibles con sus hallazgos. Son exclusiones del lote de gestores, no bajas de usuarios ni impedimentos permanentes para incorporar operadores sin cartera.

Al cambiar explícitamente `Aplicar=1`, con un actor administrador activo, el script vuelve a consultar identidad y catálogo en la base; cualquier pendiente no exceptuado detiene toda la transacción. Inserta únicamente asignaciones faltantes de filas listas, preserva asignaciones inactivas y registra lote, excepciones y actor en auditoría. Repetirlo no duplica asignaciones. No crea usuarios, no rellena CodigoTrabajador, no modifica CodeRepresentante ni OPERSAB y no elimina usuarios fuera del Excel. Las altas faltantes se resuelven previamente con la importación integral o el procedimiento administrativo validado.

**Lectura actual del 2026-11-09, posterior a la actualización manual:** 42 personas del Excel, 31 con identidad DATAWEB existente, 29 listas para asignar gestores, 13 pendientes y tres usuarios sin coincidencia en Excel. Hay cuatro filas sin GESTOR en el archivo; dos coinciden con usuarios existentes y dos no. En total once filas no tienen identidad DATAWEB, incluida una sin CODRESP/documento identificable. Declarar las cuatro excepciones deja nueve pendientes adicionales; excluir además la identidad incompleta dejaría ocho personas pendientes de alta. El detalle con datos personales se conserva localmente en `artifacts/representantes-diagnostico/revision/`, fuera del versionado. Esta lectura de gestores no reemplaza una nueva conciliación integral antes de crear usuarios o activar reglas.

## 8. Orden para aplicar en un ambiente de pruebas autorizado

1. Confirmar conexión efectiva, respaldo y ventana de aplicación. No inferir el destino a partir del perfil de lanzamiento; variables de entorno pueden sobrescribir User Secrets.
2. Ejecutar la conciliación en lectura y revisar duplicados y pendientes. Resolver los conflictos de identidad antes de cualquier carga definitiva.
3. Para una DATAWEB existente, aplicar solamente `Update 20261109 Representantes.sql`. Para una base vacía, aplicar `Create OrdenesOnline.Api.sql`; el Seed anterior es opcional según el dataset autorizado. No ejecutar CREATE en una base instalada.
4. Provisionar explícitamente el primer administrador con `Provisionar administrador representantes.sql`: completar ActorRepresentanteId y AdministradorRepresentanteId con identidades reales, revisar Confirmar=0 y ejecutar Confirmar=1 únicamente con autorización. El UPDATE no concede administradores y la API no permite autoconceder ese permiso. La auditoría diferencia al operador responsable del cambio y el principal SQL técnico; no registra una sesión web ficticia.
5. Para tomar los gestores del Excel, generar el SQL con `--prepare-gestores`, revisar todas las filas y usuarios fuera del libro, resolver altas y declarar solamente las excepciones verificadas. Ejecutar primero con Aplicar=0. Aplicar=1 requiere autorización y ActorRepresentanteId administrador; cualquier pendiente no exceptuado bloquea la transacción. `Prepare RepresentanteGestor desde CodeRepresentante.sql` queda como alternativa de transición del alcance legado, sin conciliación Excel. Ninguno modifica CodeRepresentante ni reactiva asignaciones deshabilitadas. Antes de activar el nuevo alcance, revisar también las carteras de los usuarios fuera del libro.
6. Desplegar conjuntamente el backend y Angular compatibles con el esquema, manteniendo inicialmente UsarGestoresExplicitos=false. Configurar gestores, perfiles, jerarquía, membresías, permisos, reglas y ausencias desde administración; completar la carga validada cuando corresponda. No entregar credenciales nuevas antes de revisar sus alcances.
7. Comparar la cartera actual y la nueva para todos los usuarios que deban conservar acceso, incluidos los que no están en el Excel. Confirmar que las reglas estén completas y que los supervisores/grupos tengan los alcances previstos.
8. Activar `Representantes__UsarGestoresExplicitos=true` en el ambiente autorizado y reiniciar el API. Verificar sesión, búsqueda compartida, consulta sin permisos operativos, responsables y disponibilidad. La activación no ejecuta migraciones ni carga asignaciones.
9. Validar firmas/documentos con un proveedor simulado o un ambiente de integración autorizado. No probar envíos reales ni consumir créditos sin autorización. Mantener el esquema y los datos al revertir una versión; volver al alcance anterior requiere revisar que la asignación antigua siga siendo válida, no habilitar un fallback automático por usuario.

No hay código que ejecute DDL al iniciar el API. El modelo base y la extensión del contexto corresponden al SQL; no se ejecutó scaffolding contra una base compartida ni se sobrescribieron personalizaciones generadas.

## 9. Validación y límites

Pruebas de backend y SQL cubren múltiples gestores/cosabcli, unión de grupos, jerarquía sin accesos laterales, permisos operativos separados, responsables distintos del creador, igualdad referida al titular, selección múltiple, ausencias/inactivos, revisiones obsoletas, bloqueo concurrente real, autorización administrativa vigente, persistencia y DocuSign simulado, nulos históricos, equivalencia CREATE/UPDATE, scripts repetidos e importación sin duplicados ni cambios de contraseñas.

Pruebas Angular cubren contratos HTTP, selección explícita, cartera de solo consulta, descarte de selección por cambio de instrumento, guard administrativo y conservación de permisos. También se ejecuta la regresión previa y la compilación de producción.

Validación integral anterior: 226 pruebas .NET/LocalDB aprobadas, cero fallidas y cero omitidas; 55 pruebas Angular aprobadas en 15 archivos. Backend, herramienta de importación y frontend compilaron. El reporte de .NET está en `artifacts/representantes-validacion/representantes.trx`.

Validación adicional de la conciliación Excel: 15 pruebas dirigidas .NET/LocalDB aprobadas, cero fallidas y cero omitidas (`artifacts/representantes-validacion/gestores-excel.trx`). Incluyen instalación, persistencia, importación existente y tres pruebas nuevas de conciliación/excepciones: ausencia en ambos sentidos, gestor válido aunque clientes.gestor esté vacío, vista previa sin cambios, bloqueo por pendientes no exceptuados, excepciones con identidad/motivo, revalidación de catálogo/documento, repetición sin duplicados, preservación de usuarios/cuentas y auditoría de exclusiones. La compilación de la herramienta fue satisfactoria y las lecturas reales regeneraron los reportes; no se aplicó el SQL generado al servidor compartido.

No se ha demostrado una migración externa, navegación real con usuarios de la organización, firma con un proveedor real o equivalencia de carteras contra un ambiente externo ya actualizado. Esas validaciones requieren aplicar los scripts y resolver/provisionar los datos del ambiente autorizado.

---

## Archivo anterior: Master oficinas y reglas 20261110.md

# Master, oficinas, subgrupos y responsables

Regla solicitada el 10 de noviembre de 2026. Implementada localmente; pendiente aplicar el esquema, la configuración y las versiones compatibles en el ambiente autorizado.

## Consulta global

Sonia Mosqueira y Cecilia Villafuerte tendrán membresía directa y activa en Master. `GrupoRepresentante.PuedeConsultarTodosClientes=1` concede a sus integrantes directos la consulta de todos los clientes activos de OPERSAB, incluidos los que no tienen gestor o cuyo gestor no está asignado a un usuario DATAWEB. El acceso no depende del nombre literal Master ni de nombres de personas escritos en el código de autorización.

Se conserva el filtro de estado distinto de 9, la búsqueda por nombre, los límites de resultados y la información de bloqueos. No se listan inactivos ni se cambia OPERSAB. La búsqueda no descarga toda la tabla al navegador. El alcance central mantiene los códigos consultables para que seguimiento y documentos sigan utilizando la misma autorización.

Compartir oficina con una integrante de Master no concede consulta global a sus compañeros. El permiso procede de la membresía directa en un grupo activo habilitado para consulta global; se pierde al desactivar la membresía, el grupo o el usuario. El grupo padre no concede permisos por herencia ascendente.

La consulta global no concede administración ni permisos generales de crear propuestas o marcar ingresadas. Esas acciones siguen sujetas a los permisos del usuario y de la cartera. Si el cliente no tiene titular configurado, se puede encontrar mediante búsqueda global, pero al intentar resolver responsables se informa que falta ese titular; no se inventa uno.

## Jerarquía obtenida del Excel

La columna G es Oficina; la H es Grupo. Para el archivo revisado, la importación integral prepara:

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

Una fila con H se incorpora a ese subgrupo. Una fila sin H se incorpora directamente a su oficina. No se incorpora a todos los representantes de Onyx a la vez al padre y al hijo: eso compartiría toda Onyx entre subgrupos y destruiría la separación entre equipos. Consultar descendientes es una opción explícita de una membresía de supervisión.

La configuración de importación `masterReaderCodes` enumera códigos de trabajador verificados para añadir además la membresía Master. El ejemplo incluye 0036 y 0048, comprobados contra personal y sus identidades DATAWEB. Una membresía de Master se crea con consulta de descendientes y sin permisos operativos compartidos. La configuración es explícita; no se deduce por título ni por nombre aproximado.

La importación crea primero padres y después hijos. Puede enlazar a su oficina un grupo legado que estaba sin padre; rechaza padres incompatibles, nombres ambiguos, grupos/membresías inactivos y nombres repetidos bajo oficinas distintas. No convierte un Master ordinario en global si ya contiene otros miembros activos no contemplados por la configuración. Es repetible y transaccional.

## Títulos y reglas de responsables

K:N (Asesor RV, Asesor RF, Oper RV, Oper RF) se conservan como títulos descriptivos en `RepresentantePerfilRenta`. No conceden permisos y no filtran las opciones autorizadas por las reglas. La habilitación de ejecución es un campo administrativo distinto; las ausencias y cuentas inactivas siguen excluyendo a un ejecutor.

| Columna | Regla utilizada |
| --- | --- |
| P: Envio Orden RV | Titular + RV + ENVIO_ORDEN |
| Q: Envio OPE RV | Titular + RV + ENVIO_OPERACION |
| R: Envio Orden RF | Titular + RF + ENVIO_ORDEN |
| S: Envio OPE RF | Titular + RF + ENVIO_OPERACION |

`=` corresponde al titular de la fila del Excel, incluso si otro usuario prepara la propuesta. Se almacena como modo TITULAR. `Aspillaga/Alcorta/Otegui/Lopez` corresponde al modo LISTA con exactamente las cuatro identidades verificadas; el separador `/` significa alternativas, no un grupo nuevo. Para Envio OPE RF solo pueden elegirse esas personas, sujetas a disponibilidad. No se agrega como alternativa al usuario conectado, a toda la oficina ni a toda la lista de operadores.

Los alias se concilian mediante códigos verificados en el archivo de resoluciones. No se sustituye silenciosamente Otegui por un nombre parecido. Si una persona de la lista no está incorporada o identificada, la importación integral queda pendiente; no se publica una lista recortada. Al confirmar una propuesta, el servidor vuelve a verificar la lista, la disponibilidad y la selección. Inmediata/Manual siguen siendo datos referenciales.

En la lectura actual Jhoana López todavía no tenía identidad DATAWEB. Excluirla del lote de gestores por no tener cartera no la excluye de las alternativas de ejecución: para aparecer como opción RF debe darse de alta como usuaria/operadora con identidad y correo verificados, sin inventarle un gestor. `confirmedWithoutPortfolioRows` permite ese caso en la importación integral. La configuración Master de Sonia/Cecilia se prepara por separado.

La revisión posterior confirmó que el usuario aplicó Master para ambas personas. La carga restante quedó preparada para 40 personas (31 existentes y nueve altas), con dos correcciones explícitas de correo desde sab_personal: César Helfer y Lesly Nuñez. Por indicación del usuario, Ángela Zapata y Pastor Rafael permanecen pendientes en preparación, sin insertar NULL en UserRepresentante. Se admite continuar con exclusiones por identidad y motivo en `pendingPeople`; cualquier regla dependiente se difiere completa y se audita, sin recortar sus alternativas. En este lote no hay reglas diferidas: López y las otras tres alternativas RF sí se incluyen. Comandos y resoluciones locales en `artifacts/representantes-siguiente-paso-20261110/LEEME carga preparada.md`.

## Qué realiza cada script

| Archivo o modo | Resultado |
| --- | --- |
| Update 20261110 Consulta global representantes.sql | Añade el campo a una instalación que ya aplicó el Update anterior; no concede acceso a nadie |
| Configurar Master representantes.sql | Plantilla de revisión/aplicación de Master y sus personas verificadas; no crea oficinas ni altas de usuarios |
| SQL específico local Configurar Master Sonia y Cecilia.sql | Plantilla completada con servidor, bases e identidades comprobados; inicia con Aplicar=0 y actor sin completar |
| RepresentantesImport --prepare-gestores | Conciliación y preparación de RepresentanteGestor; no crea grupos ni usuarios |
| RepresentantesImport, modo integral | Usuarios, gestores, oficinas/subgrupos, perfiles descriptivos y cuatro reglas por persona, una vez resueltos todos los pendientes |

El Update 20261109 actualizado y el Create ya incorporan el campo nuevo; se conserva la equivalencia entre instalación y actualización. El Update 20261110 sirve para quien ya aplicó la versión anterior. En el frontend, Administración → Grupos permite consultar y editar el permiso global. Las solicitudes de clientes antiguos que omitan ese campo no lo revocan accidentalmente.

Para activar en pruebas: aplicar el cambio de esquema, revisar el SQL específico con Aplicar=0, indicar un actor administrador válido y aplicar la configuración cuando esté autorizada. Desplegar las versiones compatibles y activar `Representantes:UsarGestoresExplicitos` una vez revisadas carteras y reglas. Configurar Master no corrige ni exceptúa pendientes de altas o responsables de la importación integral.

La lectura del 10 de noviembre verificó las dos identidades y que el campo global aún no estaba instalado en DATAWEB. Se generó el SQL específico sin ejecutar escrituras compartidas. Los reportes locales están en `artifacts/representantes-master-20261110/`, fuera del versionado por contener datos personales.

Validación: regresión completa .NET/LocalDB de 237 pruebas aprobadas, cero fallidas y cero omitidas (`artifacts/representantes-validacion/master-grupos-completo.trx`). Tras reforzar el control de integrantes preexistentes de Master, se repitieron las cuatro pruebas de importación, todas aprobadas (`master-importacion-final.trx`). Angular: 56 pruebas aprobadas en 15 archivos y compilación de producción satisfactoria. Incluyen consulta global sin gestor, búsqueda SQL real con bloqueos y límite, revocación, permisos operativos separados, cuatro alternativas RF aunque sus títulos estén desmarcados, jerarquía/membresía en el último nivel, aprovisionamiento repetible y rechazo de identidades o integrantes no previstos. Estas pruebas no demuestran activación en la base compartida ni despliegue en IIS.

Validación posterior de carga parcial y correos: 239 pruebas .NET/LocalDB aprobadas, cero fallidas y cero omitidas (`artifacts/representantes-validacion/carga-representantes-completo.trx`). Se verificaron la corrección explícita de correo sin alterar contraseña/identidad, el bloqueo si el correo pertenece a otra cuenta, los NULL de preparación sin fallback, exclusiones exactas, reglas dependientes diferidas completas y repetición sin duplicados. El script local `Ejecutar carga representantes.ps1` se ejecutó solo en revisión: 40 personas listas, 46 asignaciones de gestor, ocho grupos, 80 perfiles y 160 reglas; dos pendientes declarados y cero conflictos adicionales. Se verificaron el actor 34 y los permisos/procedimiento de cifrado mediante SELECT/metadatos. La aplicación de esa carga a DATAWEB queda a cargo de la ejecución explícita autorizada del script.

---

## Archivo anterior: Propuesta representantes grupos y responsables.md

# Propuesta de representantes, grupos y responsables de propuestas

Fecha: 4 de noviembre de 2026. Estado: diseño para revisión, sin implementación.

Nota del 9 de noviembre: este archivo conserva el diseño de referencia. La implementación autorizada, sus diferencias y el procedimiento vigente están en [Implementacion representantes 20261109.md](Implementacion%20representantes%2020261109.md).

## 1. Decisiones y alcance

Se propone integrar las personas del Excel en DATAWEB, conservar OPERSAB como fuente de identificación y cartera, y configurar en DATAWEB los grupos de acceso, las reglas de responsables y las ausencias.

Decisiones confirmadas por el usuario durante la revisión:

- El signo `=` corresponde a la persona de la fila del Excel, titular de la regla/cartera. No corresponde necesariamente al usuario que inició sesión.
- `Inmediata` y `Manual` son valores referenciales de la propuesta. No ejecutan procesos, cambian prioridades ni sustituyen las condiciones de firma o ingreso.
- OPERSAB tiene una tabla `gestor` cuya columna `gestor` identifica los códigos que se encuentran en `clientes.gestor`. Esa relación determina qué clientes pertenecen a la cartera de un representante.
- Todos los integrantes de un mismo grupo deben poder buscar y ver la unión de las carteras propias de sus integrantes. Este alcance compartido se debe incorporar a la búsqueda de clientes al iniciar sesión.

Esta revisión leyó el Excel y el código/esquema de instalación del repositorio. No se consultó una base de pruebas ni se verificaron registros actuales de DATAWEB u OPERSAB. Las conexiones de los archivos appsettings están vacías; el destino OPERSAB disponible en el entorno se denomina `opersab`, sin evidencia suficiente para identificarlo como la base de pruebas solicitada. No se utilizó ese destino.

Los nombres y tipos sugeridos son una propuesta. Antes de preparar SQL ejecutable hay que inspeccionar el esquema real del ambiente de pruebas.

## 2. Lo observado en el Excel

Archivo: `C:\Users\Fernando\Downloads\Representantes y gestores V4.xlsx`.

| Observación | Evidencia |
| --- | --- |
| Lista principal de 42 personas | Hoja1, A2:S43 |
| 41 CODRESP informados, sin duplicados entre esos códigos | Hoja1, C2:C43 |
| 18 documentos están guardados como números de siete dígitos | Hoja1, I2:I43; por ejemplo I3 e I4 usan formato General |
| Rafael Pastor no tiene CODRESP ni documento | Hoja1, C41 e I41 vacías |
| Existen hasta tres columnas GESTOR por persona | Hoja1, D:F; fila 42 contiene tres códigos |
| Siete personas no tienen valores en D:F | Hoja1, D2:F43 |
| Hay cuatro nombres de grupo y 27 personas sin grupo informado | Hoja1, H2:H43 |
| Una segunda hoja aporta una referencia de personal | Hoja2, A:N; 73 filas con codper informado, aunque el rango de la hoja llega a la fila 135 |
| 36 personas de Hoja1 coinciden por código con Hoja2 | Hoja1.C contra Hoja2.A; es un cruce dentro del archivo, no contra la base |
| De esas 36, 20 coinciden literalmente por documento y 16 presentan un cero inicial adicional en Hoja2 | Hoja1.I contra Hoja2.E |
| 31 de esas 36 tienen un correo del dominio requerido localizable en Hoja2 | Hoja2.K; todavía no constituyen altas validadas |

Pendientes concretos del archivo:

| Persona o referencia | Situación que se debe resolver |
| --- | --- |
| Luis Cueva, Ernesto Benavides, Jhoana Lopez, Angela Zapata y Luis Morote | No tienen coincidencia por código ni documento candidato en Hoja2; revisar contra sab_personal de pruebas |
| Rafael Pastor | Falta código y documento; tampoco se identifica en Hoja2 mediante esos campos |
| Jorge Luis Aspillaga | Hoja2.K7 contiene un correo Gmail, no el correo corporativo solicitado |
| Eduardo Leciñana | Hoja2.K33 contiene otro dominio |
| Jose Luis Otaegui, Fernando Renato Pacheco y Sergio Nakashima | No tienen correo en las filas de referencia de Hoja2: K42, K43 y K39 |
| `Otegui` / `OTAEGUI` | La regla de Hoja1.S escribe Otegui; la persona de Hoja1.B30 se llama OTAEGUI. Requiere correspondencia explícita |
| `Lesly` / `Leslye` | Las reglas de envío y los nombres de grupo usan variantes; no deben convertirse en identificadores del sistema |

Los ceros iniciales y las diferencias de nombres se registran en el reporte de conciliación. No se corrige silenciosamente el Excel ni la base. Para DNI, el documento de ocho dígitos corroborado en la fuente será el candidato canónico, conservando el valor original y la causa de la diferencia.

Las cuatro columnas de reglas contienen lo siguiente:

| Acción | Valores observados |
| --- | --- |
| Envío orden RV | `=`: 32; Canales: 2; Cecilia/Sonia: 8 |
| Envío operación RV | `=`: 14; Lesly: 3; Canales: 5; Cecilia/Sonia: 20 |
| Envío orden RF | `=`: 25; Aspillaga/Alcorta/Otegui/Lopez: 17 |
| Envío operación RF | Aspillaga/Alcorta/Otegui/Lopez: 42 |

Las barras separan alternativas de personas. No significan que las cuatro deban ejecutar ni firmar simultáneamente.

## 3. Identificación y alta sin duplicados

El flujo de conciliación propuesto es:

1. Tomar cada fila principal conservando código, documento, nombre y número de fila originales.
2. Buscar su código en `sab_personal` del ambiente de pruebas. Comprobar el nombre real de la columna: el usuario lo identifica como CODRESP y Hoja2 lo presenta como codper.
3. Validar tipo y número de documento, y contrastar apepat, apemat y nombres. Los nombres ayudan a revisar diferencias; no sustituyen una identidad documental verificada.
4. Buscar en `clientes` por tipo y número de documento para identificar las cuentas personales de esa persona. Un DNI puede tener varios cosabcli: se deben listar todas las coincidencias válidas, sin elegir arbitrariamente una ni multiplicar usuarios. Este cruce identifica a la persona y sus cuentas; la cartera que atiende se determina por sus códigos en `gestor`, relacionados con `clientes.gestor`.
5. Obtener o solicitar un único correo corporativo válido con dominio exacto `seminariosab.com.pe`. El correo personal de clientes no se presume correo corporativo. La referencia de Hoja2 se contrasta con la fuente vigente.
6. Comparar DNI, correo y código externo contra `UserRepresentante` antes de insertar.
7. Incorporar solo filas resueltas mediante un proceso repetible, transaccional y con reporte de altas, existentes, conflictos y pendientes.

| Resultado de comparación en DATAWEB | Acción propuesta |
| --- | --- |
| No existe DNI, correo ni código externo | Candidato a alta, una vez validados todos los datos |
| DNI y correo identifican al mismo usuario y el código es compatible | Reutilizar usuario y completar asociaciones faltantes verificadas |
| DNI existente y correo distinto | Revisar actualización del usuario existente; no crear otro |
| Correo existente con DNI distinto | Conflicto bloqueante |
| DNI apunta a un usuario y correo a otro | Conflicto bloqueante |
| Código externo ya vinculado a otra persona | Conflicto bloqueante |
| Faltan datos o existen varias coincidencias incompatibles | Mantener pendiente con motivo explícito |

Comparar correos sin distinguir mayúsculas y con espacios exteriores tratados de forma consistente; conservar el valor de origen para auditoría. DNI y códigos son texto, no números. No truncar, inventar correos, asignar contraseñas compartidas ni sobrescribir contraseñas de usuarios existentes. El alta debe acordar el mecanismo de activación compatible con el Password obligatorio y la recuperación de contraseña actual, sin enviar mensajes durante una simulación.

`RepresentanteId`, el código de personal de OPERSAB, `cosabcli` y `clientes.gestor` son identificadores distintos. El CODRESP no debe usarse como RepresentanteId ni insertarse como Cosabcli.

## 4. Cartera y grupos con subgrupos

Hoy `RepresentanteClientScopeRepository` aplica esta cadena:

```text
UserRepresentante.RepresentanteId
  -> CodeRepresentante.Cosabcli
  -> OPERSAB.clientes.gestor de esas cuentas de referencia
  -> clientes activos de esos gestores (estado distinto de 9)
```

Ese es el comportamiento del código actual, que todavía no incorpora grupos. La aclaración del usuario establece la relación de negocio que debe quedar explícita en el nuevo diseño:

```text
Representante autenticado
  -> códigos de gestor asignados al representante
  -> OPERSAB.gestor.gestor
  -> OPERSAB.clientes.gestor
```

Por ejemplo, la cartera propia del representante asociado al gestor `000314` comprende los clientes donde `clientes.gestor = '000314'`, conservando los filtros de estado aplicables. El código se trata como texto para preservar los ceros iniciales. La tabla `gestor` es el catálogo de esos códigos y `clientes.gestor` determina la asignación de clientes.

Se propone una tabla DATAWEB `RepresentanteGestor` para vincular `UserRepresentante.RepresentanteId` con uno o varios códigos de `OPERSAB.gestor.gestor`. Si la tabla gestor ya contiene una vinculación inequívoca con sab_personal, esa relación permitirá preparar y verificar las asociaciones; todavía hay que inspeccionar sus columnas reales. No se presume el nombre de una columna que relacione gestor con la persona.

Los valores de las columnas GESTOR D:F se cargarán como códigos de gestor solo después de comprobar su existencia y su asignación al representante en OPERSAB. No se cargarán como Cosabcli. Tampoco se deducirá la cartera atendida a partir de las cuentas personales encontradas por DNI.

El nuevo alcance utilizará RepresentanteGestor como asociación explícita y única fuente de configuración representante-gestor para este flujo. Antes de sustituir la resolución indirecta actual, se compararán los gestores y clientes obtenidos por ambos caminos y se revisarán sus diferencias. No se unirán automáticamente ambos resultados para ocultar inconsistencias.

### Búsqueda compartida dentro del grupo

Para buscar clientes, el servidor deberá:

1. Identificar al usuario autenticado y sus grupos vigentes.
2. Obtener los integrantes de esos grupos, incluyendo al propio usuario; sumar los subgrupos solo cuando exista el alcance de supervisión correspondiente.
3. Obtener los códigos de gestor propios de todos esos representantes desde RepresentanteGestor.
4. Eliminar códigos repetidos y consultar clientes cuyo `gestor` esté en ese conjunto.
5. Aplicar sobre ese conjunto autorizado el texto de búsqueda, filtros y límite/paginación, sin duplicar clientes por coincidencias de grupos o membresías.

Ejemplo solicitado:

| Integrante del grupo A | Cartera propia | Cartera que puede buscar y ver |
| --- | --- | --- |
| Representante 1 | 10 clientes | Los clientes de los representantes 1, 2 y 3 |
| Representante 2 | 20 clientes | Los clientes de los representantes 1, 2 y 3 |
| Representante 3 | 30 clientes | Los clientes de los representantes 1, 2 y 3 |

Si son carteras distintas y todos los clientes cumplen los filtros, los tres tendrán acceso a los mismos 60 clientes. Si existe superposición, se mostrará la unión sin duplicados. El buscador seguirá mostrando las coincidencias de la consulta y su límite habitual; tener acceso a 60 clientes no implica devolverlos todos en cada búsqueda.

No hace falta copiar clientes ni modificar `clientes.gestor` para compartirlos. Cambia el conjunto de gestores autorizado para consultar. Una persona sin grupo mantiene únicamente sus códigos de gestor propios; pertenecer a otro grupo no concede acceso al grupo A.

`ClienteService.Search` ya utiliza los gestores devueltos por `RepresentanteClientScopeRepository`. La ampliación debe resolverse en ese repositorio/servicio central, para que el buscador reciba todos los gestores autorizados del grupo. Los demás flujos que utilizan el mismo alcance deben conservar coherencia, con sus permisos de acción correspondientes.

Se recomienda una sola tabla de grupos con `GrupoPadreId`, y una tabla de miembros con alcance `GRUPO` o `GRUPO_Y_DESCENDIENTES`. Un subgrupo es otro registro de la misma tabla; no requiere una tabla diferente por nivel.

```text
Dirección comercial                 Abuelo: grupo y descendientes
├── Grupo A                         Padre: grupo y descendientes
│   └── Equipo A1                   Hijo y hermano: grupo
└── Grupo B                         Tío: grupo y descendientes
```

- Hijo y hermano comparten la unión de las carteras propias de los miembros de A1.
- Padre ve la cartera propia de los miembros de A y A1.
- Abuelo ve las carteras de A, A1 y B.
- Padre no ve B; tío no ve A ni A1. Un descendiente no obtiene acceso a sus antecesores.
- Una membresía con alcance GRUPO no obtiene acceso a descendientes automáticamente.
- Una persona sin grupo conserva solo su cartera propia; un grupo vacío no concede acceso general.

Para evitar propagaciones inesperadas, la cartera de un grupo se forma con las carteras propias de sus miembros, no con todo lo que esos miembros pueden ver a través de otros grupos. Las membresías múltiples se permiten solo como asignaciones explícitas y deben mostrar qué acceso agregan. La oficina y el rol de asesor/operador no conceden visibilidad por sí solos.

El Excel identifica cuatro grupos Onyx como candidatos de carga, pero no define la jerarquía completa ni quién tiene alcance a descendientes. No se debe deducir que Canales o Lesly son supervisores solo por el nombre del grupo. Las 27 filas sin grupo requieren una asignación explícita o permanecen con cartera propia.

La consulta y las acciones deben ser permisos distinguibles: ver una cartera no concede automáticamente permiso para crear propuestas o marcar ingresado. El alcance se validará en API para búsquedas, propuesta, seguimiento, detalle/documentos y cambios de estado que correspondan, usando la misma resolución. Se mantienen las condiciones actuales de firma.

## 5. Responsables por persona, renta y acción

Se configura una regla por combinación de:

```text
Representante titular + Renta (RV/RF) + Acción (ENVIO_ORDEN/ENVIO_OPERACION)
```

La regla puede resolver al `TITULAR` (signo `=`) o a una `LISTA` de personas autorizadas. La lista se guarda como filas relacionadas con RepresentanteId, nunca como nombres separados por barras. Si queda una alternativa válida se muestra seleccionada; si quedan varias se exige elegir una. No se selecciona arbitrariamente al primero.

Los responsables operativos son independientes de los grupos de acceso. Elegir un ejecutor RF de otra área no le concede toda la cartera del titular. Si necesita trabajar en una propuesta asignada, se puede autorizar esa propuesta concreta mediante su asignación, sin abrir la cartera completa; ese permiso debe quedar explícito.

Para cada propuesta se distinguen cuatro personas:

| Papel | Origen y significado |
| --- | --- |
| Creador | Usuario autenticado que realiza el registro |
| Titular de cartera/regla | Persona a quien corresponde la cartera y cuya fila del Excel establece las reglas |
| Responsable de envío de orden | Resultado de Envío Orden RV/RF; determina Nombre_Operador |
| Responsable de ejecución | Resultado de Envío OPE RV/RF |

Al seleccionar cliente, el servidor debe resolver su titular de cartera/regla. Si varios titulares resultan posibles por gestores compartidos, debe mostrar los candidatos autorizados y exigir una selección válida o resolver previamente la asignación maestra. No se utiliza al creador como reemplazo implícito.

Ejemplo confirmado, Fischer, documento 41875110, CODRESP 0057, Hoja1 fila 2:

| Renta | Responsable de orden / Nombre_Operador | Responsable de ejecución |
| --- | --- | --- |
| RV | Fischer | Fischer |
| RF | Fischer | Elegir Aspillaga, Alcorta, Otaegui o Lopez entre los disponibles y habilitados |

Aunque otro integrante autorizado cree esa propuesta, `CreadoPorRepresentanteId` identifica a ese usuario y `Nombre_Operador` sigue siendo Fischer. Su correo corporativo debe acompañar a ese nombre en `Propuesta.Correo_Corporativo`; no se debe mezclar el nombre del titular con el correo del creador.

`TipoRenta` debe resolverse con la clasificación real del instrumento en OPERSAB, previa validación de sus catálogos. No se deduce de BVL/Canaccord/Euroclear ni de Compra/Venta. El campo Tival existe en el modelo Valor actual, pero todavía no se verificó su equivalencia exacta con RV/RF.

Las banderas Asesor RV/RF, Oper RV/RF y Externo se conservan como información de perfil. No se usan automáticamente para contradecir las reglas explícitas: por ejemplo, Segovia tiene Envío OPE RV `=` con Oper RV=0. Esta diferencia requiere decidir si el flag es descriptivo o constituye una habilitación obligatoria antes de activar ese filtro.

## 6. Cambios propuestos en las tablas existentes de DATAWEB

### UserRepresentante

| Cambio | Finalidad |
| --- | --- |
| Agregar CodigoTrabajador, texto, inicialmente nullable | Vincular el código externo verificado; la longitud se toma del esquema real |
| Agregar Activo, bit | Habilitación permanente de la cuenta, independiente de vacaciones |
| Agregar EsExterno, bit | Conservar la columna Externo del Excel sin inferir permisos |
| Agregar FechaAltaUtc y FechaModificacionUtc | Trazabilidad de altas y cambios |
| Incorporar unicidad de Dni y del correo bajo una comparación consistente | Evitar duplicados también ante altas simultáneas |
| Incorporar índice único filtrado de CodigoTrabajador no nulo | Evitar vincular un mismo código de personal a dos cuentas |

Los índices se crean después de detectar y resolver duplicados existentes. La longitud actual de Dni es 8; primero confirmar que todas las altas son DNI. Si se incorporan CE u otros documentos habrá que evolucionar a TipoDocumento + NumeroDocumento, sin forzarlos a ese campo.

No es necesario duplicar todos los campos personales de OPERSAB. Nombre puede seguir como nombre completo de presentación. Los apellidos y nombres separados se usan durante la conciliación y solo se agregan a DATAWEB si existe una necesidad funcional de editarlos/consultarlos allí.

### Propuesta

| Campo propuesto | Finalidad |
| --- | --- |
| CreadoPorRepresentanteId | Identidad real del creador obtenida de la sesión |
| TitularRepresentanteId | Persona cuya cartera/regla se aplicó |
| ResponsableOrdenRepresentanteId | Persona resuelta para el envío de la orden |
| ResponsableOperacionRepresentanteId | Persona elegida para ejecutar |
| TipoRenta | RV o RF, verificado por el servidor |
| ModalidadReferencia | Inmediata o Manual; solo referencial |
| ReglaOrdenId y ReglaOperacionId | Identificar las versiones de reglas aplicadas |
| NombreResponsableOperacion y CorreoResponsableOperacion | Copia histórica de los datos de ejecución al registrar |

`Nombre_Operador` y `Correo_Corporativo` existentes conservan la copia histórica del responsable de orden. Los IDs nuevos permiten relacionar y auditar sin depender de nombres. Las reglas versionadas, sus opciones y las copias históricas impiden que un cambio posterior de nombre/lista reescriba propuestas ya registradas.

`Tipo_Orden` ya significa Mercado/Límite: no se reutiliza para Inmediata/Manual. Tampoco se modifica el significado de Estado.

En una base con datos, los campos nuevos se agregan inicialmente admitiendo NULL para propuestas anteriores. No se inventa un titular o ejecutor a partir del nombre/correo histórico. Para propuestas nuevas se exige la información mediante validaciones y las restricciones compatibles con esa transición. Las FK son internas a DATAWEB; no se proponen FK entre bases hacia OPERSAB.

### CodeRepresentante y Token

CodeRepresentante conserva su estructura y sus datos durante la transición. Es una asociación actual de cuentas de referencia, no una tabla donde guardar códigos de gestor. Para el nuevo alcance de cartera se propone RepresentanteGestor; se revisan los consumidores de CodeRepresentante antes de decidir si mantiene otra función o puede retirarse en una etapa posterior. La migración debe evitar dos configuraciones activas que resuelvan de forma contradictoria la misma cartera.

Token conserva su significado: el usuario que originó el flujo sigue siendo el creador autenticado. Elegir otro responsable de orden no cambia la identidad del creador ni le atribuye el uso de la sesión.

## 7. Tablas nuevas propuestas

| Tabla | Campos principales y propósito |
| --- | --- |
| RepresentanteGestor | RepresentanteId, CodigoGestor, Activo, fechas y usuario de modificación. Asociación explícita con OPERSAB.gestor.gestor, con clave única por representante y código; un representante puede tener varios códigos |
| GrupoRepresentante | GrupoId, Nombre, GrupoPadreId, Activo, fechas. Árbol de grupos; prohibir ciclos y autorreferencias |
| GrupoRepresentanteMiembro | GrupoId, RepresentanteId, Alcance, PuedeCrearPropuesta, PuedeMarcarIngresado, Activo, vigencia. Membresías únicas vigentes y permisos explícitos |
| RepresentantePerfilRenta | RepresentanteId, TipoRenta, EsAsesor, EsOperador. Una fila por persona/renta; conserva K:N del Excel |
| ReglaResponsable | ReglaId, TitularRepresentanteId, TipoRenta, Accion, ModoResolucion, Version, VigenteDesdeUtc, VigenteHastaUtc. Una sola regla vigente por combinación |
| ReglaResponsableOpcion | ReglaId, ResponsableRepresentanteId. Alternativas de una regla LISTA, sin duplicados |
| MotivoAusencia | MotivoAusenciaId, Codigo, Nombre, Activo. Catálogo para el combo |
| RepresentanteAusencia | AusenciaId, RepresentanteId, MotivoAusenciaId, DesdeUtc, HastaUtc, Cancelada, RegistradoPorId, FechaRegistroUtc. Historial de intervalos de indisponibilidad |

Todos los cambios de membresías, responsables y ausencias necesitan registro de quién los hizo y cuándo. Se reutiliza un mecanismo de auditoría existente si lo hubiera; en caso contrario se agrega una tabla de historial de configuración con entidad, clave, acción, antes/después, usuario y fecha. No se reemplaza ese historial con una sola fecha de última modificación.

Los cambios de RepresentanteGestor también se auditan. Sus códigos se validan contra el catálogo gestor de OPERSAB sin crear una FK entre bases. La longitud y tipo de CodigoGestor se ajustan al esquema real; se preservan los ceros iniciales. Si un mismo código figura para varias personas, debe revisarse la titularidad antes de aplicar reglas individuales de envío: no se elige un titular arbitrario.

La importación puede usar tablas de trabajo o una simulación temporal con lote, hoja, fila, valores originales, candidatos y resultado. Esa área no se convierte en una segunda fuente de identidad ni otorga permisos antes de resolver la fila.

## 8. Disponibilidad

Se recomienda una pantalla de ausencias con representante, motivo y fechas. El combo puede ofrecer Vacaciones, Descanso médico, Licencia y Otro. Disponible es el estado calculado de una persona activa sin ausencia vigente, no un motivo que haya que registrar cada día. No hace falta guardar diagnósticos médicos.

Para las listas Envío OPE RV/RF:

```text
Candidatos = alternativas de la regla vigente
Elegibles = candidatos activos sin ausencia vigente
```

La habilitación por renta se suma a ese filtro cuando se resuelvan las inconsistencias de los flags de perfil. Registrar una ausencia no elimina al usuario ni cambia sus grupos o su cartera.

- Se utilizan intervalos [desde, hasta), con validación de fin posterior al inicio y solapamientos. Las fechas se muestran en hora de Lima y se almacenan de forma consistente en UTC.
- Los ausentes no aparecen entre las alternativas seleccionables de ejecución. Si el responsable es fijo o `=` y no está disponible, se informa el bloqueo y su causa operativa.
- Si no queda ningún candidato, no se permite enviar con un ejecutor vacío ni se escoge un reemplazo no configurado.
- El servidor vuelve a comprobar la disponibilidad al confirmar; si cambió desde que se abrió el formulario, devuelve un conflicto y solicita actualizar la selección.
- Una ausencia futura no reescribe propuestas ya registradas. Una reasignación posterior debe quedar auditada y solo podrá hacerse si el estado lo permite.

La exclusión por ausencia se aplica inicialmente a los ejecutores, que es la necesidad planteada. Si también debe impedir ser responsable de envío de orden, esa extensión debe definirse de forma expresa. Una cuenta inactiva sí queda fuera de nuevas asignaciones en ambos papeles.

## 9. Pantalla y validación del flujo

En Clientes → propuestas, después de elegir cliente e instrumento se mostraría:

1. Titular de cartera/regla: resuelto o seleccionado entre candidatos autorizados.
2. Renta RV/RF: identificada a partir del instrumento.
3. Responsable de envío de orden: fijo cuando aplica `=` o una sola alternativa; combo si hay varias.
4. Modalidad referencial: Inmediata / Manual, selección explícita.
5. Responsable de ejecución: alternativas de Envío OPE para esa persona y renta, filtradas por disponibilidad.

El creador se obtiene de la autenticación. El navegador envía IDs y la modalidad referencial; el servidor valida el alcance, la regla, la renta, la disponibilidad y obtiene nombres/correos. No acepta un nombre arbitrario ni confía en que el combo haya ocultado a los ausentes.

La resolución de candidatos debe ser una operación de consulta sin crear sobres ni notificaciones. Al enviar, las comprobaciones se hacen antes de persistir y de invocar DocuSign. Se utiliza control de concurrencia para detectar cambios de regla/disponibilidad entre consulta y confirmación.

Actualmente PropuestaClienteService usa al representante autenticado para Nombre_Operador y Correo_Corporativo y envía por DocuSign. PropuestaService también utiliza al autenticado y dispone de un flujo con Zapier. La implementación debe cambiar primero el flujo solicitado de Clientes y revisar sus consumidores para que nombre, correo y, donde se utilice, DNI correspondan al mismo responsable. No se deben alterar otros portales sin definir su alcance.

Las etiquetas Inmediata/Manual no disparan ni evitan firmas, no generan operaciones y no modifican los estados del sobre. Si se quieren ver en un PDF o enviarlas como campos adicionales a otro consumidor, se actualiza ese contrato explícitamente; guardarlas en Propuesta no las incorpora automáticamente a una plantilla externa.

## 10. Orden de implementación y comprobaciones

1. Confirmar servidores/bases de pruebas y leer esquema, claves, índices y duplicados. Producir conciliación de las 42 filas con sab_personal, clientes y UserRepresentante, sin escrituras.
2. Resolver documentos/correos pendientes, verificar los códigos y vínculos con OPERSAB.gestor, titularidades ambiguas, aliases de personas, clasificación RV/RF y significado restrictivo o descriptivo de los flags. Comparar la cartera actual por CodeRepresentante con la propuesta por RepresentanteGestor y revisar diferencias.
3. Definir el árbol y sus responsables de supervisión con asignaciones explícitas; el Excel no aporta esa jerarquía completa.
4. Preparar una migración incremental revisable para la base existente. El Create del repositorio es para una base vacía: no ejecutarlo como actualización. Mantener también coherente el esquema de instalación para bases nuevas.
5. Aplicar primero el esquema y la carga validada en pruebas; conservar usuarios, contraseñas y propuestas anteriores. Actualizar modelos/contextos desde el esquema según Database First.
6. Implementar RepresentanteGestor y la resolución central de cartera propia y compartida por grupos, incluyendo expresamente la búsqueda de clientes; incorporar responsables, ausencias y la administración autorizada de configuración.
7. Integrar los campos y selecciones en la pantalla de Clientes y el contrato API; verificar los consumidores afectados y la compatibilidad histórica.

Pruebas de aceptación necesarias:

- Una segunda carga de la misma lista no duplica personas ni asociaciones; conflictos de DNI/correo/código detienen las filas afectadas.
- Representante 1 tiene 10 clientes, representante 2 tiene 20 y representante 3 tiene 30: si comparten grupo y las carteras no se superponen, cada uno puede encontrar clientes de los tres, para un total autorizado de 60. Un representante de otro grupo no puede encontrarlos por ese vínculo.
- Un representante con varios códigos accede a la unión de sus clientes; no se pierden ceros iniciales, no se duplican resultados y los filtros de estado y búsqueda se aplican sobre todo el conjunto autorizado.
- Abuelo ve A y B; padre ve A/A1; tío solo B; hijo y hermano comparten A1. No hay herencia ascendente, lateral ni propagación por accesos que otro miembro obtuvo en otro grupo.
- Ver una cartera no permite ejecutar acciones no otorgadas. Cambios de grupo se reflejan sin depender de permisos obsoletos del navegador.
- Un tercero autorizado crea para Fischer: creador real distinto, Nombre_Operador Fischer, RV ejecuta Fischer y RF exige una de las cuatro alternativas resueltas.
- Un ausente no es seleccionable; su ID enviado directamente se rechaza; si todos están ausentes hay un error explícito. Probar también cambio de disponibilidad entre abrir y confirmar.
- Inmediata/Manual solo se guardan y muestran: no alteran Tipo_Orden, firmas, estado ni ejecución.
- Propuestas anteriores conservan sus valores y muestran los nuevos datos como no informados cuando no es posible reconstruirlos con evidencia.

La siguiente etapa debe comenzar con la conciliación de solo lectura del ambiente de pruebas. No se propone dar de alta todavía a las 42 personas: hay datos y decisiones de configuración que deben resolverse primero.

---

## README anterior a la consolidacion

# Base de datos de OrdenesOnline.API

Desde el 9 de noviembre de 2026, consultar [Implementacion representantes 20261109.md](Implementacion%20representantes%2020261109.md) para el esquema extendido, actualización incremental, transición de carteras, importación y orden de activación. Los scripts no se ejecutan al iniciar el API.

## Instalacion inicial

1. Seleccionar una base SQL Server vacia para ConnectionStrings:DefaultConnection.
2. Ejecutar `Create OrdenesOnline.Api.sql`.
3. Ejecutar `Seed OrdenesOnline.Api.sql` para cargar el dataset inicial solicitado.

Create conserva tipos, longitudes y nulabilidad de las tablas suministradas,
agrega Token requerido por el API e integra las dos tablas actuales de DocuSign.
Crea todo en una transaccion y rechaza objetos existentes. No crea una base fisica
ni cambia DefaultConnection. No usarlo como actualizacion de una base con datos.

Seed conserva RepresentanteId=1 y RepresentanteId=33 mediante IDENTITY_INSERT.
Asocia 1 con 026775 y 33 con 006186. Puede repetirse; no reemplaza usuarios ni
contrasenas existentes y falla ante conflictos de ID/correo.

## Inventario utilizado por DefaultConnection

| Objeto | Uso en el API |
| --- | --- |
| Propuesta | Creacion, consulta y estado de propuestas |
| UserRepresentante | Representantes, login y cambio de contrasena |
| CodeRepresentante | Codigos de referencia para resolver la cartera en Opersab |
| Token | Recuperacion de contrasena y revision por token; solo guarda el hash |
| PropuestaDocuSign | Sobre vigente, firmas requeridas y estado del proveedor |
| PropuestaDocuSignFirmante | Destinatarios reales del sobre y estados de firma |
| RepresentanteGestor | Asignaciones explícitas de códigos de gestor; fuente del alcance nuevo |
| GrupoRepresentante / GrupoRepresentanteMiembro | Jerarquía, integrantes y permisos de carteras compartidas |
| RepresentantePerfilRenta | Perfil descriptivo y habilitación explícita de ejecución |
| ReglaResponsable / ReglaResponsableOpcion | Responsables por titular, renta y acción; versiones históricas |
| MotivoAusencia / RepresentanteAusencia | Motivos, intervalos de indisponibilidad y cancelaciones |
| RepresentanteConfiguracionAuditoria | Actor y cambios administrativos; no guarda contraseñas |
| usp_EncryptText / usp_DecryptText | Cifrado y descifrado con DATAWEB_KEY y DATAWEB_CERTIFICATE |
| usp_isValidRepresentantePassword | Validacion de login; devuelve IsValid y RepresentanteId |
| usp_updateRepresentantePassword | Cambio de contrasena utilizado por el repositorio |
| usp_getRepresentantePassword | Procedimiento suministrado; no tiene consumidor localizado en el API actual |

Se incluyen quince tablas (seis originales, ocho funcionales y una de auditoría administrativa) y cinco procedimientos. PasswordValidationResult es un
resultado sin clave de un procedimiento: no necesita una tabla propia.
TokenHash se guarda como CHAR(64), porque el servicio genera SHA-256 hexadecimal.
Type es VARCHAR(20) y CK_Token_Type permite solo proposal_review y password_reset.
Se conservan los defaults a cero, ambas FK, el indice unico de TokenHash y el
indice compuesto UserId/Type para sus consultas.

## Cifrado existente

Las definiciones recibidas abren DATAWEB_KEY mediante DATAWEB_CERTIFICATE.
Esos objetos criptograficos y su cadena de proteccion se provisionan/restauran
aparte; sus definiciones y respaldos no fueron suministrados. El Create incluye
los procedimientos reales, sin crear claves diferentes bajo el mismo nombre.
Los bytes del dataset solo sirven con la clave original: crear otra clave y otro
certificado con los mismos nombres no recupera esas contrasenas.
Por ello, validar login con el dataset requiere restaurar las claves originales
en el ambiente de destino. Con las claves disponibles, el cambio de contrasena
usa los procedimientos incluidos. Se conservan las firmas/longitudes recibidas:
correo VARCHAR(50), login password VARCHAR(100) y variable descifrada NVARCHAR(20).

## Dependencias de Opersab

ConnectionStrings:Opersab corresponde a otra base: Valores, clientes,
clientes_apoderados y clientes_bloqueos se consultan alli. No se recrean ni se
cargan desde este dataset. Los codigos 026775 y 006186 deben existir en ese ambiente
para que la resolucion de gestores/cartera encuentre clientes.

## Bases existentes

Create OrdenesOnline.Api.sql es la unica fuente del esquema de instalacion:
incluye las dos tablas de DocuSign y las restricciones para uno, dos o tres firmantes.
Las definiciones de instalacion estan consolidadas en ese archivo.
Para una base existente, comparar su esquema y aplicar solo los cambios necesarios;
el Create rechaza objetos existentes y no es un actualizador.

## DocuSign con tres titulares

El API selecciona la plantilla individual para un cliente individual, la plantilla
mancomunada actual para dos titulares y JointThreeTemplateId para tres titulares.
Todos reciben por WhatsApp su enlace al mismo sobre en paralelo.
La cuenta mancomunada requiere dos o tres filas en clientes_apoderados de Opersab,
con celulares validos y distintos una vez normalizados. Se conserva descli como
nombre compartido de la cuenta y el orden estable por celular de la integracion actual.

## Configuracion

Variable de entorno nueva, necesaria al enviar propuestas de tres titulares:

```text
DocuSign__JointThreeTemplateId=<GUID de la plantilla en la cuenta y ambiente configurados>
```

El tercer rol usa Titular3 por defecto. Se puede configurar mediante
DocuSign__JointThirdRole. Los dos primeros mantienen JointFirstRole y JointSecondRole.
En desarrollo, las claves equivalentes de User Secrets son DocuSign:JointThreeTemplateId
y DocuSign:JointThirdRole. Reiniciar el proceso/IIS despues de cambiar variables.
Sin la tercera plantilla los casos actuales de uno/dos firmantes siguen disponibles;
un caso de tres falla en la preparacion, antes de guardar la propuesta o crear un sobre.

No cambiar IntegrationKey, UserId, AccountId ni AuthServer para agregar una plantilla
de la misma cuenta y ambiente. Para Demo se conserva account-d.docusign.com.

## Plantilla

Tres destinatarios remotos, con roles Titular1, Titular2 y Titular3 (o los nombres
configurados), sin destinatarios adicionales. Cada uno tiene su boton nativo
AprobarTitularN y DeclinarTitularN, asignado a su destinatario y sin condiciones.
Para Titular3: AprobarTitular3 y DeclinarTitular3.

Mantener las etiquetas de texto de la plantilla de dos titulares:
TipoOperacion, Valor, Cantidad, Precio, Monto, Moneda, Vigencia, Mercado,
NombreRepresentante, NombreCuenta y CodigoCuenta. El API comprueba las etiquetas
y roles contra DocuSign antes de crear el sobre; no requiere IDs de destinatario fijos.

## Base instalada

Para una instalacion nueva usar Create OrdenesOnline.Api.sql, que ya incluye tres titulares.
En una base existente verificar las restricciones de FirmasRequeridas (1, 2, 3) y
Funcion (Cliente, Titular1, Titular2, Titular3) contra el Create antes de desplegar.
El API no modifica automaticamente el esquema ni recrea tablas al iniciar.

## Estados

Con una o dos firmas de tres, la propuesta sigue Enviado y no admite Ingresado.
Con las tres firmas confirmadas se muestra Firmado y se habilita Marcar ingresado.
El rechazo de cualquier titular termina en Cancelado; eventos posteriores no reabren
la propuesta. El documento se descarga a pedido solo con el sobre completed y todas las firmas.

## Verificacion local

Las pruebas SQL opt-in crean y eliminan solo bases temporales de LocalDB.
Comprueban el Create consolidado, repeticion del seed, IDs/asociaciones, tokens,
procedimientos con claves efimeras de prueba y el flujo DocuSign de uno/dos/tres.
No demuestran que los bytes cifrados del dataset sean portables sin las claves
originales. No se ejecutan estos scripts sobre el servidor de pruebas al compilar.

## DocuSign: descarga directa (2026-10-29)

FechaCambioEstadoUtc reemplaza FechaEstadoUtc y conserva su significado: la
fecha UTC de statusChangedDateTime informada por DocuSign, no la hora de descarga
ni la hora local de recepcion del webhook.

PropuestaDocuSign ya no contiene EstadoDescarga, UbicacionArchivo, Sha256Archivo,
FechaDescargaUtc, IntentosDescarga ni UltimoError. Se retiran tambien sus defaults,
checks e indice de descargas. Firmantes, firmas, IDs y estados del sobre se conservan.
No hay worker ni ruta SignedDocumentsPath. Los archivos antiguos no se eliminan.

El esquema final ya esta integrado en Create OrdenesOnline.Api.sql: una instalacion
nueva crea directamente FechaCambioEstadoUtc y no crea las columnas de archivado.
Database contiene Create y Seed, el Update incremental de representantes, los scripts de preparación de asignaciones y el provisionamiento explícito del administrador.
`Prepare RepresentanteGestor desde CodeRepresentante.sql` solo infiere gestores desde las cuentas legadas; no compara con Excel.
`Prepare RepresentanteGestor desde Excel.sql` es una plantilla para `RepresentantesImport --prepare-gestores`: genera conciliación en ambos sentidos y SQL con Aplicar=0, excepciones identificadas y bloqueo ante cualquier pendiente no exceptuado. Solo asigna gestores a usuarios existentes; las altas se resuelven por separado. Ver `Implementacion representantes 20261109.md`.
El Create es exclusivamente para una base vacia, no actualiza una base instalada.
El API tampoco modifica automaticamente el esquema al compilar ni al iniciar.

Master y jerarquía (2026-11-10): ver `Master oficinas y reglas 20261110.md`.
Para una instalación que ya aplicó el esquema previo, `Update 20261110 Consulta global representantes.sql` añade el campo de consulta global; `Configurar Master representantes.sql` prepara la membresía de personas verificadas con Aplicar=0. El Create y el Update 20261109 actuales ya incluyen el campo.
La importación integral interpreta G=Oficina, H=Subgrupo y prepara Master → oficinas → subgrupos. Los títulos Asesor/Operador son descriptivos; las cuatro reglas de envío determinan las opciones permitidas.
