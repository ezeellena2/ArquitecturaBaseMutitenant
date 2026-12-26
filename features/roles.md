---
title: "Roles y permisos"
icon: "shield-check"
description: "El área de referencia: si vas a copiar código, copiá este."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/organizacion/roles) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Autorización dentro de una organización: el catálogo de permisos es global y estable; los roles y sus asignaciones son privados de cada organización, con RLS. La usan quienes administran una organización o una empresa, y es el área de referencia para copiar código. Manual: [Roles y permisos](/manual/organizacion/roles).

## Cómo se decide si alguien puede

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["La persona hace un pedido"] --> B["Se juntan los permisos de sus roles"]
  B --> C["Cada rol cuenta solo donde vale: toda la organización o una empresa"]
  C --> D["La ruta pide un permiso"]
  D -->|"Lo tiene"| E["Sigue"]
  D -->|"No lo tiene"| F["La API responde 403"]
```

**Por ejemplo:** alguien es Administrador de la empresa Norte y no tiene otro rol. Puede sumar gente a Norte. En Sur, que es de la misma organización, recibe un 403. Y nadie puede armar un rol con un permiso que no tiene.

## Consulta y acciones en pantalla

En Organización → Roles y en la pestaña Roles de una empresa, el nombre abre la consulta breve. Alcance y empresa permiten distinguir nombres repetidos. Consultar los permisos incluidos requiere lectura. Editar sigue sujeto a gestión, delegación y protección de roles de sistema. Borrar no pide delegación, porque solo se borra un rol sin personas. El regreso conserva la lista y la pestaña de origen. Una entrada directa sin contexto vuelve a la lista del área.

## Catálogo y roles de sistema

- `Permissions.All` define las claves de organización y de empresa y su orden; cada una tiene nombre y descripción en `Permissions.resx` y `.en.resx`. `GET /api/permissions` (pide `roles.read`) las entrega por grupo, con `includes` y `grantable`. El catálogo completo y sus inclusiones están en [Permisos](/rules/permisos); no se copian acá.
- `Role` es un recurso de la organización, no un rol de Identity. `TenantAdmin` (Dueño, con `Permissions.All`) y `CompanyAdmin` (Administrador de cada empresa, con los permisos de empresa) son roles de sistema: no se renombran, no se borran ni cambian permisos (403 `Roles.Role.SystemRoleCannotChange`), y su nombre está reservado (409 `Roles.Role.SystemRoleNameReserved`). Los crea `TenantSpaceProvisioner` dentro de cada organización; la seed global no crea organizaciones ni cuentas.
- Solo un `RoleAssignment` de `TenantAdmin` hace Dueño a alguien; `Member` no duplica ese dato. La regla de la última Dueña está en [Organizaciones y empresas](/features/organizaciones#usuarios-e-invitaciones).
- **Un permiso incluye a otro** (`PermissionInclusions`): lo que tiene una cuenta son los permisos de sus roles más lo que incluyen, y guardar un rol guarda lo pedido más lo incluido. Una propuesta del asistente que quita un permiso que otro del rol incluye vuelve al modelo con `Roles.Role.PermissionIncluded`.
- **`roles.assign` («Asignar roles») no habilita ninguna ruta hoy.** Está en el catálogo, en el Dueño y en el editor de roles, e incluye `roles.read`, así que un rol con solo ese permiso permite ver roles y nada más. Dar o quitar roles pide `users.manage` (Usuarios), `users.invite` (al invitar) o `company.members.manage` (en una empresa).

## Alcance: dónde vale un rol

| Alcance (`RoleScope`) | En pantalla | Se asigna |
|---|---|---|
| `Organization` | «Toda la organización» | en la organización, sin empresa |
| `AnyCompany` | «Cada empresa» | en cualquier empresa; el editor no lo ofrece: lo usan los roles de sistema y la API |
| `SpecificCompany` | el nombre de la empresa | solo en esa empresa |

- `RoleAssignment.Check` (Domain) es la única regla, y Usuarios y Empresas la usan por `RoleAssignmentGuard`. Responde 400 `Roles.RoleAssignment.CompanyNotAllowed` (rol de organización en una empresa), `Roles.RoleAssignment.CompanyRequired` (rol de empresa sin empresa) o `Roles.RoleAssignment.CompanyMismatch` (rol de otra empresa).
- Los permisos efectivos cuentan cada asignación solo donde vale (`IRoleReader.ListOrganizationRoleIdsAsync` y `ListCompanyRoleIdsAsync`). Las rutas, `[HasPermission]` y `/api/me` usan los efectivos, con lo que `Permissions.OrganizationProjectedFromCompany` proyecta desde empresas activas; Inicio elige su modo solo con los roles de organización asignados.
- `/api/me` trae en `effectivePermissions.companies` los permisos de cada empresa activa donde la persona es miembro activo, con los de la organización incluidos, igual que los calcula `[HasCompanyPermission]`.

## Rutas

| Ruta | Permiso | Qué hace |
|---|---|---|
| `GET /api/roles/paged` | `roles.read` | lista con `search`, `scope` (`RoleScopeFilter`: `Organization` o `Company`), `companyId` y `onlyOwn` (este exige `companyId`) |
| `GET /api/roles/filter-counts` | `roles.read` | conteos por alcance y empresa (`matching`, `anyCompany`, `companies`) y `total` sin búsqueda |
| `GET /api/roles/{id}` | `roles.read` | ficha del rol |
| `POST /api/roles` · `PUT /api/roles/{id}` · `DELETE /api/roles/{id}` | `roles.manage` | crear (`[Idempotent]`), editar con versión y borrar |
| `GET /api/companies/{companyId}/roles/paged` | `company.members.read` de esa empresa | los roles que se pueden asignar ahí: los de cada empresa y los de esa empresa |

- Filtrar por una empresa trae sus roles y los que valen en cada empresa; una empresa sin clave en `companies` usa `anyCompany`. Una empresa inexistente da 404.
- Los dos listados ordenan por `name`, `type`, `scope`, `userCount`, `permissions` (los que valen en el alcance del rol) y `createdAtUtc`, con desempate por nombre e Id ([paginado](/rules/paginado-y-busqueda)).

## Escrituras

**Lo propio de los roles al crear y editar:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Se guarda un rol"]
  A -->|"Es de sistema"| X["403: no se cambia"]
  A -->|"Es propio"| B["¿Cambia dónde vale y lo usa alguien o una integración?"]
  B -->|"Sí"| Y["409: no puede cambiar dónde vale"]
  B -->|"No"| C["¿Quien pide tiene cada permiso que suma o saca?"]
  C -->|"No"| Z["403: nadie da lo que no tiene"]
  C -->|"Sí"| D["Se guarda, con lo que incluye cada permiso"]
```

**Lo propio de los roles al borrar:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Se pide borrar un rol"]
  A -->|"Es de sistema"| X["403: no se borra"]
  A -->|"Es propio"| B["¿Tiene personas asignadas?"]
  B -->|"Sí"| Y["409: primero hay que sacárselo"]
  B -->|"No"| C["¿Lo usa una integración?"]
  C -->|"Sí"| Z["409: no se borra"]
  C -->|"No"| D["Se borra"]
```

- Validan afuera y guardan en una sola `IUnitOfWork` con `Version`; una versión vieja responde 409. Cada escritura avanza en el mismo commit la generación de la caché de permisos ([Caché](/rules/cache)).
- **Nombre único** por organización + empresa + nombre normalizado, con `NULLS NOT DISTINCT` (`UniqueKeys.RoleName`): se repite entre empresas, no dentro de una ni entre los roles sin empresa. Repetirlo da 409 `Roles.Role.AlreadyExists`, también cuando dos altas chocan en el índice.
- **Nadie da lo que no tiene** ([ADR 0061](/decisions/0061-nadie-da-lo-que-no-tiene)): cada permiso que se agrega o se quita, con lo que incluye, lo tiene que tener quien pide donde vale el rol; si no, 403 `Roles.Role.PermissionsNotHeld`. Lo decide `OrganizationDelegationGuard`, que relee lo de quien pide adentro de la transacción; `OrganizationDelegationPolicy` calcula también `grantable`.
- **Con personas asignadas** (activas, invitadas o dadas de baja: `userCount`), un rol no se borra (409 `Roles.Role.HasUsers`) ni cambia dónde vale (409 `Roles.Role.ScopeChangeHasUsers`); el nombre, la descripción y los permisos se editan siempre. Cambiar el alcance o borrar toma la fila del rol, y las asignaciones la leen compartida: van en serie, y si se borra primero, asignar responde 404 `Roles.Role.NotFound`.
- **Con una credencial de [Integraciones](/features/mcp)** que todavía puede usar el rol, aunque esté vencida, tampoco se borra ni cambia dónde vale: 409 `Roles.Role.HasModuleAssignments`.
- Cuando un rol de organización pierde permisos, `MemberAccessNotifier` avisa en la misma transacción a los `IMemberAccessObserver` lo que le queda a cada persona activa con ese rol (`IRoleReader.ListActiveHoldersAsync`); WhatsApp libera los chats que ya no puede atender ([WhatsApp](/features/whatsapp)).
- Un módulo que vuelve a prenderse, por cualquiera de sus orígenes ([ADR 0069](/decisions/0069-modulos-y-suscripciones)), vuelve a dar los permisos suyos que los roles conservaron: apagarlo no los quita.

## Auditoría

- `Role` es auditable: guarda los permisos antes y después de cada cambio, y todos los que tenía al borrarlo ([auditoría](/rules/auditoria)).
- Los roles de una persona en un lugar (la organización o una empresa) dejan una sola entrada con «Roles de la organización» o «Roles en la empresa», antes y después, por nombre. La arma `RoleAssignmentTrail` desde el ChangeTracker, así que quien los cambia carga primero los que ya tiene ahí.

## Lo que propone y lee el asistente

- `RoleActionSource` declara `roles.create@1` y `roles.edit@1`, que abren el editor con lo propuesto, y `roles.remove@1`, que abre la confirmación de borrar. Piden `roles.manage` y guardan por las rutas de arriba ([ADR 0068](/decisions/0068-acciones-del-asistente), [Asistente](/features/asistente)).
- `RoleReadSource` declara las lecturas `org_roles` (`roles.read`) y `org_role_members` (`roles.read` y `users.read`), que usan el asistente y el servidor [MCP](/features/mcp).

## Recetas

- Para agregar otra área de negocio, seguí [`docs/guides/agregar-un-area.md`](/guides/agregar-un-area) y usá Roles como ejemplo concreto.
- Para sumar una clave al catálogo, seguí [`docs/guides/permiso-nuevo.md`](/guides/permiso-nuevo).

## Carpetas

| Carpeta | Responsabilidad |
|---|---|
| `src/ArquitecturaBaseMultitenant.Domain/Authorization` | catálogo, inclusiones, roles, asignaciones y errores |
| `src/ArquitecturaBaseMultitenant.Application/Models/Roles` | pedidos y respuestas |
| `src/ArquitecturaBaseMultitenant.Application/Services/Roles` | consultas, escrituras, delegación, acciones y lecturas del asistente |
| `src/ArquitecturaBaseMultitenant.Application/Validation/Roles` | validación de pedidos |
| `src/ArquitecturaBaseMultitenant.Api/Authorization` | atributos, políticas y handlers HTTP |
| `src/ArquitecturaBaseMultitenant.Api/Contracts/Organization` | entradas y salidas HTTP |
| `src/ArquitecturaBaseMultitenant.Api/Controllers/Organization` | rutas HTTP finas |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Configurations/Tenant` | esquema privado y RLS |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Readers` | lecturas EF de roles y permisos efectivos |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Repositories` | escrituras EF y lock de Dueño |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Authorization` | reglas puras |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Services/Roles` | casos de uso y delegación |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Organization` | HTTP, aislamiento, versión y flujo real |

## Lo verifica

- Domain: `RoleTests` (el Dueño tiene todo el catálogo), `RoleAssignmentTests` (dónde vale cada alcance) y `PermissionInclusionsTests` (qué incluye cada permiso).
- Application: `RoleServiceTests` y `RoleServiceWriteTests` (reglas de escritura), `OrganizationDelegationPolicyTests` (qué se puede dar y `grantable`) y `PermissionTextsTests` (texto es/en de cada clave).
- API (Docker): `RolesTests` (rutas, 404 ajeno, versión, nombre único), `PermissionInclusionTests` (guardar lo incluido), `PermissionAuthorizationTests`, `RolePersistenceTests` (matriz de permisos efectivos), `DelegatedAdministrationTests` (403 por permisos que no se tienen), `ListSortTests` (orden por personas y permisos), `UserTenantAccessReaderTests`, `OrganizationUsersTests` y `CompaniesTests` (el mismo código de alcance desde Usuarios y Empresas), y `RoleActionSourceTests` (acciones del asistente).
- Contrato cruzado: `ArquitecturaBaseMutitenantFront/src/test/roles-contract.test.ts` lee controller, contratos y OpenAPI del back.

---

*Revisado el 20/12/2026.*
