# OrdenesOnline.API

API ASP.NET Core para autenticación de representantes, consulta de valores y creación de propuestas.

## Base de datos

El esquema de `DefaultConnection`, su dataset inicial y las dependencias de cifrado/Opersab estan documentados en [Database/README.md](Database/README.md). Para una instalacion nueva usar `Database/Create OrdenesOnline.Api.sql` y despues `Database/Seed OrdenesOnline.Api.sql`.

## Organización

Los controladores se agrupan por capacidad dentro de `OrdenesOnline-API/Features`:

```text
Features/
  Authentication/
  PasswordRecovery/
  Propuestas/
  Valores/
```

Las rutas públicas existentes se mantienen para no romper al frontend:

- `POST /api/Representante/login`
- `POST /api/Representante/update-password`
- `GET /api/Representante/me`
- `POST /api/Email/send-validation`
- `GET /api/Email/validate`
- `POST /api/Propuesta`
- `POST /api/PropuestaCliente`
- `POST /api/PropuestaCliente/revision/validar`
- `POST /api/PropuestaCliente/revision`
- `GET /api/Valor`

Los errores utilizan `ProblemDetails`. Login inválido devuelve `401`, validación incorrecta devuelve `400`, autorización insuficiente devuelve `403` y la creación de una propuesta devuelve `201`.

`POST /api/PropuestaCliente` conserva la validación del representante y del código de cliente. Solo acepta `BVL`, `Canaccord Renta4` o `Pershing` en `mercado`; después de guardar, genera un token de revisión y envía al `correoCliente` un resumen de la operación con el enlace correspondiente. Este flujo no utiliza Zapier.

## Configuración local

Los secretos no deben guardarse en `appsettings*.json`. Para desarrollo se usa el Secret Manager asociado al proyecto:

```powershell
dotnet user-secrets set "Jwt:Key" "<clave-de-al-menos-32-bytes>" --project OrdenesOnline-API
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "<cadena>" --project OrdenesOnline-API
dotnet user-secrets set "ConnectionStrings:REPLISAB" "<cadena de lectura>" --project OrdenesOnline-API
dotnet user-secrets set "ConnectionStrings:OPERSAB" "<cadena de contactos>" --project OrdenesOnline-API
dotnet user-secrets set "App:ZapierWebhookUrl" "<url>" --project OrdenesOnline-API
dotnet user-secrets set "Email:From" "<correo>" --project OrdenesOnline-API
dotnet user-secrets set "Email:User" "<usuario>" --project OrdenesOnline-API
dotnet user-secrets set "Email:Pass" "<contraseña>" --project OrdenesOnline-API
```

Test y Producción deben recibir secretos desde el sistema de despliegue. En variables de entorno, ASP.NET Core representa `:` mediante `__`, por ejemplo:

```text
Jwt__Key
ConnectionStrings__DefaultConnection
ConnectionStrings__REPLISAB
ConnectionStrings__OPERSAB
App__ZapierWebhookUrl
App__ClientesFrontendUrl
Email__From
Email__User
Email__Pass
```

Las credenciales que estuvieron versionadas deben rotarse aunque ya no aparezcan en los archivos actuales, porque siguen existiendo en el historial de Git.

`ConnectionStrings__REPLISAB` apunta a la réplica y alimenta las consultas existentes de clientes, carteras, valores, firmantes y seguimiento. `ConnectionStrings__OPERSAB` apunta a la base operativa y se usa para consultar y guardar los contactos de **Mis clientes**. Para ese módulo la cuenta SQL necesita lectura en `dbo.clientes` y permiso de actualización en `emailcli` y `nucel`. `ConnectionStrings__DefaultConnection` mantiene DATAWEB para autenticación, configuración y propuestas.

## Mis clientes

Disponible en `/Clientes/mis-clientes` para representantes activos. La consulta está paginada y admite buscar por nombre, apellido o código. Para los clientes naturales se muestran `nombres`, `apepat` y `apemat`. Las cuentas con `fg_mancomunado` en `S` o `M` muestran `descli`.

| Método | Ruta | Uso |
| --- | --- | --- |
| GET | `/api/Cliente/mis-clientes` | Consulta paginada con `q`, `page` y `pageSize` |
| GET | `/api/Cliente/mis-clientes/paises-telefono` | Países y territorios con prefijo internacional |
| POST | `/api/Cliente/mis-clientes/{cosabcli}/contacto` | Actualiza `correos`, `celular` o ambos con la `revision` vigente |

El módulo toma los `CodigoGestor` activos del representante en `dbo.RepresentanteGestor` de DATAWEB. Consulta `dbo.clientes` en OPERSAB por `gestor` y excluye a los clientes con `estado = '9'`. La API vuelve a comprobar la asignación y el estado del cliente al guardar. Una revisión antigua devuelve `409`.

Los administradores pueden asignar y retirar varios códigos de gestor desde **Gestión de representantes**. Los códigos retirados se marcan como inactivos en `dbo.RepresentanteGestor`.

`dbo.clientes.emailcli` guarda la lista separada por `;` y admite 400 caracteres. `dbo.clientes.nucel` guarda un solo celular principal en formato internacional y admite 15 caracteres incluido `+`. El formulario acepta el número local con su país y también entradas internacionales como `001…` o `+001…` para el prefijo `+1`. Si el resultado supera el límite de `nucel`, la API muestra un error y conserva el valor existente. Se normalizan los celulares editados. Los datos históricos conservan sus valores hasta que se guarden cambios en el contacto correspondiente.

En la solicitud de actualización, omitir `correos` o `celular` conserva ese campo. `correos: []` limpia la lista y `celular` con `numero: ""` limpia el celular. Los contactos de cuentas mancomunadas se guardan en la misma fila de `dbo.clientes`.

Los correos nuevos o modificados se validan individualmente. La API consulta el DNS configurado en el servidor para comprobar que el dominio tenga una ruta de correo. La comprobación del buzón individual requiere confirmación del destinatario.

El editor reconoce los prefijos internacionales y las variantes de OPERSAB `051`, `51` y `511` con un celular peruano de nueve dígitos. Para `511` seguido de un móvil antiguo de Lima o Callao de ocho dígitos, ofrece una conversión por confirmar basada en el [cambio de numeración de 2008](https://www.regionpiura.gob.pe/documentos/aumento_digito.pdf#page=1). El valor original sigue visible en el editor y la conversión se aplica cuando el representante guarda el cambio.

La firma por WhatsApp admite celulares extranjeros registrados con su prefijo internacional (`+` o `00`). Cada destinatario se envía a DocuSign con su código de país y número nacional. Los contactos de firmantes se consultan en REPLISAB, por lo que una edición en OPERSAB debe estar disponible en la réplica antes de utilizarla en una propuesta.

## Tokens

- Los access tokens tienen audiencia `ClientesFrontend`, propósito `access` y duración configurable.
- Los tokens de recuperación y revisión son valores aleatorios opacos. Solo su hash SHA-256 se guarda en `dbo.Token`.
- `Type` separa los propósitos `password_reset` y `proposal_review`, por lo que un token no puede utilizarse en el otro flujo.
- Los tokens expiran, pueden revocarse y solo pueden consumirse una vez.
- El token de revisión relaciona internamente `UserId` y `PropuestaId`; esos identificadores no se incluyen en la URL.

Los tiempos se configuran mediante `ActionTokens:PasswordResetMinutes` y `ActionTokens:ProposalReviewMinutes`. La tabla `Token` esta incluida en `Database/Create OrdenesOnline.Api.sql`; para instalaciones existentes revisar el esquema antes de aplicar cambios.

En el modelo actual, `Token.UserId` identifica al representante autenticado que creó la propuesta y referencia `UserRepresentante.RepresentanteId`. El cliente demuestra autorización mediante la posesión del enlace enviado a su correo. Si posteriormente los clientes tienen una cuenta autenticada propia, este campo debe relacionarse con el identificador real del cliente y el backend debe comparar esa identidad; esa comparación no debe delegarse al frontend.

La página de revisión extrae el token de la URL y lo envía en el cuerpo de `POST /api/PropuestaCliente/revision/validar`. Para responder, envía el mismo token y `Aceptado` o `Cancelado` a `POST /api/PropuestaCliente/revision`. El backend cambia `propuesta.Estado` y consume el token en una sola transacción.

## Verificación

```powershell
dotnet restore OrdenesOnline-API/OrdenesOnline-API.slnx
dotnet build OrdenesOnline-API/OrdenesOnline-API.slnx --no-restore
dotnet test OrdenesOnline.Tests/OrdenesOnline.Tests.csproj --no-restore
dotnet list OrdenesOnline-API/OrdenesOnline-API.slnx package --vulnerable --include-transitive
```

## PDF firmado de DocuSign

GET /api/Propuesta/{propuestaId}/documento requiere Authorization: Bearer <JWT>.
Devuelve application/pdf con Content-Disposition: attachment y nombre
Propuesta-{propuestaId}.pdf. El cliente pertenece a la cartera actual del
representante, el sobre debe ser el vigente de la cuenta configurada, estar
completed y tener todas las firmas completas. Se consulta tambien el estado
actual en DocuSign antes de obtener documents/combined?certificate=true.
Referencia del proveedor: https://www.docusign.com/blog/developers/dsdev-common-api-tasks-downloading-documents

La solicitud mantiene el PDF solo en memoria (limite 50 MB y 45 segundos para
la descarga), valida su cabecera y lo devuelve al navegador sin guardarlo en
disco ni actualizar tablas. Las respuestas indican no almacenar en cache.
Cada clic depende de la disponibilidad y retencion del documento en DocuSign.

- 401: JWT ausente/invalido o representante inexistente.
- 404: propuesta/documento no encontrado o fuera de la cartera autorizada.
- 409: sobre sin completar o sin todas las firmas.
- 502: fallo de DocuSign, PDF invalido, limite de tamano o timeout de descarga.

El frontend debe solicitar un Blob enviando el JWT y disparar la descarga con
un enlace temporal; abrir la URL en una pestaña no agrega el Bearer token.
No se modifico el frontend en este cambio.

Se retiro el archivado automatico, sus columnas y SignedDocumentsPath.
El esquema final esta consolidado en Database/Create OrdenesOnline.Api.sql,
seguido de Database/Seed OrdenesOnline.Api.sql para una instalacion nueva.
El Create requiere una base vacia y no actualiza bases existentes; ver Database/README.md.
