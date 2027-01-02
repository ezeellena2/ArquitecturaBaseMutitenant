---
title: "Permisos"
icon: "key"
---

<Info>
**Regla:** cuando una ruta exige una facultad, se autoriza por **permiso, nunca por rol**. Declarar el acceso identifica a quién se dirige la ruta. Los permisos se agrupan en organización, empresa, personal y Plataforma.
</Info>

**En qué orden se comprueba un pedido a una ruta protegida:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#ECFDF5','primaryBorderColor':'#059669','primaryTextColor':'#064E3B','lineColor':'#059669','edgeLabelBackground':'#ECFDF5','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Sesión de una cuenta activa; si no, 401"] -->|"Pasa"| B["Organización, membresía y acceso válidos; si no, 403"]
  B -->|"Pasa"| L["Términos vigentes aceptados; si no, 403"]
  L -->|"Pasa"| C["Módulo prendido, si la ruta es de uno; si no, 404"]
  C -->|"Pasa"| D["Permiso; si falta, 403 (empresa ajena, 404)"]
  D -->|"Pasa"| E["Se ejecuta la operación"]
```

## Cómo se hace
1. **Organización:** `[Access(Business)] [HasPermission(Permissions.Users.Manage)]`. Si alcanza uno de dos permisos de organización, usá `[HasAnyPermission(primero, segundo)]` con dos constantes del catálogo. La operación controla además la visibilidad del recurso. Dos atributos separados exigen ambos permisos.
2. **Empresa** (con `{companyId}` en la ruta): `[HasCompanyPermission(Permissions.Company.Members.Manage)]`. Si un permiso de la organización también alcanza, va de segundo: `[HasCompanyPermission(Permissions.Company.Members.Read, organizationPermission: Permissions.Companies.Read)]`.
3. Una empresa ajena o inexistente da 404 `Tenancy.Company.NotFound`; el 403 queda para una propia sin el permiso.
4. **Plataforma:** `[HasPlatformPermission(PlatformPermissions.Tenants.Manage)]`.
5. **Persona:** `[Access(Consumer)]` sin permiso, porque tiene los `personal.*` sobre su espacio. Sobre un dato compartido decide `PartyPolicy` ([Aislar organizaciones](/rules/multitenancy)).
6. **Un permiso nuevo** sigue la [receta](/guides/permiso-nuevo):
   - se declara en `Permissions.cs` (organización y empresa), `PersonalPermissions.cs` o `PlatformPermissions.cs`, y en su lista (`All`, `OrganizationScoped` o `CompanyScoped`);
   - lleva `Permission.<código>` y `PermissionDescription.<código>` en `Permissions.resx` y `.en.resx`;
   - el seed se lo da a TenantAdmin, a CompanyAdmin o al operador técnico inicial; uno `personal.*` no va a ningún rol;
   - si cambia una plantilla de `SystemRoles`, una migración actualiza los roles de sistema guardados y avanza la generación `t:<organización>:roles`. Fuera de eso, nadie invalida la caché a mano ([Caché](/rules/cache)).

### Los catálogos
- Organización y empresa: `Domain/Authorization/Permissions.cs`, sin prefijo de acceso (`users.read`); los de empresa empiezan con `company.`. Qué permite cada uno: [Roles y permisos](/features/roles).
- Plataforma: el catálogo efectivo es `PlatformPermissions.All`, el del núcleo más lo que aporta cada módulo instalado. Ningún selector fija su total ni ofrece permisos de un módulo retirado; cada guía de retiro saca los suyos.
- Los de Plataforma se asignan uno por uno a operadores exclusivos de Plataforma, sin roles ([ADR 0042](/decisions/0042-operadores-de-plataforma)). Nadie deja sin permisos, suspende ni da de baja al último operador activo con `platform.operators.manage`.

### Un permiso incluye a otro
- El que no sirve sin el «Ver» de su área lo incluye. Lo declara `Permissions.Includes` o `PlatformPermissions.Includes`, y `PermissionInclusions.Compose` exige que lo incluido exista y sea del mismo catálogo y de la misma área (el prefijo hasta el último punto).
- **Lo efectivo** es una sola función, `PermissionInclusions.Effective`: el catálogo más lo incluido, en cadena. Un código que no es del catálogo no permite nada.
- **Guardar** un rol o los permisos de un operador guarda lo pedido más lo incluido (`WithIncluded`). `RolePermissionCache` no descarta un código que esta versión no conoce, porque la versión con la que convive comparte la entrada ([ADR 0060](/decisions/0060-dos-versiones-conviven)). Si un permiso que ya existe pasa a incluir otro, una migración de datos completa los roles y operadores guardados, como `CompleteIncludedPermissions`.

### Nadie da lo que no tiene ([ADR 0061](/decisions/0061-nadie-da-lo-que-no-tiene))
- Quien administra roles, personas u operadores solo da o quita lo que tiene en ese alcance, y solo actúa sobre alguien cuyos permisos tiene todos. Sobre uno mismo siempre pasa; dar el Dueño pide tenerlo todo.
- Un `Guard` por alcance, cada uno con su `Policy` pura: `OrganizationDelegationGuard`, `CompanyDelegationGuard` y `PlatformDelegationGuard`. Releen lo efectivo de quien pide dentro de la transacción, después de los locks. Las mismas `Policy` calculan `grantable` en `GET /api/permissions`, en los roles y en `GET /api/platform/permissions`.
- Los rechazos son 403 propios: `Roles.Role.PermissionsNotHeld`, `Tenancy.Member.RolesNotHeld`, `Companies.Membership.RolesNotHeld`, `Platform.Operator.PermissionsNotHeld` y sus `HasMorePermissions`.

### Cuándo cambia algo
- **Asignados o efectivos:** `GetAssignedOrganizationPermissionsAsync` da los de los roles asignados (decide qué Inicio se ve); la autorización y el perfil usan `GetOrganizationPermissionsAsync`, que suma la lista cerrada `Permissions.OrganizationProjectedFromCompany` de una asignación de empresa activa.
- **Pedir ayuda a Soporte (S1).** `Permissions.EveryActiveMember` agrega `helpdesk.request` a lo efectivo de cada miembro activo con cuenta activa, incluso sin roles o con roles solo de empresa. `PermissionService` comprueba la cuenta y el vínculo de la organización actual. `DelegationPermissionsResolver` los relee en la base al delegar. No modifica los roles asignados, el Inicio ni los permisos de cada empresa. Una integración solo recibe lo que le dan sus roles. `helpdesk.readall` y `helpdesk.request` son independientes. Para consultar el detalle o una captura alcanza cualquiera de los dos con `[HasAnyPermission]`. La operación aplica además la [visibilidad del pedido](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/soporte/spec.md). Crear exige `helpdesk.request`. Con el módulo apagado para la organización, sus rutas de Soporte devuelven 404.
- **Una lectura por requisito:** `PermissionAuthorizationHandler` lee cada proyección cacheada una vez. Quien necesita varias vistas en un pedido las pide juntas con `GetBusinessPermissionsAsync` y compara con `HasCompanyPermissionAsync(granted, …)`.
- **Acciones del asistente** ([ADR 0068](/decisions/0068-acciones-del-asistente)): la IA no tiene permisos propios; el requisito de una acción (`AssistantActionRequirement`) es el atributo de la ruta que guarda.

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| Autorizar por rol, con `IsInRole` o con una política manual de `[Authorize]` | cada organización define sus roles. Los atributos de permiso generan la política adecuada | el [arnés de reglas](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/arneses/README.md#reglas-del-cambio) detecta esos usos y avisa si se retira un permiso o se escribe su clave a mano |
| Un permiso fuera de su catálogo o sin sus textos | no se podría asignar ni mostrar | `PermissionTextsTests`, `PermissionInclusionsTests` |
| Prefijar los permisos de organización con `tenant.` o agregar permisos sin uso | el catálogo define el alcance. Cada permiso debe proteger una operación real | el arnés frena el prefijo en constantes de `Permissions.cs`. `PermissionTextsTests` verifica traducciones. Revisá el uso efectivo, incluidos los permisos de operaciones sin ruta propia |
| Decidir el acceso solo en el front | el back es el que protege | `RouteIsolationMatrixTests` |
| Dar o quitar lo que no se tiene, o actuar sobre alguien con más permisos | escalaría privilegios | `DelegatedAdministrationTests` |
| Un permiso para el asistente, o una acción con un requisito distinto del de su ruta | la IA haría lo que la persona no puede | `AssistantActionDeclarationTests` |
| Incluir un permiso de otra área o catálogo, o leer permisos sin `PermissionInclusions.Effective` | daría acceso sin avisar | `PermissionInclusionsTests` |

## Copiá de
- `Api/Controllers/Organization/RolesController.cs` · la guía [`permiso-nuevo.md`](/guides/permiso-nuevo).

## Lo verifica
- `PermissionAuthorizationTests`: los atributos, la alternativa entre permisos de organización, la empresa de la ruta y una lectura por proyección. En S1 prueba la membresía sin roles y con una sola empresa, la suspensión, el aislamiento entre organizaciones y la integración sin permisos implícitos.
- Los controles del Asistente comprueban que cada variante de lectura cubra al menos uno de los permisos alternativos de la ruta y que una escritura con alternativas no se declare personal. En la revisión manual, comprobá qué datos puede ver cada persona después de entrar.
- `RouteIsolationMatrixTests`: toda ruta con el acceso que no declara y con una empresa de otra organización.
- `PermissionInclusionsTests`: los pares, la cadena y el rechazo de otra área, otro catálogo o un código que no existe.
- `DelegatedAdministrationTests`: cada permiso en los tres alcances, sobre uno mismo, el Dueño y `grantable` igual a la guarda. En S1 compara la delegación de pedir ayuda con la de leer todos los pedidos.
- `PermissionTextsTests`: cada permiso tiene nombre y descripción en español e inglés.

## Detalle
[backend.md §14](/architecture/backend-seguridad#14-autorización) · [Roles y permisos](/features/roles)
