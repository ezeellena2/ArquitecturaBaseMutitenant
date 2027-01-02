---
title: "Organizaciones y administración B2B"
sidebarTitle: "Organizaciones y empresas"
icon: "building-2"
description: "Miembros, empresas, dominio de correo y configuración."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/organizacion/usuarios) · [Recorridos de QA](/manual/pruebas/index)</Tip>

El lado empresa de una cuenta: cada organización tiene su gente, sus empresas, su configuración, sus dominios de correo, su página pública y su auditoría. La usan el Dueño y quienes tienen permisos de organización o de empresa. El tenant sale siempre del claim `tenant_id`, nunca del host ([Organizaciones y aislamiento](/architecture/multitenancy)); los permisos, de [Roles y permisos](/features/roles). Manual: [Tu organización](/manual/organizacion/index).

## El recorrido de una invitación

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Alguien invita y elige los roles"] --> B["La invitación y su mensaje se guardan juntos"]
  B --> C["La persona recibe un enlace"]
  C --> D["Acepta con su cuenta, o crea una"]
  D --> E["Queda activa, y recién ahí tiene esos roles"]
  C -.-> F["Si no acepta a tiempo, vence"]
```

**Por ejemplo:** se invita a alguien a la empresa Norte. Hasta que acepte figura como «Invitación pendiente» y no entra a la organización. Si se vence, aparece en «Para resolver» del Inicio y se puede reenviar sin cargarla de nuevo. Pasado el plazo que fija Plataforma, se borra sola.

## Consulta y acciones en pantalla

En Usuarios, el nombre abre una consulta breve, que nunca guarda ni reenvía. El ⋮ lleva a la parte de la ficha que se va a cambiar (acceso, roles o empresas) y tiene las acciones de estado, de baja y de invitación que da cada permiso. Quien solo puede ver usuarios no tiene ⋮.

Quitar a alguien de una empresa, desde su ficha, pide confirmar la persona y la empresa. Conserva el acceso a la organización y sus demás empresas. Cancelar no escribe nada. Si la ficha cambió mientras tanto, la confirmación se cierra sin quitar.

El nombre de la empresa abre una consulta breve. El menú de la fila separa Miembros, Roles y las operaciones de administración. En Miembros se distingue la invitación de la pertenencia activa. La consulta relee la página autorizada y comprueba el identificador. Ir a la ficha del usuario requiere acceso a Usuarios. Cambiar la pertenencia a una empresa no modifica el acceso a otra. Al regresar se recuperan la pestaña, la búsqueda y la posición de la lista cuando siguen disponibles.

## Alta de una organización

**Cómo se crea una organización y cuándo se puede usar:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Llegan nombre, dirección y primera empresa"]
  A -->|"Dirección tomada, o tope"| X["No se crea nada"]
  A -->|"Se puede"| B["Se crean juntas la organización, la empresa y los roles"]
  B -->|"Registro abierto"| D["Activa"]
  B -->|"Registro con aprobación"| E["Espera aprobación"]
  E -->|"Plataforma la aprueba"| D
  E -->|"Plataforma la rechaza"| F["Cerrada, y se le avisa al Dueño"]
```

- El registro (`POST /api/auth/business-signup`) es de [Identidad](/features/identidad). `BusinessOrganizationCreator` crea la organización, su primera empresa (CUIT opcional) y su dirección; `TenantSpaceProvisioner` crea la configuración, los roles de sistema y la membresía del creador como Dueño (`TenantAdmin`) y Administrador (`CompanyAdmin`) de esa empresa.
- Con registro abierto la organización queda `Active`; con aprobación, `PendingApproval` hasta que [Plataforma](/features/plataforma) la apruebe.
- El alta no crea un espacio Personal ni la página pública: la página nace la primera vez que se guarda.

## Usuarios e invitaciones

**El ciclo de una persona en la organización:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Invitación pendiente, o vencida"]
  A -->|"Acepta a tiempo"| B["Activo"]
  A -->|"Se revoca o se borra sola"| E["Deja de figurar"]
  B -->|"Dar de baja"| C["De baja"]
  C -->|"Reactivar"| B
  B -->|"Quitar"| E
  C -->|"Quitar"| E
  E -->|"Se la vuelve a invitar"| A
```

- En Usuarios, la lista y la ficha exponen reenvío y revocación de invitaciones pendientes o vencidas con identificador bajo `users.invite`. Los cambios de acceso y las bajas de miembros dependen de `users.manage`. La autoridad final sigue en el servidor. Volver desde la ficha conserva la consulta de la misma cuenta y organización. Ver [manual](/manual/organizacion/usuarios).

| Ruta | Permiso | Qué hace |
|---|---|---|
| `GET /api/users/paged` · `GET /api/users/filter-counts` | `users.read` | listado y conteos por estado y empresa (`companyAll`, `withoutCompany`, `companies`) |
| `GET /api/users/{memberId}` | `users.read` | ficha, con `deletionScheduledForUtc` si pidió borrar su cuenta |
| `PUT /api/users/{memberId}` | `users.manage` | roles, empresas y estado en una sola operación («Guardar cambios») |
| `PUT /api/users/{memberId}/status` · `DELETE /api/users/{memberId}` | `users.manage` | dar de baja o reactivar; quitar de la organización |
| `POST /api/users/invitations` · `POST /api/users/invitations/{invitationId}/resend` · `DELETE /api/users/invitations/{invitationId}` | `users.invite` | invitar, reenviar (las dos `[Idempotent]`) y revocar |

Estados de una persona (`OrganizationUserState`, en orden de precedencia; los calcula `OrganizationUserStatePolicy` y el SQL filtra, muestra y cuenta con la misma regla):

| Estado | En pantalla | Cuándo |
|---|---|---|
| `Expired` | Invitación vencida | invitada, con la invitación pendiente y vencida, hasta que se purga o alguien la resuelve |
| `Invited` | Invitación pendiente | invitada, con la invitación pendiente vigente |
| `PendingDeletion` | Por borrar | activa, y pidió borrar su cuenta |
| `Active` | Activo | membresía y cuenta activas |
| `Inactive` | De baja | todo lo demás |

- Cada persona tiene un solo estado y los conteos suman el total. El conteo de estado ignora el estado elegido y conserva la empresa; el de empresa, al revés.
- La búsqueda de Usuarios y de miembros de empresa (`MemberSearch`) encuentra por nombre, por cualquier correo verificado y por el correo de una invitación pendiente, sin acentos ni mayúsculas.
- Usuarios ordena por `displayName`, `email`, `state`, `invitationDelivery`, `invitationExpiresAtUtc` y `createdAtUtc`; lo vacío va al final y un estado ordena por su circuito ([paginado](/rules/paginado-y-busqueda)).
- **La última Dueña:** quitarle a una Dueña el rol, la membresía o el acceso responde 409 `Tenancy.Member.LastTenantAdmin` si no queda otra Dueña activa en esa organización. La baja de una cuenta responde 409 `Legal.AccountDeletion.LastAdmin` ([datos personales](/rules/datos-personales)). Las dos usan `LastTenantAdminGuard` con el lock `ITenantAdminLock`.
- Nadie se da de baja a sí mismo: 403 `Tenancy.Member.CannotDisableSelf`.
- **Nadie da lo que no tiene** ([ADR 0061](/decisions/0061-nadie-da-lo-que-no-tiene), regla en [Permisos](/rules/permisos)): dar o quitar un rol con permisos que quien pide no tiene responde 403 `Tenancy.Member.RolesNotHeld`; cambiarle los roles, dar de baja, reactivar o quitar a quien tiene más permisos, 403 `Tenancy.Member.HasMorePermissions`. Sobre uno mismo siempre pasa; reenviar, revocar o quitar a un invitado no pide nada. Lo decide `OrganizationDelegationGuard`.
- **Invitar:** la emisión y el encolado son de `InvitationIssuer`, compartido con Plataforma. Cada invitación vence a los `InvitationOptions.LifetimeDays` y da los roles que pide recién cuando la persona acepta ([aceptar una invitación](/features/identidad#invitaciones)). Ya invitado ese correo: 409 `Invitations.Invitation.AlreadyPending`.
- **Topes de correo** ([ADR 0063](/decisions/0063-topes-de-correo-de-la-plataforma)): por persona que invita, por organización y global, en 24 horas móviles. Al llegar responde 429 `Messaging.Email.DailyLimit` con `retryAfter` y no guarda nada. Los valores están en `EmailQuotaOptions`. Las invitaciones por teléfono son del módulo [WhatsApp](/features/whatsapp).
- **Estado de entrega** ([ADR 0066](/decisions/0066-lo-que-no-se-sabe-si-salio)): no se guarda; `InvitationDeliveryProjection` lo deriva de la cola al leer: `Pending`, `Sent`, `Uncertain` («Sin confirmar») o `Failed`. Si su mensaje ya se purgó, `Uncertain`: no queda cómo saber si salió. Una anterior a guardar el mensaje, `Sent`. Sin invitación pendiente, `null`.
- Reenviar o revocar una invitación que no existe, o de otra organización, responde 404 `Invitations.Invitation.NotFound`; una propia que ya no está pendiente, 400 `Invitations.Invitation.Invalid`.
- **Retención y vencimiento** ([ADR 0062](/decisions/0062-retencion-de-los-datos-del-ingreso)): «vencida» no se guarda, sale de la fecha. `InvitationRetentionService` borra a los días que fija Plataforma (`closedInvitationRetentionDays`), en cualquier estado de la organización:
  - las aceptadas y las revocadas, contados desde que se cerraron, salvo la última de cada destino de cada persona;
  - las que vencieron sin aceptarse, contados desde que vencieron y con su vencimiento ya en la auditoría. Pasa lo mismo que al revocarla (`ExpiredInvitationRemover`). La del Dueño de una organización creada por Plataforma se conserva mientras no esté cerrada.
- **Quien tiene datos que guarda un módulo no sale solo.** Antes de purgar la invitación vencida de quien no entró, se le pregunta a cada `IMembershipRetentionParticipant`. Hoy contesta Formularios, por los [datos de las personas](/features/formularios-personas). La que se conserva sigue como «Invitación vencida», con sus roles y sus empresas, hasta que alguien la revoque, la quite o la reenvíe, o hasta que le vacíen los datos.
- **Cómo recorre la purga.** `InvitationRetentionJob` lee las vencidas de a páginas de 100, le pregunta a cada módulo por la página entera y purga de a una las que quedan. El cursor pasa también por las que se conservan. Purgar una toma, en este orden, el destino (la identidad, las cuentas dueñas y el destino), la invitación, el miembro y el bloqueo de cada módulo. Ahí vuelve a preguntar, y recién después borra la fila. Revocar y reenviar siguen el mismo orden y leen la invitación recién con esos bloqueos: si alguien acaba de quitar a la persona, reenviar responde 400 `Invitations.Invitation.Invalid` y no la vuelve a invitar. La baja de una cuenta toma sus destinos, las personas invitadas a ellos y después sus invitaciones. «Quitar» toma la cuenta, el miembro y el bloqueo de cada módulo, y guarda la fila al final.
- **Al revocar o purgar la última invitación de quien no entró**, sin cuenta sale de la organización y con cuenta queda invitado, sin ninguna pendiente. En los dos casos pierde sus roles y sus empresas y no figura más en Usuarios ni entre los miembros de una empresa: el rol queda libre para borrarlo o cambiar dónde vale. Volver a invitarlo le da solo lo de la invitación nueva. Si la cierra la baja de la cuenta con ese correo o teléfono, el miembro sale con el motivo `AccountDeleted`; revocar y purgar no dejan motivo, porque no son una baja, y de eso depende [qué hace el Asistente](/features/asistente-conversaciones) con lo que lo nombraba. Reenviar una invitación, o reemplazarla desde «Cargar teléfonos», no pasa por ahí.
- **El fin de una membresía** (quitar a alguien, revocar o purgar la última invitación de quien no entró, la baja de su cuenta) avisa a los módulos por `IMembershipEndParticipant`, en la misma transacción; Formularios borra ahí los datos de esa persona. Antes de quitar al miembro se conserva el [período](/rules/multitenancy#período-de-membresía) que terminó para entregarlo a los módulos. El Asistente borra las [conversaciones](/features/asistente-conversaciones) de la persona en esa organización. Cuando se elimina la cuenta, el espacio personal también pierde la fila de miembro.
- **Dar de baja y reactivar** conserva el período. Volver a entrar después de que te quiten abre otro, aunque se conserven la fila y la primera fecha de ingreso. La invitación por sí sola no abre un período. Lo prueban `MembershipPeriodTests` y `AssistantMembershipEndTests`.
- Dar de baja, quitar o cambiarle los roles a alguien avisa a los `IMemberAccessObserver` igual que editar un rol ([Roles y permisos](/features/roles#escrituras)).
- La ficha suma las pestañas que aporta un módulo (`userDetailTabs`), como «Datos» de Formularios.

## Empresas y membresías

**El alta, la baja y la reactivación de una empresa:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Se carga el nombre y, si hay, el CUIT"]
  A -->|"CUIT ya usado"| X["409: no se crea"]
  A -->|"Está libre"| B["Activa, con quien la creó de Administrador"]
  B -->|"Dar de baja"| C["De baja: conserva datos y miembros, sin poder cambiarlos"]
  C -->|"Reactivar"| B
```

| Ruta | Permiso | Qué hace |
|---|---|---|
| `GET /api/companies/paged` · `GET /api/companies/filter-counts` | `companies.read` | listado y conteos por estado |
| `GET /api/companies/{companyId}` | `companies.read`, o `company.members.read` de esa empresa | ficha |
| `POST /api/companies` · `PUT /api/companies/{companyId}` · `PUT /api/companies/{companyId}/status` | `companies.manage` | crear (`[Idempotent]`), editar y dar de baja o reactivar, con versión |
| `GET /api/companies/{companyId}/members/paged` · `GET /api/companies/{companyId}/members/filter-counts` | `company.members.read` | miembros y conteos |
| `POST /api/companies/{companyId}/members` · `PUT /api/companies/{companyId}/members/{memberId}/roles` · `PUT /api/companies/{companyId}/members/{memberId}/status` | `company.members.manage` | sumar (`[Idempotent]`), cambiar roles y dar de baja o reactivar |
| `GET /api/companies/{companyId}/candidates/paged` | `company.members.manage`, o `users.read` | a quién se puede sumar |
| `POST /api/companies/{companyId}/invitations/{invitationId}/resend` · `DELETE /api/companies/{companyId}/invitations/{invitationId}` | `company.members.manage`, o `users.invite` | reenviar (`[Idempotent]`) y revocar |

- Los permisos de empresa los pide `[HasCompanyPermission]`. Una empresa ajena o inexistente responde 404 `Tenancy.Company.NotFound`; 403 queda para una empresa propia sin el permiso.
- El número fiscal se valida con `TaxId` y el tipo de empresas del país de la organización (`organizationCountryCode` de `/api/me`); uno inválido da 400 `TaxIds.TaxId.Invalid`, y repetido en la organización, 409 `Tenancy.Company.TaxIdAlreadyUsed` (`UniqueKeys.CompanyTaxId`) ([identificación fiscal](/rules/identificacion-fiscal)).
- Sin zona elegida, la empresa toma la de la organización. Dar de baja una empresa conserva datos y miembros; administrar sus miembros pide reactivarla (409 `Tenancy.Company.Inactive`).
- Quien crea una empresa queda como su Administrador (`CompanyAdmin`).
- Estados de un miembro (`CompanyMemberStatePolicy`): `Invited`, `Active`, `PendingDeletion` e `Inactive`. A diferencia de Usuarios, una invitación vencida sigue como `Invited`; el filtro `state=Expired` trae solo las vencidas, con el reloj UTC del servidor. Como en Usuarios, quien no entró y ya no tiene una invitación pendiente no figura.
- No se puede quitar ni dar de baja al último Administrador activo: 409 `Companies.Membership.LastCompanyAdmin` (`LastCompanyAdminGuard`).
- Sumar a quien ya es miembro da 409 `Companies.Membership.AlreadyExists`; a quien no está activo en la organización, 409 `Companies.Membership.MemberInactive`; una membresía que no existe, 404 `Companies.Membership.NotFound`.
- Por la ADR 0061, en una empresa: 403 `Companies.Membership.RolesNotHeld` y `Companies.Membership.HasMorePermissions` (cuenta también lo que dan los roles de organización). Lo decide `CompanyDelegationGuard`.
- **Candidatos:** personas activas de la organización sin membresía en esa empresa. Cada fila trae `memberId`, `displayName` y el correo tapado (`PersonalDataMask`); se busca y ordena solo por nombre.
- **Invitaciones desde la empresa** (`CompanyInvitationPolicy`): con `users.invite`, valen para las que incluyen a esa empresa; sin él, solo las que son únicamente de esa empresa (sin roles de organización ni otras empresas). Las demás responden 404 `Invitations.Invitation.NotFound`. Cada fila de miembros trae `invitationId` e `invitationExpiresAtUtc` solo si quien mira la puede resolver.
- La membresía de empresa no cambia la de la organización ni el acceso a otras empresas.
- Las empresas ordenan por `name`, `taxId`, `timeZoneId`, `memberCount`, `status` y `createdAtUtc`; los miembros, como Usuarios salvo el alta.

## Configuración y dominios de correo

La cabecera usa el nombre guardado. Muestra cantidades de dominios solo si la respuesta contiene la lista completa, sin búsqueda ni filtros. Desde un pendiente de Inicio se abre la lista con `domainStatus=Pending`.

**El ciclo de un dominio de correo:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Se agrega el dominio"]
  A -->|"Ya está registrado"| X["409: no se agrega"]
  A -->|"Está libre"| B["Pendiente: se muestra un registro TXT"]
  B -->|"Verificar y el TXT está"| C["Verificado: administra esos correos"]
  B -->|"Quitar"| E["Quitado: lo ya administrado sigue así"]
  C -->|"Quitar"| E
```

Al guardar un cambio de nombre se vuelve a pedir el perfil que usan Inicio y el menú. El editor conserva la versión de la lectura inicial hasta que se guarda o se carga otra versión. Ante un conflicto, «Ver lo nuevo» pide confirmar antes de descartar el borrador. Al perder la gestión se descartan la edición y los diálogos abiertos.

| Ruta | Permiso | Qué hace |
|---|---|---|
| `GET /api/organization/settings` · `PUT /api/organization/settings` | `settings.read` · `settings.manage` | nombre, idioma y región, zona horaria y moneda, con versión |
| `GET /api/organization/settings/domains/paged` | `settings.read` | dominios con `search`, `status` y `managedEmailCount` |
| `POST /api/organization/settings/domains` · `POST /api/organization/settings/domains/{domainId}/verify` · `DELETE /api/organization/settings/domains/{domainId}` | `settings.manage` | registrar (`[Idempotent]`), verificar por TXT y quitar |

- Las opciones salen de `GET /api/reference-data` ([datos de referencia](/rules/datos-de-referencia)).
- `GET /api/organization/settings/domains` devuelve la primera página como array: está deprecada y declara su sucesora en OpenAPI.
- Un dominio es único entre organizaciones (409 `Settings.TenantDomain.AlreadyExists`). Verificarlo consulta el TXT del DNS (`Settings.TenantDomain.TxtNotFound`, `Settings.TenantDomain.DnsUnavailable`) y deja administrados por la organización (`ManagedByTenantId`) los métodos de ingreso de ese dominio, los de hoy y los futuros.
- Un correo administrado sirve para entrar solo mientras haya una membresía activa. Quitar el dominio frena las asociaciones nuevas y conserva las que ya hay, para que quien salió no recupere el acceso Personal por ese correo.

## Página pública

**Los estados de la página pública:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  S["Todavía no hay página"] -->|"Primer guardado"| A["Borrador"]
  A -->|"Publicar"| B["Publicada"]
  B -->|"Despublicar"| A
  A -->|"Plataforma la bloquea"| C["Despublicada por la plataforma"]
  B -->|"Plataforma la bloquea"| C
  C -->|"Plataforma la habilita"| A
```

| Ruta | Permiso | Qué hace |
|---|---|---|
| `GET /api/organization/public-page` · `PUT /api/organization/public-page` | `publicpage.manage` | leer y guardar el borrador, con versión; guardar también cambia la dirección (slug) |
| `POST /api/organization/public-page/publish` · `POST /api/organization/public-page/unpublish` | `publicpage.manage` | publicar y despublicar |

- La dirección se valida con `TenantSlug` y se consulta con `GET /api/public-site/slug-availability`; reservada da `Tenancy.TenantSlug.Reserved` y tomada, `Tenancy.TenantSlug.Taken` (también si dos chocan en el índice único).
- El logo se valida por firma y tamaño (`PublicPage.MaximumLogoBytes`) y se guarda como bytes; nunca una URL. Los demás límites y textos están en `PublicPageErrors` (`PublicSite.PublicPage.*`).
- Publicar registra `PublishedAtUtc` la primera vez y después de cada retiro. Una página despublicada por Plataforma no se vuelve a publicar hasta que la habilite: 409 `PublicSite.PublicPage.PublishBlocked`.
- Inicio muestra la página en borrador o despublicada a quien tiene `publicpage.manage` (`PublicPagePendingItems`). Lo que ve el visitante está en [sitio público](/features/sitio-publico).

## Marca

[Marca](/features/marca) permite elegir los colores y la letra de la aplicación en el acceso de Empresa. La organización comparte la configuración entre sus empresas. Cada miembro activo recibe el resumen al cargar su perfil. Para consultar las versiones hace falta `settings.read` y para guardar, `settings.manage`.

## Auditoría

| Ruta | Permiso | Qué hace |
|---|---|---|
| `GET /api/organization/audit` | `audit.read` | entradas traducidas, con cursor y filtros de período, tema, búsqueda, quién y canal (`channel`, `WhatsApp` o `Mcp`) |
| `GET /api/organization/audit/actors/paged` | `audit.read` | las opciones de «Quién», de a 10 |

- El día se interpreta en la zona de la organización; los datos de contacto y fiscales van enmascarados. La consulta no cuenta toda la tabla.
- «Quién» muestra el nombre y el correo de la persona (solo el nombre si ya no es miembro). Las opciones van en este orden: personas, «Sistema», «Plataforma» e «Integración», cada una si tiene alguna entrada. El filtro acepta `actorId` o `actorKind` (`User`, `System`, `PlatformOperator`, `Integration`); otro valor da 400 `Validation.Failed`.
- `GET /api/organization/audit/actors` devuelve las primeras 10 opciones como array: está deprecada.
- Las acciones de Plataforma sobre la organización (por ejemplo, aprobarla) entran en el mismo listado como «Plataforma», sin el operador, el motivo ni la IP.

### Presentación de auditoría de organización

| Acción | Entrada |
|---|---|
| invitar | «Invitó a …» con el correo enmascarado, las empresas y sus roles |
| sumar a una empresa | «Agregó a …» con «Roles en la empresa» |
| revocar una invitación | solo la invitación, tenga o no cuenta la persona: «Estado: Invitación pendiente → Invitación revocada» |
| reenviar | la invitación revocada y la nueva |
| quitar de la organización, también por la baja de su cuenta o al purgar la invitación vencida de quien no tiene cuenta (por el Sistema) | «Quitó a …» con los «Roles de la organización» y los «Roles en la empresa» que tenía |
| purgar la invitación vencida de quien tiene cuenta y no entró (por el Sistema) | «Cambió el acceso de …» por cada empresa, con los «Roles en la empresa» que tenía, y «Cambió los roles de …» si tenía «Roles de la organización» |
| crear una empresa | «Creó la empresa …» con «Nombre» |
| cambiar los roles en un lugar | una sola entrada, ver [Roles y permisos](/features/roles#auditoría) |
| vencer una invitación | «Venció la invitación a …», por el Sistema, con la fecha en que venció y las empresas que tenía |

- Lo arma `AccessChangeTrail`: el miembro, las membresías y los roles de esa persona en el mismo guardado no dejan entrada propia. `OrganizationAuditEntryBuilder` fija el orden de los cambios y nunca muestra un identificador interno.
- Un campo se muestra solo si tiene su nombre en `Field.*` de `Audit.resx` y un valor que se puede mostrar, en el idioma de quien mira ([auditoría](/rules/auditoria)).
- Quien no tiene nombre se nombra por el correo o el teléfono de su última invitación, enmascarado. Si ya se purgó, por el que guardó su miembro (`InvitedContact`), y si no, por su correo verificado.
- El vencimiento lo registra una sola vez `InvitationExpiryWriter`. Lo llama `InvitationExpiryService` con el [aviso que deja cada invitación](/architecture/trabajos-de-fondo#avisos-con-fecha) para el minuto en que vence, en cualquier estado de la organización, y quien cierra una invitación ya vencida (revocar, reenviar, reemplazarla desde «Cargar teléfonos», quitar a la persona o borrar su cuenta), antes de sacarle las empresas.

## Lo que propone y lee el asistente

- `OrganizationUserActionSource` declara `users.invite@1` (pide `users.invite`), `users.edit@1` y `users.remove@1` (piden `users.manage`). Cada una abre su pantalla de siempre y guarda la persona por las rutas de arriba; qué roles cambia lo decide `OrganizationUserRoleChangePolicy`, la misma regla que «Guardar cambios» ([Asistente](/features/asistente)).
- `OrganizationUserAccessActionSource` declara `users.invitation.resend@1` (pide `users.invite`) y `users.status.edit@1` (pide `users.manage`). Reenviar se confirma con un botón y avisa que sale otro mensaje. Su destino es la invitación vigente o vencida: al reenviarla deja de valer y un segundo intento no manda otra. Dar de baja o reactivar se confirma en la ficha. Ninguna sale por MCP: la invitación la firma una persona y el cambio de estado se revisa en pantalla. Ambas esperan la calificación del modelo.
- Lecturas para el asistente y el servidor [MCP](/features/mcp): `OrganizationUserReadSource` (`org_users`, `org_find_person`, `org_invitations`, con `users.read`, y `org_pending`), `CompanyReadSource` (`org_companies` con `companies.read`, `org_company_members` con `company.members.read`) y `OrganizationAuditReadSource` (`org_audit` con `audit.read`).

## Carpetas

| Carpeta | Responsabilidad |
|---|---|
| `src/ArquitecturaBaseMultitenant.Domain/Tenancy` | organización, miembros, empresas, membresías, dirección y dominios |
| `src/ArquitecturaBaseMultitenant.Domain/PublicSite` | contenido, logo y publicación de la página |
| `src/ArquitecturaBaseMultitenant.Domain/Branding` | la regla de los colores de la marca, sus letras y sus errores |
| `src/ArquitecturaBaseMultitenant.Domain/Invitations` | invitaciones |
| `src/ArquitecturaBaseMultitenant.Application/Services/OrganizationUsers` | usuarios, estados, pendientes, acciones y lecturas |
| `src/ArquitecturaBaseMultitenant.Application/Services/Companies` | empresas, miembros, candidatos e invitaciones de empresa |
| `src/ArquitecturaBaseMultitenant.Application/Services/Invitations` | emisión, retención y vencimiento de invitaciones |
| `src/ArquitecturaBaseMultitenant.Application/Services/OrganizationSettings` | configuración y dominios de correo |
| `src/ArquitecturaBaseMultitenant.Application/Services/PublicSite` | edición y publicación de la página |
| `src/ArquitecturaBaseMultitenant.Application/Services/Auditing` | auditoría de la organización |
| `src/ArquitecturaBaseMultitenant.Application/Services/Legal` | la regla de la última Dueña |
| `src/ArquitecturaBaseMultitenant.Application/Validation/OrganizationUsers` | validación de Usuarios |
| `src/ArquitecturaBaseMultitenant.Application/Validation/Companies` | validación de Empresas |
| `src/ArquitecturaBaseMultitenant.Application/Validation/OrganizationSettings` | validación de Configuración y dominios |
| `src/ArquitecturaBaseMultitenant.Application/Validation/Auditing` | validación de los filtros de auditoría |
| `src/ArquitecturaBaseMultitenant.Api/Controllers/Organization` | rutas HTTP finas |
| `src/ArquitecturaBaseMultitenant.Api/Contracts/Organization` | entradas y salidas HTTP |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Configurations/Tenant` | esquema privado y RLS |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Readers` | listados, estados y auditoría |
| `src/ArquitecturaBaseMultitenant.Infrastructure/BackgroundJobs` | vencimiento y retención de invitaciones |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Tenancy` | reglas puras |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Services/OrganizationUsers` | casos de uso de Usuarios |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Services/Companies` | casos de uso de Empresas |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Organization` | HTTP, aislamiento y flujo real |

## Lo verifica

- Domain: `TenantTests`, `MemberTests`, `CompanyTests`, `TenantDomainTests` y `ReservedTenantSlugTests` (transiciones y valores válidos), y `BrandPaletteRuleTests` (ningún color deja un texto ilegible).
- Application: `OrganizationUserStatePolicyTests` (el estado y su precedencia), `CompanyServiceTests` y `LastCompanyAdminGuardTests` (el último Administrador), e `InvitationExpiryServiceTests` (las tandas del vencimiento y qué lleva cada entrada).
- API (Docker): `OrganizationUsersTests` (rutas, la última Dueña, 404 ajeno), `MemberStateParityTests` (el SQL y la política dan el mismo estado), `CompaniesTests` y `CompanyAdminTests` (empresas, miembros e invitaciones de empresa) y `DelegatedAdministrationTests` (los 403 de delegación).
- API, invitaciones, configuración y auditoría (Docker): `InvitationDeliveryTests` (el estado de entrega), `InvitationRetentionTests` e `InvitationRetentionAdversarialTests` (qué se borra, qué queda, a quién conserva un módulo y qué roles se liberan, también sin estar activa), `OrganizationSettingsTests`, `OrganizationDomainsTests`, `PublicPagesTests` (borrador, dirección y publicación), `OrganizationAuditTests` (entradas, filtros, «Quién» y vencimiento) y `ListSortTests` (los órdenes).
- Asistente: `OrganizationUserActionSourceTests` y `AssistantActionContractTests`.

---

*Revisado el 28/12/2026.*
