# Organizaciones y administración B2B

**Revisado:** 2026-12-20

**Cierre visual de Usuarios · Decisión 329.** [U15 y M18](../plans/modernizacion-visual/etapas/v7b-usuarios/spec.md#cierre-visual-de-usuarios) requieren confirmar la quita de una empresa y conservar los demás vínculos. La versión actual de la ficha guarda al seleccionar la acción. Adaptación prevista en F3.

**Diseño V7B.** [Marco aprobado en Genérico](../plans/modernizacion-visual/etapas/v7b-usuarios/spec.md#marco-de-navegación-aprobado). Usuarios se revisa con Administración y Gestión de usuarios visibles en escritorio. En celular se entra desde Más. Mantener el contexto de la lista al volver de la consulta o la edición. La adopción en aplicación queda pendiente.

**Referencia visual.** [Tandas aprobadas en Genérico](../plans/modernizacion-visual/etapas/v7b-usuarios/spec.md#listas-de-las-tandas-02-a-04). En Miembros y Cuentas se distingue una entrega sin confirmar de la aceptación de la invitación. El rol de empresa y los permisos de operador conservan sus límites. La adaptación de estas listas está pendiente.

El lado empresa de una cuenta: cada organización tiene su gente, sus empresas, su configuración, sus dominios de correo, su página pública y su auditoría. La usan el Dueño y quienes tienen permisos de organización o de empresa. El tenant sale siempre del claim `tenant_id`, nunca del host ([multitenancy](../architecture/multitenancy.md)); los permisos, de [roles](roles.md). Manual: [Tu organización](../manual/organizacion/index.mdx).

**Diseño de Usuarios pendiente de adopción.** La [referencia compacta](../plans/modernizacion-visual/etapas/v7b-usuarios/spec.md#referencia-visual-aprobada-el-18122026) separa la consulta rápida de la edición y concentra las acciones permitidas en el menú de la fila. Los permisos, el contrato y el comportamiento vigente se mantienen.

**Diseño de accesos.** La [decisión 326](../plans/modernizacion-visual/etapas/v7b-usuarios/spec.md#siete-listas-de-accesos) define la consulta breve de Empresas, Miembros y Roles de empresa. La implementación sigue pendiente. La pertenencia se modifica dentro de la empresa elegida.

## Consulta y acciones en pantalla

El nombre de la empresa abre una consulta breve. El menú de la fila separa Miembros, Roles y las operaciones de administración. En Miembros se distingue la invitación de la pertenencia activa. La consulta relee la página autorizada y comprueba el identificador. Ir a la ficha del usuario requiere acceso a Usuarios. Cambiar la pertenencia a una empresa no modifica el acceso a otra. Al regresar se recuperan la pestaña, la búsqueda y la posición de la lista cuando siguen disponibles.

## Alta de una organización

- El registro (`POST /api/auth/business-signup`) es de [Identidad](identidad.md). `BusinessOrganizationCreator` crea la organización, su primera empresa (CUIT opcional) y su dirección; `TenantSpaceProvisioner` crea la configuración, los roles de sistema y la membresía del creador como Dueño (`TenantAdmin`) y Administrador (`CompanyAdmin`) de esa empresa.
- Con registro abierto la organización queda `Active`; con aprobación, `PendingApproval` hasta que [Plataforma](plataforma.md) la apruebe.
- El alta no crea un espacio Personal ni la página pública: la página nace la primera vez que se guarda.

## Usuarios e invitaciones

- En Usuarios, la lista y la ficha exponen reenvío y revocación de invitaciones pendientes o vencidas con identificador bajo `users.invite`. Los cambios de acceso y las bajas de miembros dependen de `users.manage`. La autoridad final sigue en el servidor. Volver desde la ficha conserva la consulta de la misma cuenta y organización. Ver [manual](../manual/organizacion/usuarios.mdx).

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
| `Expired` | Invitación vencida | invitada, con la invitación pendiente y vencida |
| `Invited` | Invitación pendiente | invitada, con la invitación pendiente vigente |
| `PendingDeletion` | Por borrar | activa, y pidió borrar su cuenta |
| `Active` | Activo | membresía y cuenta activas |
| `Inactive` | De baja | todo lo demás |

- Cada persona tiene un solo estado y los conteos suman el total. El conteo de estado ignora el estado elegido y conserva la empresa; el de empresa, al revés.
- La búsqueda de Usuarios y de miembros de empresa (`MemberSearch`) encuentra por nombre, por cualquier correo verificado y por el correo de una invitación pendiente, sin acentos ni mayúsculas.
- Usuarios ordena por `displayName`, `email`, `state`, `invitationDelivery`, `invitationExpiresAtUtc` y `createdAtUtc`; lo vacío va al final y un estado ordena por su circuito ([paginado](../rules/paginado-y-busqueda.md)).
- **La última Dueña:** quitarle a una Dueña el rol, la membresía o el acceso responde 409 `Tenancy.Member.LastTenantAdmin` si no queda otra Dueña activa en esa organización. La baja de una cuenta responde 409 `Legal.AccountDeletion.LastAdmin` ([datos personales](../rules/datos-personales.md)). Las dos usan `LastTenantAdminGuard` con el lock `ITenantAdminLock`.
- Nadie se da de baja a sí mismo: 403 `Tenancy.Member.CannotDisableSelf`.
- **Nadie da lo que no tiene** ([ADR 0061](../decisions/0061-nadie-da-lo-que-no-tiene.md), regla en [permisos](../rules/permisos.md)): dar o quitar un rol con permisos que quien pide no tiene responde 403 `Tenancy.Member.RolesNotHeld`; cambiarle los roles, dar de baja, reactivar o quitar a quien tiene más permisos, 403 `Tenancy.Member.HasMorePermissions`. Sobre uno mismo siempre pasa; reenviar, revocar o quitar a un invitado no pide nada. Lo decide `OrganizationDelegationGuard`.
- **Invitar:** la emisión y el encolado son de `InvitationIssuer`, compartido con Plataforma. Cada invitación vence a los `InvitationOptions.LifetimeDays` y da los roles que pide recién cuando la persona acepta ([aceptar una invitación](identidad.md#invitaciones)). Ya invitado ese correo: 409 `Invitations.Invitation.AlreadyPending`.
- **Topes de correo** ([ADR 0063](../decisions/0063-topes-de-correo-de-la-plataforma.md)): por persona que invita, por organización y global, en 24 horas móviles. Al llegar responde 429 `Messaging.Email.DailyLimit` con `retryAfter` y no guarda nada. Los valores están en `EmailQuotaOptions`. Las invitaciones por teléfono son del módulo [WhatsApp](whatsapp.md).
- **Estado de entrega** ([ADR 0066](../decisions/0066-lo-que-no-se-sabe-si-salio.md)): no se guarda; `InvitationDeliveryProjection` lo deriva de la cola al leer: `Pending`, `Sent`, `Uncertain` («Sin confirmar») o `Failed`. Sin invitación pendiente, `null`.
- Reenviar o revocar una invitación que no existe, o de otra organización, responde 404 `Invitations.Invitation.NotFound`; una propia que ya no está pendiente, 400 `Invitations.Invitation.Invalid`.
- **Retención y vencimiento:** las invitaciones cerradas se borran a los días que fija Plataforma (`closedInvitationRetentionDays`), salvo la última de cada destino de cada persona, con `InvitationRetentionService` ([ADR 0062](../decisions/0062-retencion-de-los-datos-del-ingreso.md)). «Vencida» no se guarda: sale de la fecha.
- **El fin de una membresía** (quitar a alguien, revocar la última invitación de quien no entró, la baja de su cuenta) avisa a los módulos por `IMembershipEndParticipant`, en la misma transacción; Formularios borra ahí los datos de esa persona. Lo avisan `OrganizationUserAccessRemover` y `MembershipDeletionParticipant`.
- Dar de baja, quitar o cambiarle los roles a alguien avisa a los `IMemberAccessObserver` igual que editar un rol ([roles](roles.md#escrituras)).
- La ficha suma las pestañas que aporta un módulo (`userDetailTabs`), como «Datos» de Formularios.

## Empresas y membresías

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
- El número fiscal se valida con `TaxId` y el tipo de empresas del país de la organización (`organizationCountryCode` de `/api/me`); uno inválido da 400 `TaxIds.TaxId.Invalid`, y repetido en la organización, 409 `Tenancy.Company.TaxIdAlreadyUsed` (`UniqueKeys.CompanyTaxId`) ([identificación fiscal](../rules/identificacion-fiscal.md)).
- Sin zona elegida, la empresa toma la de la organización. Dar de baja una empresa conserva datos y miembros; administrar sus miembros pide reactivarla (409 `Tenancy.Company.Inactive`).
- Quien crea una empresa queda como su Administrador (`CompanyAdmin`).
- Estados de un miembro (`CompanyMemberStatePolicy`): `Invited`, `Active`, `PendingDeletion` e `Inactive`. A diferencia de Usuarios, una invitación vencida sigue como `Invited`; el filtro `state=Expired` trae solo las vencidas, con el reloj UTC del servidor.
- No se puede quitar ni dar de baja al último Administrador activo: 409 `Companies.Membership.LastCompanyAdmin` (`LastCompanyAdminGuard`).
- Sumar a quien ya es miembro da 409 `Companies.Membership.AlreadyExists`; a quien no está activo en la organización, 409 `Companies.Membership.MemberInactive`; una membresía que no existe, 404 `Companies.Membership.NotFound`.
- Por la ADR 0061, en una empresa: 403 `Companies.Membership.RolesNotHeld` y `Companies.Membership.HasMorePermissions` (cuenta también lo que dan los roles de organización). Lo decide `CompanyDelegationGuard`.
- **Candidatos:** personas activas de la organización sin membresía en esa empresa. Cada fila trae `memberId`, `displayName` y el correo tapado (`PersonalDataMask`); se busca y ordena solo por nombre.
- **Invitaciones desde la empresa** (`CompanyInvitationPolicy`): con `users.invite`, valen para las que incluyen a esa empresa; sin él, solo las que son únicamente de esa empresa (sin roles de organización ni otras empresas). Las demás responden 404 `Invitations.Invitation.NotFound`. Cada fila de miembros trae `invitationId` e `invitationExpiresAtUtc` solo si quien mira la puede resolver.
- La membresía de empresa no cambia la de la organización ni el acceso a otras empresas.
- Las empresas ordenan por `name`, `taxId`, `timeZoneId`, `memberCount`, `status` y `createdAtUtc`; los miembros, como Usuarios salvo el alta.

## Configuración y dominios de correo

La cabecera usa el nombre guardado. Muestra cantidades de dominios solo si la respuesta contiene la lista completa, sin búsqueda ni filtros. Desde un pendiente de Inicio se abre la lista con `domainStatus=Pending`.

Al guardar un cambio de nombre se vuelve a pedir el perfil que usan Inicio y el menú. El editor conserva la versión de la lectura inicial hasta que se guarda o se carga otra versión. Ante un conflicto, «Ver lo nuevo» pide confirmar antes de descartar el borrador. Al perder la gestión se descartan la edición y los diálogos abiertos.

| Ruta | Permiso | Qué hace |
|---|---|---|
| `GET /api/organization/settings` · `PUT /api/organization/settings` | `settings.read` · `settings.manage` | nombre, idioma y región, zona horaria y moneda, con versión |
| `GET /api/organization/settings/domains/paged` | `settings.read` | dominios con `search`, `status` y `managedEmailCount` |
| `POST /api/organization/settings/domains` · `POST /api/organization/settings/domains/{domainId}/verify` · `DELETE /api/organization/settings/domains/{domainId}` | `settings.manage` | registrar (`[Idempotent]`), verificar por TXT y quitar |

- Las opciones salen de `GET /api/reference-data` ([datos de referencia](../rules/datos-de-referencia.md)).
- `GET /api/organization/settings/domains` devuelve la primera página como array: está deprecada y declara su sucesora en OpenAPI.
- Un dominio es único entre organizaciones (409 `Settings.TenantDomain.AlreadyExists`). Verificarlo consulta el TXT del DNS (`Settings.TenantDomain.TxtNotFound`, `Settings.TenantDomain.DnsUnavailable`) y deja administrados por la organización (`ManagedByTenantId`) los métodos de ingreso de ese dominio, los de hoy y los futuros.
- Un correo administrado sirve para entrar solo mientras haya una membresía activa. Quitar el dominio frena las asociaciones nuevas y conserva las que ya hay, para que quien salió no recupere el acceso Personal por ese correo.

## Página pública

| Ruta | Permiso | Qué hace |
|---|---|---|
| `GET /api/organization/public-page` · `PUT /api/organization/public-page` | `publicpage.manage` | leer y guardar el borrador, con versión; guardar también cambia la dirección (slug) |
| `POST /api/organization/public-page/publish` · `POST /api/organization/public-page/unpublish` | `publicpage.manage` | publicar y despublicar |

- La dirección se valida con `TenantSlug` y se consulta con `GET /api/public-site/slug-availability`; reservada da `Tenancy.TenantSlug.Reserved` y tomada, `Tenancy.TenantSlug.Taken` (también si dos chocan en el índice único).
- El logo se valida por firma y tamaño (`PublicPage.MaximumLogoBytes`) y se guarda como bytes; nunca una URL. Los demás límites y textos están en `PublicPageErrors` (`PublicSite.PublicPage.*`).
- Publicar registra `PublishedAtUtc` la primera vez y después de cada retiro. Una página despublicada por Plataforma no se vuelve a publicar hasta que la habilite: 409 `PublicSite.PublicPage.PublishBlocked`.
- Inicio muestra la página en borrador o despublicada a quien tiene `publicpage.manage` (`PublicPagePendingItems`). Lo que ve el visitante está en [sitio público](sitio-publico.md).

## Auditoría

| Ruta | Permiso | Qué hace |
|---|---|---|
| `GET /api/organization/audit` | `audit.read` | entradas traducidas, con cursor y filtros de período, tema, búsqueda y quién |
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
| revocar una invitación | solo la invitación: «Estado: Invitación pendiente → Invitación revocada» |
| reenviar | la invitación revocada y la nueva |
| quitar de la organización, también por la baja de su cuenta | «Quitó a …» con los «Roles de la organización» y los «Roles en la empresa» que tenía |
| crear una empresa | «Creó la empresa …» con «Nombre» |
| cambiar los roles en un lugar | una sola entrada, ver [roles](roles.md#auditoría) |
| vencer una invitación | «Venció la invitación a …», por el Sistema, con la fecha en que venció |

- Lo arma `AccessChangeTrail`: el miembro, las membresías y los roles de esa persona en el mismo guardado no dejan entrada propia. `OrganizationAuditEntryBuilder` fija el orden de los cambios y nunca muestra un identificador interno.
- Un campo se muestra solo si tiene su nombre en `Field.*` de `Audit.resx` y un valor que se puede mostrar, en el idioma de quien mira ([auditoría](../rules/auditoria.md)).
- Quien no tiene nombre se nombra por el correo de su invitación, o por su correo verificado, enmascarado.
- El vencimiento lo registra una sola vez `InvitationExpiryJob` (trabajo programado cada hora, una vez entre copias y por organización con `TenantJobRunner`), también si la invitación se revocó o reenvió ya vencida.

## Lo que propone y lee el asistente

- `OrganizationUserActionSource` declara `users.invite@1` (pide `users.invite`), `users.edit@1` y `users.remove@1` (piden `users.manage`). Cada una abre su pantalla de siempre y guarda la persona por las rutas de arriba; qué roles cambia lo decide `OrganizationUserRoleChangePolicy`, la misma regla que «Guardar cambios» ([Asistente](asistente.md)).
- Lecturas para el asistente y el servidor [MCP](mcp.md): `OrganizationUserReadSource` (`org_users`, `org_find_person`, `org_invitations`, con `users.read`, y `org_pending`), `CompanyReadSource` (`org_companies` con `companies.read`, `org_company_members` con `company.members.read`) y `OrganizationAuditReadSource` (`org_audit` con `audit.read`).

## Carpetas

| Carpeta | Responsabilidad |
|---|---|
| `src/ArquitecturaBaseMultitenant.Domain/Tenancy` | organización, miembros, empresas, membresías, dirección y dominios |
| `src/ArquitecturaBaseMultitenant.Domain/PublicSite` | contenido, logo y publicación de la página |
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
| `src/ArquitecturaBaseMultitenant.Infrastructure/BackgroundJobs` | vencimiento de invitaciones |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Tenancy` | reglas puras |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Services/OrganizationUsers` | casos de uso de Usuarios |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Services/Companies` | casos de uso de Empresas |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Organization` | HTTP, aislamiento y flujo real |

## Lo verifica

- Domain: `TenantTests`, `MemberTests`, `CompanyTests`, `TenantDomainTests` y `ReservedTenantSlugTests` (transiciones y valores válidos).
- Application: `OrganizationUserStatePolicyTests` (el estado y su precedencia), `CompanyServiceTests` y `LastCompanyAdminGuardTests` (el último Administrador).
- API (Docker): `OrganizationUsersTests` (rutas, la última Dueña, 404 ajeno), `MemberStateParityTests` (el SQL y la política dan el mismo estado), `CompaniesTests` y `CompanyAdminTests` (empresas, miembros e invitaciones de empresa) y `DelegatedAdministrationTests` (los 403 de delegación).
- API, invitaciones, configuración y auditoría (Docker): `InvitationDeliveryTests` (el estado de entrega), `InvitationRetentionTests` (qué se borra y qué queda), `OrganizationSettingsTests`, `OrganizationDomainsTests`, `PublicPagesTests` (borrador, dirección y publicación), `OrganizationAuditTests` (entradas, filtros, «Quién» y vencimiento) y `ListSortTests` (los órdenes).
- Asistente: `OrganizationUserActionSourceTests` y `AssistantActionContractTests`.
