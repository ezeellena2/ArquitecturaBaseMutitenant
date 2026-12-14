# Plataforma

**Revisado:** 2026-12-13

Administración global del servicio con `access=platform`: organizaciones, módulos, cuentas, recuperaciones, documentos legales, auditoría de seguridad, moderación y configuración. La usan solo los [operadores exclusivos](../decisions/0042-operadores-de-plataforma.md), con permisos individuales y sin roles; un operador nunca entra como persona ni a una organización.
Manual para quien opera: [Operar Plataforma](../manual/plataforma/index.mdx).

## Pantallas

El front declara las secciones del núcleo en `src/layouts/navigation/platform.ts`; el mismo manifiesto arma el menú y las guardas de cada ruta. Los módulos suman las suyas.

| Pantalla | Ruta del front | Permiso de entrada |
|---|---|---|
| Inicio («Para resolver») | `/plataforma`, solo si un módulo aporta inicio | el del módulo; cada grupo, el de su sección |
| Organizaciones y su ficha | `/plataforma` (sin inicio) o `/plataforma/organizaciones`; `/plataforma/organizaciones/:id` | `platform.tenants.read` |
| Cuentas y su ficha | `/plataforma/cuentas`, `/plataforma/cuentas/:id` | `platform.accounts.read` |
| Recuperaciones | `/plataforma/recuperaciones` | `platform.recoveries.manage` |
| Documentos legales | `/plataforma/legales`, `/plataforma/legales/nueva` | `platform.legal.manage` |
| Auditoría | `/plataforma/auditoria` | `platform.audit.read` |
| Configuración | `/plataforma/configuracion` | `platform.settings.read` (editar: `platform.settings.manage`) |
| Más (teléfono) | `/plataforma/mas` | sesión de Plataforma |
| Asistente: chat, configuración y uso | `/plataforma/asistente`, `…/configuracion`, `…/uso` | [Asistente](asistente.md) |
| WhatsApp: consultas, número, bot, equipos y plantillas | `/plataforma/whatsapp/*` | [WhatsApp](whatsapp.md) |
| Biblioteca de formularios | `/plataforma/formularios/*` | [Formularios](formularios.md) |
| Avisos | `/plataforma/avisos` | sesión de Plataforma |

- En la compu, **Gestión** reúne Organizaciones, Cuentas y Recuperaciones, y **Administración**, Auditoría, Documentos legales y Configuración. Un enlace sin permiso se oculta; un panel sin enlaces, también.
- **Inicio:** si un módulo aporta un inicio para Plataforma (hoy, el Asistente con `platform.assistant.use`), `/plataforma` muestra `PlatformHomePage` con «Para resolver»: organizaciones en espera de aprobación y recuperaciones pendientes, cada grupo con su permiso. El listado pasa a `/plataforma/organizaciones`. Sin ese módulo, `/plataforma` es el listado de Organizaciones. Ver [Inicio](inicio.md).
- **Teléfono:** la barra de abajo lleva Organizaciones, Cuentas y Recuperaciones, y después Más. Con inicio de un módulo pasa a Inicio, Organizaciones y Cuentas, y Recuperaciones va a Más. Más muestra la identidad del operador, Administración según sus permisos, Mi cuenta y Salir, sin perfiles.

## Operadores y permisos

- **Catálogo único:** `PlatformPermissions.All`, también con las claves del Asistente, WhatsApp, Integraciones y Formularios; ningún módulo agrega permisos de Plataforma por su cuenta. `PlatformPermissions.Includes` dice qué incluye cada uno (`manage` incluye su `read`). Los textos van en `Permissions.resx` ([permisos](../rules/permisos.md)).
- **Asignación:** `PlatformPermissionAssignment` (`platform.PlatformPermissionAssignments`), una por cuenta, con versión `xmin`. Rechaza la lista vacía (`Platform.Operator.PermissionsRequired`), una clave fuera del catálogo (`Platform.Operator.PermissionNotFound`) y una repetida (`Platform.Operator.PermissionRepeated`).
- **Lectura sin caché:** `PlatformPermissionService` lee la asignación guardada. Exige cuenta activa, indicador de operador e invitación aceptada; un indicador sin asignación no concede nada. `GET /api/me` devuelve los permisos en `effectivePermissions.platform` solo con `access=platform`.
- **Exclusividad:** probar el código o Google de un operador en una puerta pública responde `Tenancy.Access.PlatformOnly`, sin cookie pública ni espacio Personal. Registrar una empresa o una cuenta con su correo responde lo mismo, y aceptar una invitación de organización, `Invitations.Invitation.PlatformOperator`.
- **Nadie da lo que no tiene** ([ADR 0061](../decisions/0061-nadie-da-lo-que-no-tiene.md)): para invitar o cambiar permisos hay que tener cada permiso que se da o se quita (403 `Platform.Operator.PermissionsNotHeld`). Suspender, reactivar, dar de baja o quitar a un operador pide tener todos los suyos (403 `Platform.Operator.HasMorePermissions`). Lo decide `PlatformDelegationGuard`, que relee los permisos de quien pide dentro de la transacción. `PlatformDelegationPolicy` calcula además `grantable` en `GET /api/platform/permissions`.
- **Sobre sí mismo:** un operador no se cambia, no se quita ni actúa sobre su propia cuenta (403 `Users.User.CannotModifySelf`).
- **Último administrador:** siempre queda un operador activo con `platform.operators.manage` (409 `Platform.Operator.LastManager`). `PlatformOperatorGuard` toma el lock global de operadores antes de contar; lo usan suspender, la baja, cambiar permisos y quitar.
- **Cambiar permisos** pide `operatorVersion` (la versión de la asignación) y motivo.
- **Quitar el operador**, en una transacción: borra la asignación, el autenticador, los códigos de recuperación y los desafíos abiertos, revoca sus sesiones y desmarca la cuenta. Sus métodos de un dominio verificado pasan a ser administrados por esa organización (`LoginMethodDomainLinker`).
- **Avisos a los módulos:** quitar permisos o quitar al operador avisa a `IPlatformOperatorAccessObserver` en la misma transacción; WhatsApp suelta así los chats tomados ([WhatsApp](whatsapp.md)).
- **Asistente y MCP:** leen Plataforma como capacidades del catálogo ([ADR 0074](../decisions/0074-ia-integral-reportes-y-mcp.md)). `PlatformOrganizationReadSource`, `PlatformAccountReadSource`, `PlatformRecoveryReadSource` y `PlatformSecurityReadSource` declaran cada lectura con el permiso de su pantalla; las autoriza `CapabilityInvoker`.
- **Seed:** el operador inicial recibe el catálogo completo y deja `PlatformOperatorGranted` con actor `System`. Repetir el seed conserva una asignación existente. Un indicador viejo sin asignación se repara con `PlatformPermissions.LegacyBootstrap`.

### Invitación de un operador

| Estado en Cuentas | Qué es | Qué puede pasar |
|---|---|---|
| `Invited` (Invitación pendiente) | identidad exclusiva con correo verificado, permisos y sin Personal | reenviar, revocar o aceptarla al entrar |
| `InvitationExpired` (Invitación vencida) | pasó `OperatorInvitationExpiresAtUtc` | reenviar o revocar; el pedido de código responde 202 y no manda nada |
| aceptada | operador activo | todas las acciones de cuenta y de operador |
| revocada | identidad borrada y anónima, correo libre | no figura en Cuentas; la ficha da 404 |

- **Vence** a los `Authentication:Invitations:LifetimeDays` días (7 de entrada), como la de una organización.
- **Se acepta** cuando el operador completa por primera vez los dos factores en Plataforma (`PlatformSignInWriter`), no con el código.
- **Mientras está pendiente:** no tiene sesiones ni permisos, y no cuenta como administrador de operadores. Suspender, cerrar sesiones, dar de baja y cambiar o quitar permisos responden 409 `Platform.Operator.InvitationPending`. Un código pedido antes del vencimiento falla como `Auth.LoginCode.Invalid`.
- **El aviso** «Invitación como operador» sale solo por correo (`PlatformOperatorInvitationNotifier`), con los permisos por nombre, el vencimiento y el botón «Ingresar». Cuentas muestra su entrega (`invitationDelivery`), derivada de la cola de salida.
- **Eventos:** `PlatformOperatorInvited`, `PlatformOperatorInvitationResent` y `PlatformOperatorInvitationRevoked`, con el diff de claves y sin el correo.

## Segundo factor del operador

El operador entra con dos factores: el código o Google, y después una app de autenticación (TOTP). La sesión de Plataforma es aparte de la pública ([ADR 0044](../decisions/0044-sesion-de-plataforma-aparte.md)); la puerta común está en [Identidad](identidad.md).

- **Desafío:** probar el código o Google con `access=platform` no crea sesión ni tokens. Nace un `PlatformFactorChallenge` de 10 minutos sin renovación (`PlatformFactorChallenge.Lifetime`), ligado al navegador por la cookie `__Host-MtPlatformFactor` (HttpOnly, Secure, SameSite=Strict, solo el host principal), al sello de la cuenta y al authorize validado. `login-code/verify` responde `next=platformFactor`; Google vuelve a `/login?factor=pending`.
- **Pasos** (`PlatformFactorStep`): `Verify` si ya tiene autenticador; `Setup` y `RecoveryCodes` en el alta. `GET /api/auth/platform-factor` dice el paso sin escribir; `POST …/verify` prueba el código; `POST …/complete` cierra el alta después de mostrar los códigos.
- **Alta:** QR o clave manual, el primer código de la app y los ocho códigos de recuperación (`PlatformFactorChallengeResponse.RecoveryCodeCount`), que se muestran una vez.
- **TOTP:** RFC 6238, HMAC-SHA1, 30 segundos y seis dígitos, con un intervalo de tolerancia por lado. Un intervalo ya aceptado no vuelve a servir (`PlatformAuthenticator.Accept`).
- **Código de recuperación:** de un solo uso.
- **Secretos** (`PlatformFactorSecrets`): la clave TOTP va protegida con Data Protection. Los códigos de recuperación se guardan solo como HMAC-SHA256 con `Authentication:PlatformRecovery:HashKey`, rotable con `PreviousKeys`.
- **Al completarlo**, en la misma transacción: nace la `PlatformSession`, sale la cookie `Identity.Platform`, se acepta la invitación pendiente, se borran los fallos y el ingreso queda en `LoginAudits` con método `Authenticator` o `RecoveryCode`.
- **Fallos:** suman al bloqueo de la cuenta (`LoginCodeOptions`), que en estas rutas informa `retryAfter`. Verificar y reautenticar cuentan además en la cuota `loginVerify` de cada IP. Probar el primer factor no borra los fallos del segundo. Google no saltea el segundo factor, que sí mira el bloqueo.
- **Idempotencia durable:** verificar, completar y reautenticar se guardan en `PlatformFactorOperations`; un replay devuelve la misma sesión.
- **Sesión:** el authorize y el refresh de Plataforma exigen una `PlatformSession` vigente con el mismo sello, en el claim `platform_session`. Salir la revoca.
- **Errores:** `Auth.TwoFactor.Invalid`, `Auth.TwoFactor.RecoveryInvalid`, `Auth.TwoFactor.ChallengeExpired` (401: volver a ingresar) y `Auth.TwoFactor.InvalidState` (409: volver al paso actual).

### Prueba reciente

- **Cuándo se pide:** toda escritura de Plataforma que exige un permiso de `PlatformPermissions.RequiringRecentProof` (los de gestión) pide una prueba de los últimos 10 minutos (`PlatformReauthenticationModels.Window`) en esa sesión. Atender chats, usar el Asistente y consultar no la piden.
- **Filtro:** `RecentPlatformProofFilter` la lee sin caché, después del acceso y los permisos y antes de la idempotencia. Así, un 403 `Auth.Platform.ReauthenticationRequired` no consume la clave. La `UnitOfWork` la vuelve a exigir con la sesión bloqueada.
- **Renovarla:** el ingreso completo cuenta como prueba. `POST /api/platform/reauthentication` la renueva con la app o con un código de recuperación, sin otro permiso; un replay conserva el vencimiento original.
- **Alcance:** las pestañas de la misma sesión la comparten; otra sesión no. Cerrar sesiones, quitar al operador o restablecer su autenticador la invalidan.
- **Restablecer el autenticador de otro operador:** `POST /api/platform/accounts/{id}/authenticator/reset`, con `operatorVersion` y motivo, bajo el lock de operadores. Revoca sus sesiones, desafíos, clave y códigos, conserva sus permisos y renueva la versión; su próximo ingreso pide el alta. Queda en Auditoría como evento de «Cuentas» con el motivo.

## Organizaciones

- **Solo Business:** el listado, los conteos y la ficha muestran solo organizaciones; un espacio Personal o un id inexistente dan 404.
- **Búsqueda y orden:** la búsqueda (nombre, slug y contacto del Dueño) ignora acentos y mayúsculas. El orden sigue [paginado](../rules/paginado-y-busqueda.md).
- **Proyección global:** la lectura es `IPlatformReader`, un adaptador autorizado en `IdentityStorageAccessTests`. Lee `platform.Tenants`, `platform.TenantCounters` y el índice `identity.UserTenantAccesses`; nunca Members, Companies ni Invitations, ni saltea su RLS.
- **Contadores:** `TenantCounters` es una fila 1:1 creada por trigger. Los totales de empresas y miembros se mantienen con triggers de delta sobre las escrituras privadas y no tocan el `xmin` de `Tenants`: sumar un miembro no vuelve vieja la versión que usa un cambio de estado.
- **Dueños de la ficha:** asignaciones actuales de `TenantAdmin` con membresía activa, con su identidad, su estado y su último ingreso.
- **Contacto pendiente:** una organización creada por Plataforma sin Dueño activo muestra el correo invitado desde `platform.PendingTenantOwners`. Un trigger sobre `tenant.Invitations` lo borra al aceptar, revocar o eliminar la invitación.
- **`lastStateChange`:** fecha, acción y motivo del último `SecurityEvent` dirigido a la organización con un cambio efectivo de `status`; `null` sin evidencia.
- **Historial** (`GET /{id}/history`): solo `SecurityEvent` con `TargetTenantId`, con cursor y sin totales. No abre el alcance privado.

### Estados y rutas

| Acción | Ruta (`/api/platform/tenants`) | Desde → hasta | Aviso |
|---|---|---|---|
| Crear | `POST` | → Activa, con primera empresa y Dueño invitado | invitación al Dueño |
| Aprobar | `POST /{id}/approve` | Espera aprobación → Activa | `OrganizationApproved` |
| Rechazar | `POST /{id}/reject` | Espera aprobación → Cerrada | `OrganizationRejected` |
| Reintentar el alta | `POST /{id}/retry-provisioning` | Falló el alta → Activa | no |
| Suspender | `POST /{id}/suspend` | Activa → Suspendida | no |
| Reactivar | `POST /{id}/reactivate` | Suspendida → Activa | no |
| Cerrar | `POST /{id}/close` | Espera aprobación o Suspendida → Cerrada | no |

- **Contrato común:** todas piden `platform.tenants.manage` e Idempotency-Key, y responden 200 con `VersionResponse` (la creación, 201).
- **Motivo y versión:** aprobar, rechazar, suspender, reactivar y cerrar piden motivo y versión. Reintentar pide solo la versión y registra el motivo fijo «Reintentar el alta».
- **Errores:** una transición inválida da 409 `Tenancy.Tenant.InvalidTransition`, y una versión vieja, 409 `General.ConcurrencyConflict`.
- **Una organización activa no se cierra directamente:** se suspende primero (`Tenant.Close`).
- **Alta de organizaciones** (`PlatformSettings.BusinessSignup`):
  - `Open`: la organización nueva queda Activa.
  - `RequiresApproval`: queda en Espera aprobación hasta que un operador la aprueba o la rechaza.
  - `Closed`: solo la crea Plataforma.
- **Crear** (`PlatformTenantCreator`) recibe nombre, primera empresa, correo del Dueño, cultura y zona. El slug sale del nombre (`PlatformTenantSlugResolver`); ante colisión, reserva o nombre inválido usa `org-{operationId}`. No crea identidad: el miembro queda invitado y, al aceptar, recibe Dueño y Administrador de la primera empresa.
- **Aprobar y reintentar** reutilizan `TenantProvisioner`, que completa roles, configuración y asignaciones faltantes. Reintentar puede recuperar al registrante autoservicio activo. Si no identifica a un responsable, devuelve 409 y la organización sigue en Falló el alta.
- **Efectos de suspender o cerrar:** revocan solo los tokens de esa organización; la caché de estado se invalida después del commit. La identidad y el acceso Personal de sus miembros siguen.
- **Destinatarios de los avisos** (`PlatformTenantNotifier`): solo Dueños con identidad y membresía activas. Se usa su principal verificado si tiene canal y no lo administra otra organización; si no, otro método verificado. Al aprobar entra también el Dueño recién preparado en esa misma transacción.
- **Contenido y canal de los avisos:** nunca llevan el motivo interno y salen por la cola junto con el cambio. Con WhatsApp prendido, también por teléfono ([ADR 0049](../decisions/0049-precisiones-whatsapp-y-asistente.md)).

### Acceso a datos privados

- **Rutas que entran:** módulos (escritura), dominios y página pública leen o escriben datos de la organización bajo su RLS.
- **Orden:** `PlatformScopeAccessService` valida el acceso, el permiso guardado y el motivo, y confirma primero el `SecurityEvent` de entrada en su propia transacción. Después, `PlatformActionGuard` entra con `ITenantScope.Enter`, sin transacción abierta, y restaura el alcance al terminar ([multitenancy](../rules/multitenancy.md)).
- **Una falla posterior** conserva el registro de entrada.

### Módulos por organización

- **Catálogo:** cada módulo instalado declara su clave, su alcance (Consumer, Business o Both) y si arranca prendido con `IFeatureDefinitionContributor`. `Domain/Features/Features.All` queda vacío.

| Clave | Alcance | De entrada |
|---|---|---|
| `assistant` | Both | apagado |
| `whatsapp` | Both | apagado |
| `forms` | Business | apagado |
| `integrations` | Business | apagado |

- **Filas** ([ADR 0069](../decisions/0069-modulos-y-suscripciones.md)): `platform.TenantFeatures` guarda una fila por espacio, clave y origen, con vencimiento y versión `xmin`. Plataforma edita Manual y Trial. Approved y Subscription las escribirá la etapa del cobro, todavía sin programar (planeado). Plan solo se lee de filas viejas.
- **Cuándo está prendido:** si alguna fila está vigente (`TenantFeatureRow.IsModuleEnabled`); sin filas, vale el valor de entrada. En el instante exacto del vencimiento ya está apagado.
- **Lectura** (`GET /{id}/features`, `platform.tenants.read`): solo módulos compatibles con Business.
- **Edición** (`PUT /{id}/features/{featureKey}`, `platform.tenants.manage`): pide motivo y versión (0 si no hay fila), sin Idempotency-Key. Lee y edita solo la fila de Plataforma; una Approved o Subscription al lado no se muestra ni se toca.
- **Fecha de la prueba:** `expiresOn` es una fecha civil. El fin exclusivo de ese día, en la zona de la organización, se convierte a UTC con `ITimeZoneService.GetDayRangeUtc`. Se guardan las dos.
- **Al prender:** `IModuleActivationObserver` encola los trabajos pendientes del módulo en la misma transacción.
- **Errores:** `Features.Module.InvalidKey`, `Features.Module.InvalidSource`, `Features.Module.ExpiryRequired`, `Features.Module.InvalidExpiry` (campo `expiresOn`), `Features.Module.InvalidScope` y 404 `Features.Module.NotFound`.
- **Gate:** con el módulo apagado, sus rutas responden 404 antes de mirar permisos. `GET /api/me` trae en `features` solo las claves efectivas del acceso activo ([modulos-habilitados](../rules/modulos-habilitados.md)).

### Página pública: moderación

- **Lectura:** `GET /{id}/public-site` (`platform.tenants.manage`) devuelve solo nombre, slug, versión y `publishedAtUtc`; nunca contenido, logo ni contacto.
- **Escritura:** `POST …/unpublish` y `POST …/allow-publish` piden motivo (`PublicSite.PublicPage.BlockReasonRequired`), versión e Idempotency-Key, y responden 200 con la versión de la página.
- **Despublicar** deja el borrador bloqueado, con operador, fecha y motivo; la organización no puede publicar mientras siga el bloqueo. Avisa a los Dueños activos con `PublicPageModerated`.
- **Permitir publicar** quita el bloqueo y conserva el borrador hasta que la organización lo publique.
- El resto de la página está en [Sitio público](sitio-publico.md).

### Dominios de correo

- **Listado:** `GET /{id}/domains/paged` (`platform.tenants.manage`) trae los dominios pendientes y verificados, con su desafío TXT. La ruta sin paginar sigue, obsoleta y acotada a la primera página.
- **Verificar:** `POST /{id}/domains/{domain}/verify` (Idempotency-Key) consulta el TXT fuera de la transacción y vincula a la organización los métodos verificados de ese dominio. Errores: 503 `Settings.TenantDomain.DnsUnavailable`, 409 `Settings.TenantDomain.TxtNotFound` y 409 `Settings.TenantDomain.AlreadyVerified`.
- **Quitar:** `DELETE /{id}/domains/{domain}`, con motivo y versión en el cuerpo, detiene las vinculaciones futuras. Los métodos ya vinculados siguen administrados, así un exmiembro no vuelve a entrar con ese correo. La regla de los correos administrados está en [Organizaciones](organizaciones.md).

## Cuentas

- **Lectura:** `GET /api/platform/accounts/paged`, `/filter-counts` y `/{id}` piden `platform.accounts.read`. Leen la identidad global, sus métodos, el índice de accesos y los ingresos (`PlatformAccountReader`), sin consultar Members ni Invitations.
- **Estado** (`state`): Active, Suspended, NeedsRecovery, PendingDeletion, Deleted, Invited o InvitationExpired.
  - NeedsRecovery: una cuenta activa sin ningún método verificado que sirva para ingresar (`LoginMethodAvailabilityPolicy`).
  - Prioridad: los otros estados le ganan; una suspendida sin métodos queda Suspended.
- **Tipo** (`kind`): Person u Operator.
- **Búsqueda:** por nombre y por los métodos de ingreso; nunca se registra el texto buscado.
- **Listado:** la fila trae el correo principal completo, el teléfono principal tapado (`maskedPrimaryPhone`), los perfiles, el último ingreso y la invitación de operador. No expone la versión de la cuenta.
- **Ficha:**
  - métodos tapados con `PersonalDataMask`, con su organización administradora y si sirven para ingresar (`canSignIn`);
  - organizaciones del índice global, con rol, estado y fin de la membresía;
  - baja programada;
  - `soleOwnerOrganizations` y `lastStateChange`;
  - para un operador, sus permisos y `operatorVersion`.
- **Ficha de una cuenta inexistente:** 404 `Users.User.NotFound`.
- **Historial de seguridad** de la ficha: la Auditoría filtrada por `accountId`, solo con `platform.audit.read`.

### Suspender, reactivar, cerrar sesiones y dar de baja

| Acción | Ruta (`/api/platform/accounts/{id}`) | Regla de estado | Evento |
|---|---|---|---|
| Suspender | `POST /suspend` | solo una cuenta activa | `AccountSuspended` |
| Reactivar | `POST /reactivate` | solo una suspendida; vuelve a activa o, con baja programada, a por borrar | `AccountReactivated` |
| Cerrar sesiones | `POST /revoke-sessions` | no cambia el estado | `AccountSessionsRevoked` |
| Dar de baja | `POST /deletion` | activa o suspendida, sin baja programada | `AccountDeletionRequested` |

- **Contrato:** las cuatro piden `platform.accounts.manage`, motivo e Idempotency-Key.
- **Sin versión:** la fila de la cuenta cambia con cada ingreso, y comparar su `xmin` daría un 409 falso. Las protege el estado: toman el lock de la cuenta, releen y aplican la regla.
- **Choques:** dos pedidos a la vez dejan uno solo con efecto; el otro recibe 409 `Users.User.InvalidTransition` o `Legal.AccountDeletion.AlreadyPending`. Cerrar sesiones dos veces no choca.
- **Las que sí llevan versión:** permisos de operador y recuperaciones.
- **Suspender y cerrar sesiones** renuevan el sello de seguridad y revocan todos los tokens, como persona y en sus organizaciones; no avisan a la persona.
- **Observadores de la suspensión:** `IPlatformOperatorAccessObserver` en la transacción, si es operador, e `IAccountSuspensionObserver` después del commit, por cada organización.
- **La baja por Plataforma** usa el mismo `AccountDeletionScheduler` que la de la persona ([ADR 0035](../decisions/0035-baja-de-cuenta.md), [Identidad](identidad.md)). No acorta la gracia y Plataforma no puede cancelarla.
- **Baja de una cuenta activa:** pasa a por borrar y la persona la cancela ingresando.
- **Baja de una cuenta suspendida:** sigue suspendida con la fecha y no puede cancelarla.
- **Aviso de la baja:** sale por todos los métodos con canal, sin el motivo interno: `DeletionRequestedByPlatform`, o `DeletionRequestedSuspended` para una cuenta suspendida.
- **Bloqueos de la baja:** el último operador con `platform.operators.manage` y el único Dueño activo de una organización no cerrada (409 `Legal.AccountDeletion.LastAdmin`, `LastTenantAdminGuard`).

## Recuperar mi cuenta: pedido público

Las pantallas y los pasos de la persona están en [Identidad](identidad.md) y en el manual [Recuperar tu cuenta](../manual/identidad/recuperar-tu-cuenta.mdx). Acá va el contrato, porque el pedido (`AccountRecoveryRequest`) es de Plataforma.

| Paso | Ruta | Responde | Errores de campo |
|---|---|---|---|
| Comprobar el método de antes | `POST /api/account-recovery/preview` | 204 | 400 `Platform.AccountRecovery.AccountNotFound` / `PhoneAccountNotFound` |
| Pedir el código al método nuevo | `POST /api/account-recovery/code` | 202 | 400 `Platform.AccountRecovery.MethodInUse` / `PhoneMethodInUse` |
| Verificar el código | `POST /api/account-recovery/verify` | 204 | los del código de ingreso |
| Registrar el pedido | `POST /api/account-recovery` | 202 | los anteriores y `Platform.AccountRecovery.VerificationRequired` |

- **Sin sesión ([ADR 0043](../decisions/0043-las-pantallas-dicen-si-hay-cuenta.md)):** las rutas son anónimas y nunca entregan una sesión.
- **Preview** no escribe ni lleva Idempotency-Key; los otros tres pasos la llevan. Todos usan las cuotas por IP del ingreso.
- **Nonce:** el método nuevo se liga a un nonce del navegador (32 bytes; la base guarda su hash). Otro nonce responde como un código inexistente.
- **Registrar** revalida, bajo locks, que el método de antes siga siendo de la misma cuenta y que el nuevo siga libre. Crea un pedido Pending por código y avisa «Recibimos tu pedido» al destino nuevo.
- **Aviso a la cuenta** «Alguien pidió recuperar tu cuenta»: sale por la cola con el mensaje `NotifyAccountRecovery`, que consume `AccountRecoveryNoticeService`. Si quedó pendiente, lo recupera la red de seguridad (`AccountRecoverySafetyNetParticipant`). La marca técnica va en `platform.AccountRecoveryNotices`, sin cambiar la versión del pedido.
- **Datos en claro:** el método de antes y el nuevo se guardan como en `identity.LoginMethods`, porque la bandeja busca por ellos y aprobar crea el método. Nunca van a logs ni a la auditoría.

## Recuperaciones: revisión

- **Rutas:** `GET /api/platform/recoveries/paged` y `/filter-counts`, y `POST /{id}/approve` y `/reject`, con `platform.recoveries.manage`. Las decisiones piden motivo, versión e Idempotency-Key, y responden 200 con la versión del pedido.
- **Aprobar exige:**
  - una cuenta encontrada (si no, 409 `Platform.AccountRecovery.NoAccount`: solo se rechaza);
  - que no sea de un operador (409 `Platform.AccountRecovery.OperatorAccount`);
  - un destino todavía libre y admitido. Si ya es de la misma cuenta, 409 `Platform.AccountRecovery.MethodAlreadyOnAccount`; si es de otra, 409 `Platform.AccountRecovery.MethodInUse`. El pedido sigue pendiente, sin cambios.
- **Efecto de aprobar:** suma el método nuevo verificado como principal y conserva los demás; Email respeta los dominios verificados. Nunca emite una sesión. Avisa `RecoveryApproved` al destino nuevo y `LoginMethodChanged` a los otros métodos ([ADR 0033](../decisions/0033-metodos-de-ingreso.md)).
- **Efecto de rechazar:** conserva los métodos y avisa `RecoveryRejected` al destino nuevo.
- **Registro:** cada decisión guarda quién, cuándo y el motivo, y deja `AccountRecoveryApproved` o `AccountRecoveryRejected`. El motivo no va en los avisos.
- **Concurrencia:** un pedido resuelto da 409 `Platform.AccountRecovery.AlreadyResolved`, y dos decisiones con la misma versión, 409 `General.ConcurrencyConflict`.
- **Al borrar una cuenta,** sus pedidos se borran con ella.

## Documentos legales

- **Rutas:** `GET /api/platform/legal-documents`, `GET /{id}` y `POST`, con `platform.legal.manage`. El POST lleva Idempotency-Key y responde 201 con el id y el número.
- **Versión nueva:** publicar crea una versión nueva e inmutable de Términos o Privacidad. El número es el último del tipo más uno, bajo un lock por tipo; ninguna versión se edita ni se borra.
- **Qué pide:** el texto en cada cultura habilitada y la fecha civil de vigencia, de hoy en adelante en la zona del operador. No pide motivo.
- **Efecto:** desde su vigencia, todas las cuentas tienen que aceptarla, operadores incluidos; una versión futura todavía no obliga. La aceptación está en [Identidad](identidad.md).
- **Evento:** `LegalDocumentPublished`, con tipo, versión y vigencia, sin el texto.

## Auditoría de seguridad

- **Rutas:** `GET /api/platform/audit` y `/{id}`, con `platform.audit.read`. Unen los `SecurityEvent` y los ingresos de `identity.LoginAudits`, del más nuevo al más viejo, con cursor por fecha e id y sin totales.
- **Filtros:**
  - período: hoy en la zona del operador, 7 días, 30 días o todo;
  - tipo (`PlatformAuditCategories`): ingresos, organizaciones, cuentas, operadores o configuración;
  - organización y cuenta;
  - búsqueda por motivo y nombres.
- **Opciones de organización:** `GET /api/platform/audit/organizations/paged` trae las organizaciones que aparecen como destino, con el mismo permiso y sin pedir `tenants.read`. La ruta `/organizations` sin paginar queda obsoleta.
- **Qué muestra cada fila:** qué pasó (traducido), sobre qué, quién y con qué rol («Operador», «Automático» o «Persona»), el motivo y la IP tapada. IPv4 conserva tres octetos; IPv6, los primeros 48 bits.
- **Lo que nunca muestra:** correos, teléfonos, códigos ni enlaces completos.
- **Ingresos:** sin IP; dicen el método o el error. Suman los del segundo factor (configurar el autenticador y confirmar una acción). Se conservan `loginAuditRetentionMonths` meses, salvo el último de cada cuenta ([ADR 0062](../decisions/0062-retencion-de-los-datos-del-ingreso.md)). Los textos de los ingresos por WhatsApp los aporta el módulo (`IAuditTextSource`).
- **Diff del evento:** el `SecurityEvent` guarda el diff técnico (`before`/`after`). Admite solo booleanos, cantidades, enums e instantes UTC; nunca nombre, correo, dominio ni contenido de la página. El motivo va aparte.
- **Auditoría de la organización:** muestra las acciones de Plataforma sobre ella (hoy, aprobarla) con fecha y cambio de estado. Nunca muestra el operador, el motivo ni la IP (`OrganizationAuditReader`, [Organizaciones](organizaciones.md)).

## Configuración global

- **Rutas:** `GET /api/platform/settings` (`platform.settings.read`) y `PUT` (`platform.settings.manage`, con prueba reciente). El PUT pide motivo y versión, sin Idempotency-Key.
- **Conflicto:** una versión vieja da 409 sin guardar ni dejar evento.
- **Guardado:** el cambio y su `SecurityEvent` van juntos, y la caché se invalida después del commit.
- **Campos que faltan:** en el PUT conservan lo guardado; un logo vacío lo quita.
- **Contacto sin sesión:** Ingreso y Registro leen los correos de contacto con `GET /api/contact`.
- **Qué va en pantalla y qué en `appsettings`:** [reglas de negocio en pantalla](../despliegue/en-pantalla.md).

| Grupo | Campos | Valores y límites |
|---|---|---|
| Registro y altas | `consumerSignup` (`Open`, `Closed`), `businessSignup` (`Open`, `RequiresApproval`, `Closed`), `maxOwnedOrganizations` | organizaciones propias por persona, de 1 a 50 |
| Contacto | `salesEmail`, `supportEmail` | obligatorios al guardar; vacíos hasta que se cargan; el diff solo dice que cambiaron |
| Nombre y correos | `appName`, `senderName`, `emailLogoUrl`; `senderAddress` solo lectura (`Email:Smtp:FromAddress`) | `PlatformSettingsLimits` |
| Privacidad y retención | `loginAuditRetentionMonths`, `loginCodeRetentionDays`, `closedInvitationRetentionDays`, `integrationFeedbackRetentionDays` | `PlatformSettingsLimits` (valor de entrada, mínimo y máximo) |
| Vigencia máxima de la cola de salida | `outboxValidity` | `PlatformOutboxValidity`, abajo |
| Límites de uso | `rateLimits` | los trece perfiles de [cuotas](../rules/cuotas.md) |
| Módulos | partes de WhatsApp, Asistente e Integraciones | sus fichas |

- **Gracia de la baja:** fija en `PlatformSettings.DeletionGraceDays` y fuera del editor.
- **Cuotas:** enviar `rateLimits` exige los doce perfiles de siempre. `IntegrationCall` puede faltar mientras conviven dos versiones y conserva lo guardado ([ADR 0060](../decisions/0060-dos-versiones-conviven.md)). Cualquier ruta puede responder 429 `Security.RateLimit.Exceeded` con `Retry-After`.

### Vigencia máxima de la cola de salida

| Categoría | De entrada | Rango |
|---|---:|---:|
| Respuestas automáticas del bot | 15 minutos | 1 a 60 minutos |
| Mensajes de chat y plantillas | 24 horas | 1 a 72 horas |
| Difusiones | 24 horas | 1 a 72 horas |
| Avisos de cuenta y alertas | 24 horas | 1 a 72 horas |
| Avisos legales obligatorios de baja o cierre | 72 horas | 24 a 168 horas |

- **Guardado:** los cinco valores van juntos, con motivo y versión. Un cliente que omite el grupo conserva lo guardado.
- **Al encolar:** cada envío nuevo lee la configuración y sella su plazo.
- **Plazos especiales:** las difusiones cuentan desde la salida programada. En el chat manda la ventana de Meta si vence antes. Los códigos, las invitaciones y los Flows tienen su propio vencimiento ([ADR 0066](../decisions/0066-lo-que-no-se-sabe-si-salio.md)).

## Carpetas

| Carpeta | Responsabilidad |
|---|---|
| `src/ArquitecturaBaseMultitenant.Domain/Platform` | asignación de permisos, pedidos de recuperación y sus errores |
| `src/ArquitecturaBaseMultitenant.Domain/Settings` | configuración global, modos de alta, cuotas y vigencias |
| `src/ArquitecturaBaseMultitenant.Domain/Authentication` | autenticador, desafío, sesión y prueba reciente del operador |
| `src/ArquitecturaBaseMultitenant.Application/Services/Platform` | casos de uso de Plataforma, guardas de operadores y delegación |
| `src/ArquitecturaBaseMultitenant.Application/Validation/Platform` | validación de pedidos |
| `src/ArquitecturaBaseMultitenant.Api/Controllers/Platform` | rutas HTTP |
| `src/ArquitecturaBaseMultitenant.Api/Contracts/Platform` | entradas HTTP |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Configurations/Platform` | esquema global `platform` |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Security` | secretos del segundo factor |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Platform` | reglas puras |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Services/Platform` | casos de uso |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Platform` | HTTP, permisos y flujo real |

## Lo verifica

- Domain: `PlatformPermissionAssignmentTests` (catálogo, orden y repetidos), `PlatformTenantTests` (estados de la organización), `AccountRecoveryRequestTests` y `PlatformSettingsTests` (rangos sin mutar).
- Application: `PlatformScopeTests` (sin permiso ni motivo no entra; el evento va antes), `PlatformDelegationPolicyTests` (nadie da lo que no tiene), `PlatformSettingsServiceTests` y `PlatformTenantSlugTests`.
- API, operadores: `PlatformOperatorTests` (invitación, vencimiento, último administrador y permisos con versión), `PlatformTwoFactorTests` y `PlatformRecentAuthenticationTests` (dos factores, prueba reciente y restablecer) y `PlatformSessionTests` (sesión aparte).
- API, organizaciones: `PlatformTenantProvisioningHttpTests` y `PlatformTenantAdministrationTests` (estados, idempotencia y contadores sin tablas privadas), `PlatformFeatureAdministrationTests` y `FeatureGateTests` (módulos), `PublicPageModerationTests` y `PlatformOrganizationNoticeTests` (avisos sin el motivo interno).
- API, cuentas y el resto: `PlatformAccountStateTests` y `PlatformAccountDeletionTests` (acciones sin versión), `PlatformRecoveryTests` y `PlatformRecoveryDestinationConflictTests`, `PlatformLegalPublicationTests`, `PlatformSecurityAuditTests` y `PlatformSettingsTests`.
- Arquitectura: `AccessDeclarationTests` (cada ruta declara `[Access(Platform)]` y su permiso) e `IdentityStorageAccessTests` (solo `IPlatformReader` lee la proyección global).
