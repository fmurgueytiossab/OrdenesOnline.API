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

`ConnectionStrings__REPLISAB` apunta a la réplica y alimenta las consultas existentes de clientes, carteras, valores, firmantes y seguimiento. `ConnectionStrings__OPERSAB` apunta a la base operativa y se usa para consultar y guardar los contactos de **Mis clientes**. La cuenta SQL de OPERSAB necesita lectura en `dbo.clientes` y `dbo.clientes_apoderados`, y permiso de actualización en `dbo.clientes.emailcli`, `dbo.clientes.nucel` y `dbo.clientes_apoderados.nucel`. `ConnectionStrings__DefaultConnection` mantiene DATAWEB para autenticación, configuración y propuestas.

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

En la solicitud de actualización, omitir `correos` o `celular` conserva ese campo. `correos: []` limpia la lista y `celular` con `numero: ""` limpia el celular principal. En una cuenta mancomunada, `celularesFirmantes` contiene únicamente los cambios enviados, cada uno con `item`, `tipoApo` y `celular`. El guardado identifica la fila por `cosabcli`, `item` y `tipo_apo`. La revisión incluye los contactos de los firmantes.

Cada guardado que cambia algún dato genera una fila `contacto-cliente` en `dbo.RepresentanteConfiguracionAuditoria` de DATAWEB. La fila registra el representante, el código de cliente y la fecha UTC. El JSON guarda las columnas cambiadas y, cuando corresponde, `item` y `tipoApo` de los firmantes editados. Los correos y celulares se guardan como parte del contacto en OPERSAB.

Los correos nuevos o modificados se validan individualmente. La API consulta el DNS configurado en el servidor para comprobar que el dominio tenga una ruta de correo. La comprobación del buzón individual requiere confirmación del destinatario.

El editor reconoce los prefijos internacionales y las variantes de OPERSAB `051`, `51` y `511` con un celular peruano de nueve dígitos. Para `511` seguido de un móvil antiguo de Lima o Callao de ocho dígitos, ofrece una conversión por confirmar basada en el [cambio de numeración de 2008](https://www.regionpiura.gob.pe/documentos/aumento_digito.pdf#page=1). El valor original sigue visible en el editor y la conversión se aplica cuando el representante guarda el cambio.

La firma por WhatsApp admite celulares extranjeros registrados con su prefijo internacional (`+` o `00`). Cada destinatario se envía a DocuSign con su código de país y número nacional. **Nueva orden** muestra el nombre completo y el celular de cada firmante a partir de REPLISAB. Una edición en OPERSAB debe estar disponible en la réplica antes de utilizarla en una propuesta.

## Saldos y tenencia referencial para órdenes BVL

En **Nueva orden**, las compras y ventas en BVL muestran los saldos de cuenta corriente en soles y dólares. En Venta, al confirmar el instrumento también se muestra su tenencia estimada y se puede actualizar la consulta. Las rutas `GET /api/Cliente/{cosabcli}/saldos-bvl` y `GET /api/Cliente/{cosabcli}/tenencia-bvl?instrumento=VOLCABC1` validan el alcance de cartera y consultan con el día de Lima. La ruta de saldo por moneda sigue disponible para consumidores existentes.

Los saldos leen OPERSAB para la empresa `019` y usan `dbo.fn_getSaldoCta`, la función que alimenta `sdomn` y `sdome` en `dbo.usp_ctacte_saldos`. Cada saldo conserva su moneda y su signo contable.

La base de tenencia reproduce `dbn_tendisp` de `dbo.usp_val_tenencia_por_cliente_new` para acciones y de `dbo.usp_val_tenencia_bonos_basico` para bonos del catálogo BVL. La consulta se acota al instrumento seleccionado y a la custodia CAVALI (`comer = '01'`). Añade las compras y resta las ventas ejecutadas de `dbo.elex_rueda_2_tmp` para el día de Lima. Usa `dbo.asignacion` y `dbo.movval` para descontar las porciones de la ejecución ya contabilizadas en la base. La lectura de ELEX y de los movimientos se hace en una sola consulta en OPERSAB operativo.

La cuenta SQL de OPERSAB requiere lectura de `dbo.clientes`, `dbo.parini`, `dbo.valores`, `dbo.movval`, `dbo.trnval`, `dbo.asignacion` y `dbo.elex_rueda_2_tmp`, además de permiso para invocar `dbo.fn_getSaldoCta`. Los valores mostrados son informativos.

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

## Auditoría de firma y acceso

`dbo.PropuestaDocuSignEvento` registra los cambios de estado de cada sobre y firmante. `dbo.RepresentanteAccesoAuditoria` registra los intentos de inicio de sesión y las recuperaciones de contraseña completadas en el portal Representantes. Ambos historiales comienzan al publicar la API actualizada.

Se retiró la ruta de descarga de documentos firmados. El envío de sobres, las firmas y el seguimiento de estado continúan a través de DocuSign.

Para la copia existente de DATAWEB en Test, aplicar el Update consolidado antes de publicar la API. [Actualización de DATAWEB](Database/README.md#actualizar-una-copia-de-dataweb-restaurada-en-test)
