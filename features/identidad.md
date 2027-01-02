---
title: "Identidad e ingreso"
icon: "key-round"
description: "Cuentas, códigos, Google, invitaciones y sesiones."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/identidad/index) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Una persona tiene una sola cuenta global, sin contraseña: entra con un código por correo o por WhatsApp, o con Google. Con ella usa dos accesos que no se mezclan, como persona (`consumer`, su espacio Personal) y como empresa (`business`, cada organización), más `platform` para los operadores. Esta ficha cuenta el ingreso, el registro, la cuenta, las invitaciones, la recuperación y la baja. Cómo se usa: [manual de Identidad](/manual/identidad/index). El modelo de accesos está en [multitenancy.md §2–§3](/architecture/multitenancy#2-quiénes-entran).

## El recorrido de un ingreso

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Elige entrar como persona o como empresa"] --> B["Escribe su correo o su teléfono"]
  A --> C["Elige Google"]
  B --> D["Recibe un código y lo escribe"]
  D --> E["Se comprueba que su cuenta esté activa"]
  C --> E
  E --> F["Como persona, abre su espacio"]
  E --> G["Como empresa, abre la última organización que usó"]
```

**Por ejemplo:** alguien entra como empresa con su correo. Si ese correo no tiene cuenta ni una invitación, la pantalla se lo dice ahí mismo y no sale ningún código. Si tiene, le llega el código y entra a su organización. Si no está en ninguna, no entra como empresa. Para ver lo suyo como persona cambia de perfil, sin pedir otro código.

## Ingreso

- **Corrección del código.** En el ingreso y el registro, tocá una casilla y escribí otra cifra para reemplazarla. Borrar deja esa casilla vacía y pegar el código completo reemplaza todas. `OtpInput` conserva las posiciones en la pantalla y entrega al formulario solo las cifras. `AuthCodeStep` exige el código completo antes de verificarlo. [Cómo entrar](/manual/identidad/entrar).

- **Formas de entrar:** código de un solo uso al correo, código por un canal de teléfono disponible (lo aporta el módulo WhatsApp por `ILoginCodeChannel`) o Google. `GET /api/auth/methods` dice qué canales hay; un canal apagado no se ofrece ni sirve para entrar.
- **El código** (`POST /api/auth/login-code` y `/verify`): largo, vigencia, intentos, espera para reenviar y pedidos por destino salen de `LoginCodeOptions`; además hay un límite por IP. Cada propósito (`LoginCodePurpose`: ingreso, alta personal, alta de empresa, verificar un método) tiene sus códigos, que no se intercambian. Un código de un teléfono queda ligado a la cuenta que lo pidió (`RequestedByUserId`): si el número cambia de dueño, no prueba la otra cuenta.
- **Las pantallas dicen si hay cuenta** ([ADR 0043](/decisions/0043-las-pantallas-dicen-si-hay-cuenta)): un correo o teléfono sin cuenta responde 400 `Auth.LoginCode.AccountNotFound` / `PhoneAccountNotFound` en su campo, sin emitir código ni avisar a nadie. Un operador recibe el mismo trato que cualquiera hasta probar su identidad.
- **Google** (`ExternalLoginService`, `GoogleAccountResolver`): entra por el subject ya vinculado o, si no lo hay, a la cuenta que tiene ese correo verificado como método Email, y le suma el método Google. Nunca se asocia a un correo sin verificar (`Auth.ExternalLogin.EmailNotVerified`). Desde Ingreso, sin cuenta, responde `Auth.Google.AccountNotFound`; solo Registro crea cuentas con Google. Importa nombre y apellido (`GoogleProfileWriter`) solo en las partes vacías.
- **Estados de la cuenta:** bloqueada, 429 `Identity.Account.LockedOut` (solo frena los códigos); suspendida, 403 `Identity.Account.Suspended`; con la baja pedida, 403 `Identity.Account.PendingDeletion` con la fecha y la prueba para cancelar ([Baja](#baja-de-la-cuenta)).
- **El bloqueo no se usa contra otro:** el bloqueo de Identity (`LoginCodeOptions.LockoutMaxFailedAttempts` y `LockoutMinutes`) suma solo un código equivocado contra un código activo del destino (`LoginCodeAttemptVerifier`). Con la cuenta bloqueada, un código correcto responde lo mismo sin gastarse. Google no mira el bloqueo y lo pone en cero (`GoogleAccountGuard`). Queda el riesgo de que alguien gaste códigos ajenos; cada pedido le llega al dueño, y Google es su salida.
- **Con una invitación pendiente** ([ADR 0047](/decisions/0047-el-ingreso-acepta-la-invitacion)): un destino sin cuenta pero con una invitación vigente puede pedir el código por las dos puertas; al verificarlo se crea la cuenta si falta y se aceptan todas sus invitaciones vigentes en la misma transacción ([Invitaciones](#invitaciones)).
- **Qué organización se abre:** como empresa se exige una membresía activa en una organización activa. Se elige la última usada (`LastBusinessTenantId`), si no la de alta más antigua y, ante empate, por nombre (`AccessSwitchPolicy`). Sin membresía activa: `Tenancy.Access.NotMember` o el estado de la membresía o de la organización. El tenant sale solo del claim `tenant_id`, nunca del host.
- **Operadores:** una cuenta que no es operadora y pide `access=platform` recibe 403 `Tenancy.Access.Wrong`. Un operador que entra por una puerta pública recibe `Tenancy.Access.PlatformOnly`, sin cookie pública. El operador entra a Plataforma con un segundo factor: ver [Plataforma](/features/plataforma).
- **Retorno fijo después del código:** `POST /api/auth/login-code/verify` acepta `access` solo con dos retornos literales, `/` con `consumer` y `/org` con `business`; cualquier otra combinación da 400 antes de gastar el código. Sirve para «Registro con número ocupado → Ingresar», sin guardar el teléfono en el navegador. Los dos campos se leen sin normalizar (`RawText`).
- **Auditoría del ingreso:** `LoginAudit` guarda método, instante, la cuenta si se conoce y el código estable del error; nunca el código, la dirección, la IP ni el user agent. Los cambios de métodos y la baja dejan además un `SecurityEvent`.

## Sesiones

**Qué pasa con lo que no se guardó si la sesión se cierra:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["La sesión se cierra"] -->|"No hay nada sin guardar"| X["Va al ingreso"]
  A -->|"Hay algo sin guardar"| B["La pantalla queda: «Tu sesión se cerró»"]
  B -->|"Salir sin guardar"| X
  B -->|"Ingresa en otra pestaña"| C["¿Es la misma cuenta?"]
  C -->|"No, o ya no puede entrar ahí"| B
  C -->|"Sí"| D["Sigue donde estaba; si un guardado esperaba, se envía"]
```

- **Dos cookies** ([ADR 0044](/decisions/0044-sesion-de-plataforma-aparte)): `Identity.Application` para persona y empresa, `Identity.Platform` para Plataforma. Las dos son HttpOnly, Secure, SameSite Lax, con duración de `SessionLifetimeOptions` y renovación deslizante, y validan el security stamp. Permiten usar Plataforma con una cuenta y persona o empresa con otra en el mismo navegador. `/connect/authorize` lee solo la del acceso pedido.
- **Cambiar de perfil** reutiliza la cookie pública: el servidor emite tokens nuevos para el acceso elegido, sin pedir otro código.
- **Al recargar,** cada pestaña pide el acceso y la organización que tenía (`auth/recoveryAccess.ts` del front, que guarda solo el id). Si esa organización ya no se puede abrir, la elige el servidor, como al ingresar.
- **Una sesión de empresa recuerda con qué datos entró** (E10-H): su token lleva `tenant_revision`, un número que sube cada vez que los datos de la organización terminan de mudarse. Si nunca se mudaron, es 0 y no va. Renovar el token lo conserva; solo volver a entrar o cambiar de perfil toma el vigente. Así, una pantalla de antes no guarda aunque su `version` coincida por azar: recibe `Tenancy.Tenant.ReloadRequired` ([contrato](/features/contrato-http#la-organización-no-está-disponible)). También viaja en el token de identidad, para que el front lo compare al volver a ingresar desde otra pestaña. Los avisos en vivo abiertos con el anterior se cierran.
- **Personal nace al elegirlo:** recuperar la sesión en silencio (`prompt=none&access=consumer`) no crea el espacio Personal y devuelve `login_required`; elegir Personal a mano sí lo crea (`PersonalSpaceProvisioner`).
- **Subdominios:** desde una página pública el cliente `web` vuelve al callback y a la renovación silenciosa de ese subdominio. `SubdomainApplicationManager` valida los retornos dinámicos contra una organización activa con página publicada; el issuer queda fijo.
- **Salir** cierra la sesión del lado del token de salida y avisa a las otras pestañas de ese lado del navegador por `BroadcastChannel` (`auth/signOutChannel.ts` del front). En KAN-739, `identity.ClosedBrowserSessions` guarda solo el hash del identificador de sesión y las fechas de cierre y vencimiento. El cierre cubre la vida máxima admitida de una cookie (90 días) más un día de margen por renovaciones en curso, aunque otra réplica ya emita cookies más cortas. Después, `IdentityRetentionJob` elimina el registro. Salir y crear una autorización toman el mismo lock consultivo de la sesión, así que otra pestaña, una página pública que no escucha el canal o una copia de la cookie no reabren esa sesión, ni la pública ni la de Plataforma; el sello no cambia y los demás dispositivos siguen conectados (ADR 0044). Lo prueba `BrowserSessionAuthorizationTests`. Cerrar sesiones desde Plataforma y la baja revocan las dos cookies y todos los tokens de la cuenta objetivo, sin tocar otra cuenta abierta en el navegador.
- **Si la sesión termina con algo sin guardar,** la pantalla no se va (decisión del usuario del 2026-12-25). Aparece «Tu sesión se cerró», con «Ingresar de nuevo», que abre el ingreso en otra pestaña, y «Salir sin guardar». Al volver a ingresar la misma cuenta, lo que se estaba enviando sigue solo y una única vez, con su misma `Idempotency-Key`. Con otra cuenta no sigue. La pestaña pide su propia sesión con la cookie, como al recargar, para el mismo acceso y la misma organización: entre pestañas viaja qué cuenta ingresó, nunca un token. Vale para toda pantalla que pregunta «¿Salir sin guardar?», y para lo escrito sin mandar en un chat, en la caja del Asistente y en «Cargar teléfonos» (`auth/sessionHold.ts` y `useUnsavedWork` del front). Mientras espera, lo que se estaba escribiendo queda a la vista en ese equipo, también si la sesión la cerró Plataforma. Sin nada sin guardar, va directo al ingreso.

## Registro

**Cómo se registra una persona:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Escribe correo o teléfono y acepta los términos"]
  A -->|"Ocupado o alta cerrada"| X["Se avisa y no sale ningún código"]
  A -->|"Está libre"| B["Recibe un código y lo escribe"]
  B --> C["Se crean juntos la cuenta y su espacio Personal"]
  C --> D["Entra como persona"]
```

**Cómo se registra una empresa:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Acepta los términos y verifica su correo o teléfono"]
  A -->|"No tenía cuenta"| B["Se crea la cuenta, sin espacio Personal"]
  A -->|"Ya tenía cuenta"| C["Se usa esa misma cuenta"]
  B --> D["Carga organización, dirección y primera empresa"]
  C --> D
  D --> E["Se crea todo junto y queda como Dueño"]
```

- **Persona** (`POST /api/auth/signup` y `/verify`, `AccountService`): crea en una sola transacción la cuenta, un método verificado, el espacio Personal, su membresía y la aceptación legal. Pide solo el destino y `acceptedTerms: true` (sin eso, 400 `Validation.Failed` en `acceptedTerms`); nombre y apellido se cargan después. `PlatformSettings.ConsumerSignup = Closed` responde `Auth.Signup.Closed`.
- **Destino ocupado:** un correo o teléfono verificado de otra cuenta responde 400 `Auth.Signup.EmailTaken` / `PhoneTaken` sin emitir código.
- **Google desde Registro:** el front pide un token en `GET /api/auth/external/google/antiforgery` y envía un formulario `POST /api/auth/external/google` con `acceptedTerms: true`; un enlace armado por otro sitio no puede registrar la aceptación.
- **Empresa** (`POST /api/auth/business-signup`, `/code` y `/verify`, `BusinessSignupService`): sirve para una cuenta nueva o existente, también con el alta personal cerrada. Exige la casilla legal, un slug disponible y el nombre de la primera empresa (CUIT opcional). Respeta `BusinessSignup` y `MaxOwnedOrganizations` de `PlatformSettings` y puede dejar la organización pendiente de aprobación. `TenantProvisioner` la crea de forma idempotente, con el creador como Dueño y Administrador de la primera empresa, y sin espacio Personal. Una persona nunca crea empresas desde su acceso (`Tenancy.Access.ConsumerCannotCreateBusiness`).
- **Preferencias:** cultura, zona y moneda de la organización salen de los catálogos de referencia; el registro puede mandar la cultura y la zona del navegador como datos ocultos (`UserCultureResolver`).

## Métodos de ingreso

**Cómo se agrega un correo o teléfono y se elige el principal:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["En Mi cuenta agrega un correo o teléfono"]
  A -->|"Es de otra cuenta"| X["Se avisa en el campo y no sale código"]
  A -->|"Está libre"| B["Recibe un código en ese destino"]
  B -->|"Lo escribe bien"| C["Queda verificado y se avisa a los otros"]
  C -->|"Si quiere"| D["Lo elige como principal"]
```

**Cómo se quita un método de ingreso:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Elige quitar un método"]
  A -->|"Es el último, o el último propio"| X["409: no se quita"]
  A -->|"Si no es ninguno de esos"| B["Se quita; si era el principal, pasa a otro"]
  B --> C["Se avisa a los otros métodos"]
```

- **Una sola fuente:** `identity.LoginMethods` (`Type` Email, Phone o Google; `Value`; `IsPrimary`; `VerifiedAtUtc`; `ManagedByTenantId`; `InvitationOriginTenantId`). Un método verificado es único en todo el sistema por (`Type`, `Value`); uno pendiente, solo dentro de su cuenta. En Google, `Value` es el subject y `ContactEmail` el correo para mostrar y avisar. `AspNetUsers.Email` y `PhoneNumber` son copias del principal, sin unicidad ni uso para buscar. Ciclo de vida: [ADR 0033](/decisions/0033-metodos-de-ingreso).
- **Método propio:** el que no es administrado por una organización y no nació de una invitación (`LoginMethod.IsPersonalBackup`). Una cuenta sin un método propio disponible ve el aviso «Agregá un correo personal o tu WhatsApp…» en la [campana](/features/notificaciones) y al aceptar una invitación (`needsPersonalLoginMethod`).
- **Correos administrados:** cuando una organización verifica su dominio por TXT, los métodos Email y Google con correo de ese dominio quedan con `ManagedByTenantId`; no crea membresías.

| Situación | Qué pasa |
|---|---|
| membresía activa en esa organización | el método sirve para entrar |
| membresía terminada | no abre la cuenta por código, Google ni las altas (`Auth.ExternalLogin.Failed`, `Auth.LoginCode.Invalid`); se avisa por los otros métodos |
| invitación vigente de esa misma organización | lo rehabilita al activar de nuevo la membresía |
| dominio retirado | no se asocian métodos nuevos; los actuales siguen administrados |
| cuenta de un operador | sus métodos no quedan administrados mientras sea operador ([ADR 0042](/decisions/0042-operadores-de-plataforma)) |

- **Disponibilidad:** `LoginMethodAvailabilityPolicy` decide qué método sirve para entrar o de respaldo: verificado, con canal prendido y, si es administrado, con la membresía activa.

## Mi cuenta

- **Sin código de confirmación** ([ADR 0045](/decisions/0045-mi-cuenta-sin-codigo-de-confirmacion)): con la sesión iniciada se suma un correo o un teléfono, se vincula Google, se elige el principal, se quita un método y se pide la baja. Cada método nuevo se activa solo con su propio código; Google, con OAuth.

| Operación | Ruta |
|---|---|
| Perfil y su versión | `GET/PUT /api/me` |
| Listar y agregar correo o teléfono | `GET/POST /api/me/login-methods` |
| Enviar y verificar el código del método | `POST /api/me/login-methods/{id}/code`, `POST /api/me/login-methods/{id}/verify` |
| Elegir principal y quitar | `PUT /api/me/login-methods/{id}/primary`, `DELETE /api/me/login-methods/{id}` |
| Vincular Google | `POST /api/me/external/google` (antiforgery; vuelve a `/cuenta`) |
| Pedir la baja | `POST /api/me/deletion` |

- **Errores de métodos** (`LoginMethodErrors`): un destino verificado de otra cuenta, 400 `Identity.LoginMethod.AlreadyUsed` / `PhoneAlreadyUsed`, sin pendiente, código ni aviso al dueño; uno propio ya verificado, `AlreadyVerified`; quitar el último disponible, 409 `LastMethod`; quitar el último propio cuando quedan solo administrados, 409 `LastPersonalMethod`; un Google ajeno, 409 `Identity.Google.AlreadyUsed`.
- **Pendientes ajenos:** pedir un código no saca la reserva pendiente de otra cuenta. Al probar la posesión se retiran todos los pendientes ajenos del mismo tipo y valor, en la misma transacción.
- **Avisos:** agregar, quitar o cambiar el principal avisa a los otros destinos disponibles, sin repetir (`LoginMethodNotifier`, `AccountNoticeIssuer`, por el outbox). Si una cuenta verifica un correo o pasa a tener uno principal, el núcleo lo señala en el mismo guardado (`INoticeRecipientObserver`), y el módulo que tenía un aviso esperándola lo retoma.
- **Perfil:** nombre y apellido opcionales y separados (`TextLimits.FirstName`, `LastName`); `ApplicationUser` deriva `DisplayName` en un solo lugar ([ADR 0046](/decisions/0046-nombre-y-apellido)). `PUT /api/me` recibe nombre, apellido, cultura, zona y `version`.
- **Versión del perfil:** el perfil lleva su propia columna `ProfileVersion`, porque la fila de la cuenta cambia por otras escrituras y su `xmin` daría un 409 falso. La sube cada guardado del perfil y Google cuando completa una parte vacía. Una versión vieja da 409 ([Dos personas a la vez](/rules/concurrencia)).
- **Lo que trae `/api/me`:** el `email` del perfil activo (en una organización, su correo administrado y si no el principal), `maskedPrimaryPhone` (solo el teléfono principal verificado, tapado con `PersonalDataMask.Phone`), los accesos, los documentos legales pendientes y `effectivePermissions` con `organization`, `companies` y `platform` (este último solo con `access=platform`). Lo arma `ProfileSnapshotBuilder`, con los permisos en `ProfileEffectivePermissionsBuilder`. Leerlo no crea Personal.
- **Chats de WhatsApp:** en el acceso personal, Mi cuenta permite vincular un chat existente de WhatsApp; ver [WhatsApp](/features/whatsapp).
- **Exportar mis datos** en [Mi cuenta](/manual/identidad/mi-cuenta#exportar-mis-datos). Personal y Empresa piden la misma copia de su propia cuenta. Plataforma, credenciales técnicas y asistentes no pueden pedirla ni descargarla. El correo verificado disponible se muestra en `GET /api/me/login-methods` como `dataExportEmail`.
- `POST /api/me/data-export` valida el correo mostrado en `confirmedEmail` y devuelve 202. Una confirmación desactualizada devuelve 409. Un cambio de prioridad posterior no modifica el destino. Al publicar y enviar se comprueba que el correo confirmado siga habilitado para la misma persona. Los pedidos simultáneos reutilizan el que se está preparando. El aviso por correo enlaza a `/cuenta?dataExport={id}`. Solo el titular puede leer el adjunto privado `mis-datos.json` mediante `GET /api/me/data-export/{id}/download`. El plazo de 48 horas empieza al quedar listo. Al pedir la baja se revoca, aunque se cancele la baja más adelante.
- La [regla de datos personales](/rules/datos-personales) define el contenido. Los [casos y el contrato](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/despliegue/10-despliegue/exportar-mis-datos.md) incluyen vencimiento, bloqueo de pedidos ajenos y recuperación de preparaciones interrumpidas.

## Invitaciones

**Cómo se acepta una invitación, con cuenta y sin cuenta:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  S["Abre el enlace de la invitación"]
  S -->|"Vencida, anulada o ya usada"| X["No se puede aceptar"]
  S -->|"Vigente"| A["Ve quién invita y qué le da"]
  A -->|"Con cuenta o por teléfono"| B["Ingresa para aceptar"]
  A -->|"Sin cuenta, por correo"| C["Con «Aceptar» crea la cuenta y acepta los términos"]
  A -->|"Con otra cuenta abierta"| W["Cierra esa sesión para aceptar"]
  W --> A
  B --> D["Queda activa y recién ahí tiene sus roles"]
  C --> D
```

- **Reserva:** `InvitationIssuer` emite dentro de la transacción de quien invita, reserva un `Member(Invited)` sin cuenta (`UserId` vacío hasta vincular) y encola el envío por `IInvitationChannel`. El destino (`InvitationIdentity`) es un correo o, desde «Cargar teléfonos», un teléfono. La vigencia sale de `InvitationOptions`. Emitir, reenviar y revocar desde Usuarios: [Organizaciones](/features/organizaciones).
- **El enlace** lleva un token en el fragmento de `/invitacion`; la fila guarda solo su hash. `POST /api/invitations/preview` muestra quién invita, la organización, las empresas y los roles sin consumirla; `POST /api/invitations/accept` la acepta una vez. El token viaja solo en el cuerpo, nunca en la URL ni en los logs.
- **Aceptar sin cuenta** crea la cuenta sin espacio Personal; el botón «Aceptar» es la aceptación legal (`acceptedTerms: true`). Con cuenta, «Ingresá para aceptar» abre `/login?returnUrl=%2Finvitacion` y vuelve a la invitación; `/invitacion` es el único retorno admitido.
- **Aceptar con el código del ingreso** ([ADR 0047](/decisions/0047-el-ingreso-acepta-la-invitacion)): `LoginInvitationResolver` resuelve las reservas antes de la transacción; después de probar el código, `LoginInvitationRepository` es la única excepción nominal al filtro Tenant: carga solo esas invitaciones y miembros exactos bajo RLS forzado, sin cambiar `tenant_id`. Una invitación a un correo no se acepta probando un teléfono, y una a un teléfono solo con ese teléfono verificado.
- **Proyecciones globales:** `identity.LoginInvitations` guarda solo destino, claves y fechas de las reservas pendientes, mantenida por triggers (el runtime solo la lee). `identity.MemberAccessRoles` guarda el rol de sistema de cada miembro reservado y lo copia a `UserTenantAccesses` al vincular la cuenta; el runtime no la lee.

## Recuperar la cuenta

- `/recuperar` es pública. `POST /api/account-recovery/preview` busca la cuenta por el correo o teléfono anterior (400 `Platform.AccountRecovery.AccountNotFound` / `PhoneAccountNotFound`); `/code` y `/verify` prueban el destino nuevo (ocupado: `MethodInUse` / `PhoneMethodInUse`); `POST /api/account-recovery` registra el pedido sin dar sesión.
- El aviso a la cuenta encontrada sale por la cola en la misma transacción (`AccountRecoveryNoticeService`); si quedó pendiente, lo recupera la red de seguridad de los trabajos de fondo.
- Un operador aprueba o rechaza el pedido; al aprobarlo, el destino nuevo se suma como principal sin quitar los otros: [Plataforma](/features/plataforma).

## Términos y privacidad

**Cómo se acepta una versión nueva de los términos:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Empieza a regir una versión nueva"] --> B["Con la sesión abierta, se pide aceptarla"]
  B --> C["La persona la acepta"]
  C -->|"Cambió mientras tanto"| B
  C -->|"Sigue vigente"| D["Se guarda y puede seguir usando la app"]
```

- `platform.LegalDocuments` (`Terms` o `Privacy`, versión y vigencia) con el texto por idioma en `platform.LegalDocumentContents`. Los publica Plataforma y nunca se editan. Se leen sin sesión en `GET /api/legal/terms` y `/privacy`.
- `identity.LegalAcceptances` guarda documento, versión, instante, IP y user agent; la baja borra solo la IP y el user agent.
- Toda identidad nace con su aceptación: registro personal, registro de empresa y aceptar una invitación sin cuenta. Una cuenta creada por el código de una invitación no la registra: acepta en la pantalla de términos.
- `LegalAcceptanceMiddleware` responde 403 `Legal.AcceptanceRequired` en las rutas de `/api` con sesión hasta aceptar las versiones pendientes, salvo `GET /api/me`, `GET /api/legal/terms`, `GET /api/legal/privacy` y `POST /api/legal/accept`. Una publicación mientras se acepta da `Legal.Document.VersionChanged`.
- **Si se publican términos nuevos con algo sin guardar o un cuadro abierto,** la pantalla no se va (`auth/legalHold.ts` del front): aparece «Actualizamos los términos» encima, también al volver de «Tu sesión se cerró». «Aceptar términos» abre `/aceptar-terminos?resume=1` en otra pestaña; al aceptar la misma cuenta, los pedidos pendientes se repiten una única vez con su misma `Idempotency-Key`. «Salir sin guardar» descarta lo escrito y pasa a aceptar los términos como siempre.

## Baja de la cuenta

**Cómo se pide la baja, cómo se cancela y cómo se ejecuta:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Cuenta activa"]
  A -->|"Es la única Dueña"| X["409: no la puede pedir"]
  A -->|"Pide la baja"| B["Por borrar: se cierran sus sesiones y se le avisa"]
  B -->|"Ingresa y la cancela"| A
  B -->|"Pasa el plazo"| C["Se limpian sus datos en cada organización"]
  C --> D["Queda borrada, sin datos personales, y se le avisa"]
```

- **Pedirla** (`POST /api/me/deletion`, `AccountDeletionService`): con la sesión iniciada y un motivo, sin otro código. `AccountDeletionPolicy` frena a un operador (`Legal.AccountDeletion.PlatformOperator`), una baja ya pedida (`AlreadyPending`) y lo que informe un módulo (`Blocked`).
- **La única Dueña** de una organización no cerrada, incluidas las suspendidas, no puede pedirla: 409 `Legal.AccountDeletion.LastAdmin` (`LastTenantAdminGuard`, la misma regla que la baja de Plataforma; ver [Roles](/features/roles)). `GET /api/me/login-methods` trae `soleOwnerOrganizations` para mostrar el motivo antes.
- **Al pedirla** la cuenta pasa a `PendingDeletion` con fecha según `PlatformSettings.AccountDeletionGraceDays` (fija en `PlatformSettings.DeletionGraceDays`), se revocan todas las sesiones y se avisa a sus métodos. Plataforma también puede iniciarla, con los mismos plazos ([Plataforma](/features/plataforma)); una cuenta suspendida sigue `Suspended` y no puede cancelar.
- **Cancelarla:** durante la gracia, probar un método responde `Identity.Account.PendingDeletion` con una prueba de un solo uso (`AccountDeletionCancelTicket`: solo su hash, la cuenta y el retorno, cinco minutos). Google la lleva en una cookie protegida, nunca en la URL. `POST /api/auth/deletion/cancel` la consume, revoca las demás de la cuenta, restaura la cuenta y recién ahí emite la sesión. También retira de la cola el aviso de que se pidió, si todavía esperaba salir, así no llega después del de la cancelación. Lo demás que le llegó durante la gracia sale igual: la invitación de una organización, el código que pidió desde otro dispositivo o un aviso de «Recuperar mi cuenta». Una prueba anterior al pedido vigente responde 403 `Legal.AccountDeletion.CancelProofInvalid`. Vencida la gracia: `Legal.AccountDeletion.GraceExpired`. Una baja ya empezada responde `Legal.AccountDeletion.GraceExpired`, aunque esa copia todavía no haya llegado a la fecha.
- **Ejecutarla:** pedir la baja deja un [aviso para su fecha](/architecture/trabajos-de-fondo#avisos-con-fecha) (`ProcessAccountDeletion`), y nadie recorre las cuentas por reloj. Al llegar, `AccountDeletionRunner` la reclama con un lease de 15 minutos, y usa un scope y una transacción para el reclamo, otro para el plan, otro por organización y otro para el cierre. Cada paso renueva el lease, que lleva su propio aviso para cuando vence: si la copia se corta, ese aviso la retoma, y uno repetido la encuentra tomada y termina. Si algo falla, vuelve a la hora, una sola vez por hora y todas las que haga falta: algunas fallas se destraban con lo que haga una persona. Cancelar no borra el aviso, que al llegar no encuentra nada que hacer. Entra solo a las organizaciones con algo de la cuenta: las de sus membresías, también las quitadas, las que la invitaron a un correo o teléfono suyo y las que declaran los participantes. El plan toma el bloqueo de la cuenta, el mismo que quien invita: espera a una invitación en curso y entra también a su organización. La cuenta termina `Deleted` y anonimizada, con su Guid, sus aceptaciones y la auditoría.
- **Participantes:** cada módulo que guarda datos de una persona registra un `IAccountDeletionParticipant` (núcleo: Personal, membresías, aceptaciones, outbox, recuperaciones y leídos de la campana; también Formularios, WhatsApp y el Asistente) y declara dónde puede tener algo de quien no es miembro: Formularios y WhatsApp, la ubicación que mandó como cliente; el Asistente, las consultas que la citan. En las organizaciones la membresía queda `Removed`, con una entrada «Quitó a …». La copia compartida con empresas y su retención: [Personal](/features/personal).

## Mensajes y topes

- Los correos se encolan en el outbox dentro de la transacción del caso de uso, cifrados; lo que no se sabe si salió no se repite ([ADR 0066](/decisions/0066-lo-que-no-se-sabe-si-salio), [trabajos de fondo](/rules/trabajos-de-fondo)).
- **Topes de correo** ([ADR 0063](/decisions/0063-topes-de-correo-de-la-plataforma)): uno global con reserva para invitaciones, uno de códigos por dirección, uno por cuenta para Mi cuenta y uno de invitaciones por persona y por organización, en 24 horas móviles (`EmailQuotaOptions`, `identity.MessageQuotaBuckets`). El rechazo es 429 `Messaging.Email.DailyLimit` con `retryAfter`. Valores: [Correo](/despliegue/correo#los-topes-diarios). El cupo de códigos por WhatsApp: [WhatsApp](/features/whatsapp).
- **Retención** ([ADR 0062](/decisions/0062-retencion-de-los-datos-del-ingreso)): `IdentityRetentionJob` (`identity.retention`, una vez por día) borra códigos e ingresos viejos con los plazos de `PlatformSettings` (`IdentityRetentionPeriods`), salvo el último ingreso exitoso de cada cuenta, borra los comprobantes de cancelación vencidos y poda los tokens de OpenIddict. Detalle en [datos personales](/rules/datos-personales).

## La campana

La campana y los avisos en vivo tienen su ficha: [Notificaciones](/features/notificaciones).

## Sin enlaces de ingreso

Ningún mensaje lleva un enlace que abra una sesión. El bot de WhatsApp contesta con «Entrar a mi cuenta», que lleva a `/login`; un mensaje entrante nunca abre una sesión.

## Integraciones

Una credencial de [Integraciones MCP](/features/mcp) entra como un actor de empresa sin cuenta humana.

## Lecturas globales autorizadas

Los únicos lectores de la cuenta global fuera de RLS, fijados por `IdentityAccessTests` e `IdentityStorageAccessTests`:

| Lector | Qué devuelve | Quién lo usa |
|---|---|---|
| `UserTenantAccessReader` (`identity.UserTenantAccesses`) | los perfiles de una cuenta con nombre y estado de cada organización | `ConnectService`, `AccessStatusCache` y `ProfileSnapshotBuilder` |
| `LoginMethodMembershipReader` | si la membresía de esa cuenta en esa organización está activa | `LoginMethodAvailabilityPolicy` |
| `AccountDeletionTenantReader` | las organizaciones con algo de una cuenta, para planificar la baja | `AccountDeletionProcessor` |
| `AccountCultureReader` | el idioma de una cuenta activa, por cuenta o teléfono verificado | los mensajes y PDF de Formularios |
| `LegalReader` | los documentos vigentes y la aceptación de quien pregunta | `LegalService` y `LegalAcceptanceGuard` |

## Reglas de implementación

- Seguí [Datos personales](/rules/datos-personales), [Aislar organizaciones](/rules/multitenancy), [Guardar](/rules/guardado), [Errores](/rules/result-y-errores), [Correos](/rules/emails), [Teléfonos](/rules/telefonos) y [Rutas y contratos](/rules/api-http).
- Los escritores toman primero el lock de la identidad externa (correo, subject o teléfono), después el de la cuenta y por último el del destino del código, y releen la propiedad bajo esos locks.
- `ApplicationUser` vive en `Infrastructure/Identity`; las reglas puras, en `Domain/Users` (`AccountLifecycle`) y `Domain/Authentication`. Las piezas compartidas del alta son `AccountRegistrar`, `LoginMethodLinker`, `LegalConsentRecorder` y `LoginCodeAttemptVerifier`.

## Diseño aprobado

La [referencia visual aprobada de ingreso, registro y recuperación](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/3582ec65e3706346c4e6f957da8726956c2d3910/docs/design/estudio/V5A-Ingreso/README.md), la [aprobación visual de invitación, términos y cambio de perfil](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/3582ec65e3706346c4e6f957da8726956c2d3910/docs/design/estudio/V5B-Accesos/README.md) y el [alcance de V5](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/modernizacion-visual/plan-maestro.md#v5-por-tarea-y-acceso) documentan el diseño. Las [vistas de perfil y cuenta personal de V5C](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/3582ec65e3706346c4e6f957da8726956c2d3910/docs/design/estudio/V5C-Personal/README.md) se aprobaron el 18/12/2026. El pedido de la copia personal corresponde a V5C-C02, pasos 34 a 45. Consultá la [revisión de las transiciones de V5](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/3582ec65e3706346c4e6f957da8726956c2d3910/docs/design/estudio/revision-v5.md) al comparar códigos, métodos, consentimiento y baja. El 18/12/2026 se aprobaron los ajustes visuales H01–H05 y H09. La verificación incompleta queda en su paso, el consentimiento conserva el canal y el aviso se resuelve al verificar el respaldo. Se mantiene la fecha del ejemplo al retomar la baja y se recupera el foco al cerrar el alta de método. Las transiciones simuladas no sustituyen el contrato de esta ficha. Esta ficha mantiene el comportamiento vigente.

## Carpetas

| Carpeta | Responsabilidad |
|---|---|
| `src/ArquitecturaBaseMultitenant.Domain/Users` | la cuenta y su ciclo de vida |
| `src/ArquitecturaBaseMultitenant.Domain/Authentication` | métodos de ingreso, códigos y segundo factor |
| `src/ArquitecturaBaseMultitenant.Domain/Invitations` | invitaciones |
| `src/ArquitecturaBaseMultitenant.Domain/Legal` | documentos legales, aceptación y baja |
| `src/ArquitecturaBaseMultitenant.Application/Services/Auth` | ingreso, registro, sesión y recuperación |
| `src/ArquitecturaBaseMultitenant.Application/Services/Identity` | alta de cuentas, métodos de ingreso y Google |
| `src/ArquitecturaBaseMultitenant.Application/Services/Invitations` | emitir y aceptar invitaciones |
| `src/ArquitecturaBaseMultitenant.Application/Services/Profile` | `/api/me` y el perfil |
| `src/ArquitecturaBaseMultitenant.Application/Services/Legal` | aceptación legal y baja de la cuenta |
| `src/ArquitecturaBaseMultitenant.Application/Validation/Auth` | validación del ingreso y del registro |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Identity` | la cuenta técnica, OpenIddict, la sesión y la baja |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Configurations/Identity` | esquema global de la cuenta |
| `src/ArquitecturaBaseMultitenant.Infrastructure/BackgroundJobs` | la baja programada y la retención del ingreso |
| `src/ArquitecturaBaseMultitenant.Api/Controllers/Auth` | rutas de ingreso, registro, invitaciones y recuperación |
| `src/ArquitecturaBaseMultitenant.Api/Controllers/Account` | rutas de la cuenta con sesión |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Authentication` | reglas puras del ingreso |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Services/Auth` | casos de uso del ingreso |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Auth` | HTTP y recorridos reales de ingreso |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Identity` | cuenta, métodos y persistencia |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Legal` | términos y baja |

## Lo verifica

- `OtpInput.test.tsx` comprueba la corrección por teclado y en teléfono, el foco, el borrado, el pegado y el autocompletado. `AuthCodeStep.test.tsx` comprueba que un código incompleto no se envíe, que al completarlo se verifique una sola vez y que el reenvío limpie todas las casillas.

- `IdentityRetentionTests` comprueba que conservar el último ingreso de cada cuenta no frena el lote de ingresos que se pueden borrar. `CleanupDrainTests` cubre el reparto del tiempo entre tareas y la continuidad si falla una de ellas. `ScheduledJobRetentionDiscoveryTests` verifica qué organizaciones reciben trabajo.

- Domain: `LoginCodeTests`, `LoginMethodTests` y `LoginAuditTests` (código, método y auditoría sin datos personales); `AccountLifecycleTests` (estados y fechas de la cuenta); `InvitationTests` e `InvitationIdentityTests`; `AccountDeletionCancelTicketTests` (la prueba de cancelar vence y se usa una vez).
- Application: `LoginCodeFlowTests`, `LoginCodeAttemptVerifierTests` y `GoogleAccountGuardTests` (el bloqueo solo frena a quien prueba códigos); `AccessSwitchPolicyTests` y `ConnectServiceTests` (qué organización se abre y qué acceso se permite); `ReturnUrlsTests` y `LoginCodeValidationTests` (los retornos fijos); `AccountRegistrarTests`, `LoginMethodLinkerTests`, `InvitationServiceTests`, `ProfileServiceTests` y `AccountDeletionPolicyTests`.
- API (Docker/Testcontainers), ingreso y registro: `AuthEndpointsTests`, `IngressJourneyTests`, `LoginCodeTests`, `LoginCodeEnumerationTests` y `EmailAccountStatesTests` (las pantallas dicen si hay cuenta sin emitir); `GoogleLoginTests`, `GoogleSignupConsentTests` y `GoogleNamesTests` (Google por subject o por correo, alta con términos, nombres); `SignupTests` y `BusinessSignupTests`; `PlatformSessionTests` y `LogoutTests` (las dos cookies y la salida por lado); `LoginCodeFixedReturnTests`; `PrincipalFactoryTests` y `TenantRevisionTests` (los claims de cada acceso y la sesión de antes de una mudanza).
- API, cuenta, invitaciones, recuperación y términos: `InvitedLoginCodeTests` (el código acepta invitaciones de varias organizaciones con RLS acotado); `LoginMethodsTests`, `AccountMethodsHttpTests` y `EmailPendingMethodPossessionTests` (métodos, propios y pendientes ajenos); `AccountProfileNamesTests`, `MeTests` y `MePrimaryPhoneTests`; `AccountRecoveryTests`; `LegalAcceptanceTests`.
- API, baja, retención, subdominios y contrato: `AccountDeletionTests`, `AccountDeletionLoginTests`, `AccountDeletionParticipantsTests` y `AccountDeletionProcessingTests` (pedir, cancelar y ejecutar la baja); `IdentityRetentionTests`; `SubdomainTests` (retorno y recuperación silenciosa desde un subdominio); `Base12ContractTests` (no queda un canje de enlace de ingreso).
- Arquitectura: `IdentityAccessTests` e `IdentityStorageAccessTests`, la lista cerrada de quién lee la cuenta global.

---

*Revisado el 27/12/2026.*
