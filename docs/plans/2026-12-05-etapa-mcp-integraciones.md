# Etapa MCP: integraciones por organización (KAN-341)

**Estado:** en implementación · planificada el 2026-12-05 · ticket [KAN-341](https://ezequielellena0003.atlassian.net/browse/KAN-341) (épico KAN-7) · [ADR 0074](../decisions/0074-ia-integral-reportes-y-mcp.md), pilar 3 y §5.3.

| Parte | Tareas | Estado |
|---|---|---|
| Decisiones de producto | D1–D6 | Hechas por el usuario (2026-12-05; D6, 2026-12-06) |
| Tablero | F0 | Aprobado por el usuario el 2026-12-08, [lienzo v3](https://claude.ai/artifact/8RbHmRz43Kdrb9YU28Ua9i) |
| Contrato | K0, K1 | Hechos |
| Back | B1–B8 | Pendiente |
| Front | F1–F4 | Pendiente |

Un sistema externo (un ERP, un tablero de BI u otro agente) se conecta a una organización por MCP con una **credencial de integración**. Lee lo mismo que lee el Asistente, pide los reportes del motor semántico y crea, edita o da de baja con las mismas acciones del Asistente. No hay código por área para el canal: el MCP es un adaptador genérico del catálogo de capacidades del núcleo.

## Decisiones de producto (2026-12-05)

- **D1 · Alcance:** lecturas, reportes y escrituras. En esta etapa, las escrituras son las siete acciones que ya existen: `users.invite`, `users.edit` y `users.remove`; `roles.create`, `roles.edit` y `roles.remove`, y `catalogoptions.edit`. Las de KAN-334 entran cuando su fuente sume el ejecutor (ver «Deja para las siguientes»). Una escritura por MCP se guarda sin confirmación humana: la confirmación en pantalla de la ADR 0068 rige solo en el chat.
- **D2 · Identidad:** la credencial es una integración de la organización con **roles propios**, asignados como a un miembro: un rol de la organización, o un rol de empresa en una empresa. No depende de quien la creó: sigue andando aunque esa persona se vaya. En la auditoría figura «Integración <nombre>». Quien la crea o la edita solo puede dar roles cuyos permisos tiene (ADR 0061, `PermissionsNotHeld`).
- **D3 · Quién las administra:** la organización, en Configuración › Integraciones, con `integrations.manage`. **Plataforma también las crea**, cuando una organización lo pide, y puede rotarlas y darlas de baja, siempre con motivo. Como cualquier entrada de un operador a una organización, va con `ITenantScope.Enter` y su `SecurityEvent`. El operador ve el secreto una sola vez, igual que la organización.
- **D4 · Vencimiento:** obligatorio. Al crear o rotar se elige 30, 90, 180 o 365 días (90 por defecto). Siete días antes, la campana avisa a quienes tienen `integrations.manage`. Rotar genera un secreto nuevo y el viejo deja de andar en el acto. Dar de baja es definitivo: no hay reactivar, se crea otra.
- **D5 · Módulo:** «Integraciones» (`integrations`) es un módulo aparte, apagado por defecto, que Plataforma enciende por organización. Apagado, la pantalla no aparece, las rutas y el MCP responden 404 y las credenciales no autentican. No depende del Asistente ni gasta IA.
- **D6 · Comentarios del agente (2026-12-06):** el MCP suma `submit_feedback_v1`, para que el agente de afuera cuente lo que no pudo hacer: qué le faltó, qué resultado no esperaba o qué descripción no entendió. Es la única forma de saberlo, porque su conversación no llega acá. El comentario es de la organización, que lo ve en la ficha de la credencial que lo mandó, con `integrations.manage`. Plataforma no lee el texto, que puede traer datos de los clientes de la organización: quien opera la instalación ve solo cuántos llegan por herramienta y por tipo, en una métrica. Se borra a los 90 días, un plazo que fija la plataforma en «Privacidad y retención».
- **Documentación pedida por el usuario:** la ficha `docs/features/mcp.md` (nueva) explica cada herramienta: qué hace, qué permiso pide, sus argumentos y un ejemplo de llamada y de respuesta. Un test la mantiene completa (B7).

## Decisiones técnicas (las tomó quien planificó)

1. **Transporte:** el paquete oficial `ModelContextProtocol.AspNetCore` en `Directory.Packages.props`, con la versión exacta que tenga al menos dos semanas de publicada al programarse. Usa Streamable HTTP en **modo sin estado**, porque la Api corre en varias copias y cualquiera atiende cualquier pedido. Ruta: `POST /mcp`; `GET /mcp` responde 405. En v1 hay solo `tools/list` y `tools/call`: `resources/list` devuelve vacío.
2. **Autenticación:** `Authorization: Bearer <secreto>`, sin OAuth ni `client_credentials`: los clientes MCP de hoy aceptan un encabezado fijo y no siempre un flujo de token. El secreto es `abmi_<prefijo de 8>_<43 caracteres base64url de 32 bytes aleatorios>`. Lo valida un esquema propio (`IntegrationCredentialAuthenticationHandler`), que solo acepta `/mcp`. El cliente OIDC `web` no cambia (ADR 0013).
3. **Dos tablas:**
   - `tenant."IntegrationCredentials"`: `ITenantOwned`, filtro EF, `FORCE RLS` y `prevent_tenant_change`. Guarda el nombre, la descripción, el prefijo, los últimos 4, el estado, el vencimiento, el último uso, quién la creó (persona u operador) y `xmin`.
   - `tenant."IntegrationCredentialRoles"`: la credencial, el rol y la empresa nula. Repite la regla de `RoleAssignment.Check` llamándola, sin copiarla.
   - `identity."IntegrationCredentialSecrets"`: global, para ubicar la credencial antes de conocer la organización, como el registro de números de WhatsApp de la E11. Guarda el prefijo único, `TenantId`, `CredentialId`, el hash SHA-256 del secreto, el vencimiento y la baja. Va con `[NotAudited]` en el hash y se escribe en la misma unidad de trabajo que la fila de la organización. El secreto tiene 256 bits de entropía, así que SHA-256 alcanza y no hace falta un hash lento. La comparación es en tiempo constante.
4. **Quién llama:** `ICurrentUser` suma `IntegrationCredentialId` y el principal de la credencial lleva `access=business`, `tenant_id` y `integration_credential_id`, sin `sub`. `AuditActorKind` suma `Integration` (ADR 0060: el valor se agrega y se lee en un despliegue y se escribe en el siguiente; la columna es texto). La idempotencia y la cuota de identidad parten por la credencial cuando no hay persona.
5. **Permisos de la credencial:** `IPermissionService` suma `GetIntegrationPermissionsAsync(credentialId)`, que proyecta los roles de la credencial con las mismas inclusiones (`PermissionInclusions`) y en la misma forma que `GetBusinessPermissionsAsync`. Ninguna credencial tiene `integrations.manage` efectivo, aunque su rol lo tenga, y nunca se le asigna el rol de sistema Dueño (`Integrations.Credential.OwnerRoleNotAllowed`).
6. **Autorización de cada capacidad:** pasa por `ICapabilityCaller.CanInvokeAsync(access, permissions, module, companyId, ct)`, que deja KAN-335 en `Application/Interfaces/Integrations/Capabilities/` junto con el `CapabilityInvoker` del núcleo. El invocador revalida antes y después de ejecutar, con los arreglos de KAN-101. Esta etapa suma `IntegrationCapabilityCaller`, que pregunta por la credencial, el módulo `integrations` y el módulo de la capacidad. `AssistantCapabilityCaller` no cambia.
7. **Escrituras (enmienda la ADR 0068 para el canal MCP):**
   - **Dónde se guarda:** una `ActionSource` sigue sin escribir ([capas-y-flujo](../rules/capas-y-flujo.md)). La escritura la hace un adaptador del borde, en `Api/Modules/Integrations/Mcp/Writers/`, uno por área con sufijo `McpWriter`, que implementa `IMcpActionWriter`.
   - **Antes de escribir, verifica** (regla del usuario del 2026-12-05: «No pueden "escribir" sin antes verificar»). Cada escritura pasa primero por `ResolveAsync` y `ValidateAsync` de su `ActionSource`, con los permisos de ese momento. Si alguna falla, devuelve ese error y no llama al servicio.
   - **Qué hace el adaptador:** como un controller, resuelve con la `ActionSource` (`ResolveAsync`), arma el pedido de la ruta de `SaveRoute` y llama al mismo `I<X>Service` del controller, con su `IUnitOfWork`. No reescribe validaciones, permisos ni auditoría.
   - **Sin adaptador:** una acción que no tiene uno no se lista por MCP.
   - **Confirmación:** la escritura sin confirmación humana vale solo con una credencial de integración. En el chat, la persona sigue confirmando en la pantalla. Las de `Kind = Create` o con efecto (`Effect != None`) exigen `idempotencyKey`; las de editar y quitar exigen `version`. La idempotencia usa el mismo almacén que `IdempotencyFilter`, con la ruta `mcp:<tool>`.
8. **Cuota:** se agrega el perfil `integrationCall`, partido por credencial, y se enmienda [cuotas](../rules/cuotas.md): pasan a ser trece perfiles cerrados. El perfil `tenant` sigue contando también. Un rechazo es un 429 HTTP con `Retry-After` antes de entrar al MCP.
9. **Último uso:** se escribe solo si el anterior tiene más de una hora, fuera de la unidad de trabajo del negocio y sin frenar el pedido si falla.
10. **Aviso de vencimiento:** un trabajo diario que corre una vez entre copias (ADR de concurrencia), recorre las organizaciones con `TenantJobRunner` y avisa una sola vez por credencial y vencimiento.
11. **Nombres de herramienta:** `<clave>_v<versión>` con `.` cambiado por `_`, por ejemplo `roles_create_v1` o `org_users_v1`. Cambiar el esquema es una versión nueva, y la vieja convive un despliegue (ADR 0060).

## Forma de trabajo

Modo rápido con las cinco fases del conductor ([conducir una etapa](../guides/conducir-una-etapa.md)):

1. **Programar:** primero el contrato (K0, K1); después el back (B1–B7) y el front (F1–F4) a la vez. Cada tarea termina con su test dirigido y el build: `dotnet build` sin advertencias; en el front, `tsc -b` y el lint de lo tocado.
2. **Revisión** en paralelo, con los tests enteros y los detectores.
3. **Arreglos.**
4. **Última revisión** del diff.
5. **Cierre:** deja el código listo.

Después, la verificación de la etapa corre mientras se programa la siguiente. No hay puerta ni tareas de integración. Todo va en `main` con `git commit -- <rutas>`.

**Arranca cuando KAN-335 esté mergeado** (ver K0). KAN-334 no la frena.

## Contrato

### Rutas de la organización

Todas con `[Access(Access.Business)]`, `[FeatureGate("integrations")]` y `[HasPermission(Permissions.Integrations.Manage)]`.

| Ruta | Cuerpo | Respuesta |
|---|---|---|
| `GET api/organization/integrations?page&pageSize&search&status` | — | `PagedResult<IntegrationCredentialRow>` |
| `GET api/organization/integrations/{id}` | — | `IntegrationCredentialDetail` |
| `POST api/organization/integrations` `[Idempotent]` | `{ name, description?, roles: [{ roleId, companyId? }], expiresInDays }` | 201, `IntegrationCredentialCreated` (detalle + `secret`) |
| `PUT api/organization/integrations/{id}` | `{ name, description?, roles, version }` | `IntegrationCredentialDetail` |
| `POST api/organization/integrations/{id}/rotate` `[Idempotent]` | `{ expiresInDays, version }` | `IntegrationCredentialCreated` |
| `POST api/organization/integrations/{id}/revoke` | `{ version }` | 204 |
| `GET api/organization/integrations/{id}/feedback?page&pageSize` | — | `PagedResult<IntegrationFeedbackRow>`, lo más nuevo primero (D6) |
| `GET api/organization/integrations/companies?page&pageSize&search` | — | `PagedResult<IntegrationCompanyOption>` |
| `GET api/organization/integrations/roles?page&pageSize&search&companyId` | — | `PagedResult<IntegrationRoleOption>` |

- `IntegrationCredentialRow`: `id`, `name`, `prefix`, `last4`, `status` (`active`, `expired` o `revoked`), `expiresAtUtc`, `lastUsedAtUtc` (nulo si nunca se usó), `roles: [{ roleId, roleName, companyId, companyName }]` y `version`.
- `IntegrationCredentialDetail` suma `description`, `createdAtUtc`, `createdBy: { kind: "user"|"platformOperator", name }` y `revokedAtUtc`.
- `IntegrationFeedbackRow`: `id`, `kind`, `tool` (nulo si no nombra una), `detail`, `traceId` (nulo) y `createdAtUtc`.
- `expiresInDays` vale 30, 90, 180 o 365.
- `name` es un texto libre de 1 a 80 caracteres ([textos-libres](../rules/textos-libres.md)), único entre las credenciales activas de la organización.
- Un rol con `companyId` sigue `RoleAssignment.Check`.
- Los dos selectores devuelven `{ id, name }` por opción. Sin `companyId` se ofrecen los roles de la organización. El listado de roles aplica el mismo límite de asignación que el guardado, incluido el rol Dueño.

### Rutas de Plataforma

Todas con `[Access(Access.Platform)]`. Listar credenciales pide `platform.integrations.read` y los selectores piden `platform.integrations.manage`. Crear, rotar y dar de baja piden `platform.integrations.manage` y un `reason` obligatorio (texto libre de 1 a 500). Cada escritura deja su `SecurityEvent` (`IntegrationCredentialCreatedByOperator`, `…RotatedByOperator`, `…RevokedByOperator`). Las rutas entran con `ITenantScope.Enter` después de autorizar.

| Ruta | Cuerpo |
|---|---|
| `GET api/platform/tenants/{tenantId}/integrations?page&pageSize&status` | — |
| `POST api/platform/tenants/{tenantId}/integrations` `[Idempotent]` | `{ name, description?, roles, expiresInDays, reason }` |
| `POST api/platform/tenants/{tenantId}/integrations/{id}/rotate` `[Idempotent]` | `{ expiresInDays, version, reason }` |
| `POST api/platform/tenants/{tenantId}/integrations/{id}/revoke` | `{ version, reason }` |
| `GET api/platform/tenants/{tenantId}/integrations/companies?page&pageSize&search` | — |
| `GET api/platform/tenants/{tenantId}/integrations/roles?page&pageSize&search&companyId` | — |

El operador puede dar cualquier rol de la organización menos el Dueño: no tiene permisos de organización con los que compararlos (ADR 0042), y su permiso de Plataforma es el control. Una organización con el módulo apagado responde 409 `Integrations.ModuleDisabled` en Plataforma, porque el operador sí la ve, y 404 en la organización.

### MCP

- `POST /mcp`, con `Authorization: Bearer <secreto>`.
- Secreto ausente, mal formado, desconocido, vencido o dado de baja: 401 `Integrations.Credential.Invalid`. La respuesta es la misma en todos los casos, para no revelar cuál fue.
- Módulo `integrations` apagado: 404.
- Cuota: 429 `Security.RateLimit.Exceeded` con `Retry-After`.
- `tools/list` devuelve solo lo que la credencial puede usar ahora: permisos vivos de sus roles, módulos de la organización encendidos y, en lo de empresa, las empresas de sus roles.
- `tools/call` sobre una herramienta que no está en la lista: error JSON-RPC `-32602` con `code: Integrations.Tool.NotFound`.
- Error de negocio: resultado con `isError: true` y `{ code, detail, traceId }`. Un recurso o una empresa de otra organización da `…NotFound`, nunca `Forbidden`.

Tres familias de herramientas y una fija:

- **Lecturas:** cada `ReadCapability` de Empresa de las `IReadCapabilitySource`, que se llama `<clave>_v<versión>` con su clave de siempre, por ejemplo `org_users_v1`. KAN-335 muda al catálogo las 19 lecturas. Las de Personal y Plataforma no se exponen por MCP.
- **Reportes:** una herramienta por dataset de `IReportDatasetSource` (KAN-335), con su esquema de dimensiones y métricas. Devuelve las filas agregadas con el mismo tope del turno. La exportación a `.xlsx` y `.csv` no se expone en esta etapa.
- **Acciones:** las siete de D1. Argumentos: los campos de la definición, más `target` en las de editar y quitar, `version` donde corresponde e `idempotencyKey` en las de crear o con efecto.
- **`submit_feedback_v1` (D6):** la única fija del borde, fuera del catálogo, porque no lee ni escribe datos del negocio. Se lista para toda credencial válida, sin permiso propio, y cuenta en `integrationCall`. Argumentos:
  - `kind`: `missing`, `unexpected`, `error`, `unclear` u `other`;
  - `detail`: texto libre de 1 a 500, limpio con `TextNormalizer.Clean`, como lo que escribe el modelo en `propose_action`;
  - `tool`, opcional: una de las herramientas de la lista de la credencial (otra es error de validación);
  - `traceId`, opcional.

  Responde `{ received: true }`, sin idempotencia: un comentario repetido no rompe nada. Su descripción le dice al agente que la use cuando algo no le dejó hacer lo que necesitaba, no después de cada llamada, y que no copie datos de personas.

### Permisos, módulo y textos

- `Permissions.Integrations.Manage = "integrations.manage"`, en el catálogo, en `Permissions.resx` y `.en.resx`, y en el seed del rol Dueño y del rol de sistema Administrador, si existe.
- `PlatformPermissions.Integrations.Read` y `.Manage`, en el catálogo de Plataforma.
- El módulo `integrations` (`IntegrationsFeature.Key`) va en el catálogo de módulos.
- Los textos de la pantalla, los errores, el aviso de la campana y el actor de auditoría «Integración {0}» van en es y en.

### Errores (`Integrations.Credential.*`)

| Código | Estado |
|---|---|
| `NotFound` | 404 |
| `NameTaken` | 409 |
| `AlreadyRevoked` | 409 |
| `OwnerRoleNotAllowed` | 422 |
| `Invalid` | 401 |
| `SecretAlreadyIssued` | 409 al reintentar un alta o rotación confirmada con la misma clave |
| `Integrations.ModuleDisabled` | 409, solo en Plataforma |
| Los heredados de roles | `Roles.Role.PermissionsNotHeld` 403; los de `RoleAssignmentErrors` 422 |
| Los estándar de validación y concurrencia | 400 y 409 |

## K0 · Lo que dejan las anteriores (el chat del contrato lo confirma al arrancar)

Lista cerrada. Lo que difiera se anota en «Cambios al contrato» antes de programar.

1. **KAN-335 mergeado,** con el catálogo neutral en `Application/Interfaces/Integrations/Capabilities/`. Los nombres los acordaron las dos sesiones el 2026-12-05 y los aprueba el usuario en KAN-335 ([su spec](formularios/catalogo-y-reportes.md), con el código listo el 2026-12-06):
   - `IReadCapabilitySource` (sufijo `ReadSource`), con `ReadCapability` y `CapabilityParameter`;
   - `IReportDatasetSource` (sufijo `DatasetSource`), con `IReportExecutor.RunAsync(ReportQuery, ReportRun, ct)` y los datasets `members@1`, `audit_entries@1`, `whatsapp_chats@1` y `form_catalogs@1`;
   - `ICapabilityReadOnlyScope`, que reemplaza a `IAssistantReadOnlyScope`, con `statement_timeout` de 5 s;
   - `ICapabilityCaller` con `AssistantCapabilityCaller`;
   - el `CapabilityInvoker`, en `Application/Services/Capabilities/`.

   El plan es el commit 68908089. Se confirma que estén las 19 lecturas.
2. Las siete acciones de D1 y sus fuentes: `OrganizationUserActionSource`, `RoleActionSource` y `FormCatalogActionSource`.
3. `IExecutionActorScope`, `RoleAssignment.Check`, `IdempotencyFilter` y su almacén, `RateLimitMiddleware`, `TenantJobRunner` y la campana.
4. La lista de cada uso de `currentUser.UserId` en los servicios de las siete acciones y de las nueve lecturas, para B3. Cada uso queda con su destino: permiso, auditoría, «invitado por» o idempotencia.

## Back

Marcadas con **(R)**: llevan revisión adversarial.

| Tarea | Archivos | Copia de | Tests |
|---|---|---|---|
| **K1 · Contrato** | permisos, módulo, contratos de `Api/Contracts/Integrations/` y `Api/Contracts/Platform/`, controllers vacíos que devuelven 501, OpenAPI y textos; enmienda de [cuotas](../rules/cuotas.md) (13 perfiles); `docs/features/mcp.md` con su esqueleto | `RolesController`, `PlatformFeaturesController` | `AccessDeclarationTests`, `ResourceParityTests`, contrato OpenAPI |
| **B1 · Credenciales (R: datos, aislamiento)** | `Domain/Integrations/IntegrationCredential*.cs` y sus errores; las configuraciones EF de las tres tablas, la migración con `FORCE RLS` y el trigger | `Domain/Authorization/RoleAssignment.cs`, el registro de números de la E11 | dominio: estados, vencimiento, rotación; integración: RLS cruzado, trigger, snapshot del modelo |
| **B2 · Administrar (R: permisos, datos)** | `Application/Services/Integrations/IntegrationCredentialService.cs`, su guard y su writer; `IntegrationCredentialReader`; `BusinessIntegrationsController`; `PlatformIntegrationsController` con `ITenantScope.Enter` y `SecurityEvent` | `RoleService`, `RoleAssignmentGuard`, `PlatformTenantsController` | ADR 0061 (rol con un permiso que no tiene → 403), Dueño → 422, secreto una sola vez y nunca en logs, rotar invalida el viejo, baja definitiva, Plataforma sin motivo → 400, módulo apagado → 404/409, carrera rotar contra dar de baja |
| **B3 · La credencial como quien llama (R: permisos, aislamiento)** | `IntegrationCredentialAuthenticationHandler`, `CurrentUser` (credencial), `AuditActorKind.Integration` y `AuditActorResolver`, `GetIntegrationPermissionsAsync`, los usos de K0.4, partición de idempotencia y cuota | `CurrentUser.cs`, `PermissionService` | secreto vencido, dado de baja o de otra copia → 401 igual; `tenant_id` imposible de elegir (encabezado, query o argumento de herramienta ignorados); auditoría «Integración»; `integrations.manage` nunca efectivo |
| **B4 · Servidor MCP (R: aislamiento, efectos)** | `Api/Modules/Integrations/Mcp/` (registro del paquete, sin estado), `IntegrationCapabilityCaller`, y la lista de herramientas desde las `IReadCapabilitySource`, las `IReportDatasetSource` y las acciones con `IMcpActionWriter`, siempre por el `CapabilityInvoker`; perfil `integrationCall` | el catálogo de acciones `AssistantActionCatalog` | lista filtrada por permiso, módulo y empresa; recurso de otra organización → `NotFound`; módulo apagado → 404; 429 con `Retry-After`; dos copias sin estado |
| **B5 · Escrituras (R: datos, efectos)** | `IMcpActionWriter` y `OrganizationUserMcpWriter`, `RoleMcpWriter` y `FormCatalogMcpWriter` en `Api/Modules/Integrations/Mcp/Writers/`; la enmienda de la ADR 0068 y de [capas-y-flujo](../rules/capas-y-flujo.md) | `RolesController` y el `ValidateAsync` de cada fuente | por acción: un `ValidateAsync` que falla no llama al servicio (un doble que cuenta las llamadas); crea igual que la ruta, `idempotencyKey` repetida devuelve lo mismo sin repetir el efecto (invitación: un solo correo), `version` vieja → 409, `PermissionsNotHeld` de la credencial, auditoría con la credencial |
| **B6 · Vencimientos** | `IntegrationCredentialExpiryWorker`, que corre una vez entre copias; el aviso de la campana | el worker de recordatorios de invitaciones | una sola vez por credencial, solo a quien tiene `integrations.manage`, zona de la organización |
| **B7 · Cobertura y ficha** | `tests/…ArchitectureTests/CapabilityCoverageTests.cs`, con la lista cerrada de exclusiones y su motivo; `McpDocumentationTests`; `docs/features/mcp.md` completa | `AccessDeclarationTests` | todo controller `[Access(Access.Business)]` con un `POST`, `PUT`, `PATCH` o `DELETE` está cubierto por una acción con `McpWriter` o figura en la lista de exclusiones o de pendientes de KAN-334; toda herramienta de `tools/list` tiene su sección en la ficha |
| **B8 · Comentarios del agente (R: datos, aislamiento)** | `Domain/Integrations/IntegrationFeedback.cs`; `tenant."IntegrationFeedback"` (`ITenantOwned`, filtro EF y `FORCE RLS`) con su migración, y `detail` con `[NotAudited]`, porque si no el texto quedaría copiado en la auditoría, que no se borra; `IntegrationFeedbackService` y su reader; la herramienta en `Api/Modules/Integrations/Mcp/`; la ruta de la lista; la métrica por herramienta y tipo, sin el texto ni la organización; el plazo en «Privacidad y retención» y el borrado de los vencidos en el trabajo diario de B6; su sección en `docs/features/mcp.md` | `RoleService`, las métricas del outbox, los plazos del ingreso | otra organización no lo ve; `tool` fuera de la lista, `detail` vacío o largo → error de validación; el texto no va a logs, métricas ni auditoría; vence con el plazo; 429 con la cuota |

`CapabilityCoverageTests` lleva una lista de pendientes que **solo baja**, como la línea base de copias de [duplicacion](../rules/duplicacion.md). Arranca con las rutas de las áreas de KAN-334 y las de la E15 (B14 del backlog), y cada etapa que sume un `McpWriter` saca la suya.

### Texto para el chat del Back

> Programá el back de la etapa MCP de KAN-341 según `docs/plans/2026-12-05-etapa-mcp-integraciones.md`: K1 primero, después B1 a B8 en orden. Leé `AGENTS.md`, la ADR 0074, la 0061, la 0068 y las fichas de guardado, multitenancy, permisos, cuotas, idempotencia, concurrencia, auditoría y textos libres. K0 ya confirmó los nombres: usá los de «Cambios al contrato». Cada tarea termina con su test dirigido y `dotnet build` sin advertencias, y se commitea sola con `git commit -- <rutas>` en `main`, sin ramas. Nada de lógica de negocio en el borde MCP: lecturas, reportes y escrituras delegan en el catálogo del núcleo y en los mismos `I<X>Service`. El secreto nunca va a un log, a la caché ni a una respuesta que no sea la de crear o rotar. Antes de cada commit, repasá lo tuyo con las listas de los tres cazadores de bugs.

## Front

**F0 · Tablero (antes de F1).** Lo dibuja «Multitenant · Diseño» en el lienzo. Son siete tableros, con la base de `Configuracion` y `Rol`:

- `Integraciones-Org`: la lista con nombre, roles, «…1234», estado, vence y último uso, vacía y con datos;
- `Integracion-Alta`: nombre, descripción, roles con su empresa, como en Usuarios, y vence en 30, 90, 180 o 365 días;
- `Integracion-Secreto`: el secreto visible una sola vez, con copiar, el aviso «no lo vas a volver a ver» y cómo se conecta un cliente MCP (`URL /mcp` y encabezado);
- `Integracion-Rotar` y `Integracion-Baja`: confirmaciones;
- `Integracion-Comentarios`: los comentarios del agente en la ficha de la credencial (tipo, herramienta, texto y fecha), vacía y con datos (D6);
- `Plat-Org-Integraciones`: la pestaña del detalle de la organización en Plataforma, con motivo obligatorio;
- la fila «Integraciones» en Módulos de Plataforma, el plazo de los comentarios en «Privacidad y retención» y el área en el editor de roles.

Cada uno a 1440 y 390. La campana suma el aviso de vencimiento.

| Tarea | Archivos | Copia de | Tests |
|---|---|---|---|
| **F1 · Configuración › Integraciones** | `src/features/integrations/` (lista, alta, edición, rotar, baja, secreto una vez, comentarios del agente); entrada en el menú de Configuración solo con el módulo y el permiso | `src/features/roles/` | el secreto no queda en el estado después de cerrar, roles por empresa, 409 de versión, módulo apagado sin entrada, el comentario como texto plano |
| **F2 · Plataforma** | la pestaña Integraciones del detalle de la organización, con motivo; el plazo de los comentarios en «Privacidad y retención» | la pantalla de módulos de Plataforma | motivo obligatorio, `ModuleDisabled` |
| **F3 · Módulo, permiso y auditoría** | la fila del módulo, el área del permiso en el editor de roles, el actor «Integración X» en Auditoría | lo de WhatsApp en la E11 | se ve el actor nuevo |
| **F4 · Aviso de vencimiento** | el tipo de aviso nuevo en la campana, que lleva a la credencial | los avisos de invitaciones | — |

### Texto para el chat del Front

> Programá el front de la etapa MCP de KAN-341 en `../ArquitecturaBaseMutitenantFront`, según `docs/plans/2026-12-05-etapa-mcp-integraciones.md` del back: F1 a F4, sobre los tableros de F0 del lienzo y los tipos que generó K1. Leé el `AGENTS.md` del front y sus reglas de textos, concurrencia e idempotencia. El secreto se muestra una vez y se borra del estado al cerrar el diálogo: nunca va a `localStorage`, a la URL ni a un log. Cada tarea termina con su test, `tsc -b` y el lint de lo tocado, y se commitea sola en `main`. Con la app levantada no se edita el `src` del front.

### Texto para «Multitenant · Diseño» (F0)

> Dibujá en el lienzo los tableros de F0 del plan `docs/plans/2026-12-05-etapa-mcp-integraciones.md` del back: Configuración › Integraciones (lista vacía y con datos, alta, secreto una vez, rotar, baja y los comentarios del agente en la ficha de la credencial), la pestaña Integraciones del detalle de la organización en Plataforma, con motivo, la fila del módulo, el plazo de los comentarios en «Privacidad y retención» y el área del permiso en el editor de roles. Usá la base de `Configuracion` y `Rol`, a 1440 y 390. El secreto es `abmi_…`, la URL es `https://<dominio>/mcp` y el encabezado es `Authorization: Bearer`.

## Acciones del asistente

No hay acciones nuevas. Crear, rotar o dar de baja una credencial muestra un secreto o lo corta en el acto, y no se prepara desde el chat. Va en la lista de exclusiones de `CapabilityCoverageTests` con ese motivo, y el Asistente no puede crear credenciales.

## Revisión y cierre

- **Lo que suma la revisión a su lista:**
  - el secreto: nunca en logs, caché, ProblemDetails ni auditoría, y se compara en tiempo constante;
  - un `tenant_id` que llega por encabezado, query o argumento se ignora;
  - el 401 es igual para todas las causas;
  - la cuota se cuenta antes del MCP;
  - una escritura idempotente no repite el correo de la invitación;
  - dos copias sin estado;
  - el operador sin el rol Dueño;
  - rotar contra dar de baja en carrera ([carreras entre acciones](../rules/concurrencia.md));
  - el texto de un comentario nunca va a logs, métricas ni auditoría, y se muestra como texto plano: lo escribió un agente que pudo leer datos hostiles.
- **Lo que suma el cierre a la documentación:**
  - `docs/features/mcp.md` completa;
  - [configuración](../operations/configuracion.md) con el plazo de los comentarios;
  - la ficha de [identidad](../features/identidad.md) con el tercer tipo de actor;
  - [cuotas](../rules/cuotas.md) con trece perfiles;
  - el `AGENTS.md` de `Api/Modules/Integrations` y de `Application/Services/Integrations`;
  - la fila de la hoja de ruta;
  - la skill `/arquitectura-ia`, que ya puede comprobar el pilar 3 contra `CapabilityCoverageTests`.

## Verificación de la etapa

- **E2E real:** `scripts/e2e/mcp.mjs`, nuevo, contra el entorno aislado. Recorre estos casos:
  1. crear la credencial en la organización y copiar el secreto;
  2. un cliente MCP real (el SDK oficial de Node, `@modelcontextprotocol/sdk`) lista las herramientas y lee usuarios;
  3. crea un rol, edita sus permisos con `version` y lo quita;
  4. repite la creación con la misma `idempotencyKey` y recibe lo mismo;
  5. pide el reporte `members@1`;
  6. rota y el secreto viejo da 401;
  7. da de baja y responde 401;
  8. con el módulo apagado responde 404;
  9. con una credencial de otra organización, un `target` de Acme da `NotFound`;
  10. Plataforma crea una credencial con motivo y figura el `SecurityEvent`;
  11. el cliente manda un comentario con `submit_feedback_v1` y aparece en la ficha de la credencial.
- **Recorrido:** los pasos de F1, F2 y F3 con `--etapa=mcp`.
- **Galería:** los tableros de F0 contra las pantallas a 1440, 390 y 320.
- No pide teléfono, proveedor real ni quitar un módulo.

## Relación con otras etapas

- **Usa de las anteriores:**
  - el catálogo neutral de lecturas y datasets, y el puerto de quien llama (KAN-335);
  - las tres fuentes de acciones de la ADR 0068;
  - roles y `RoleAssignment.Check` (E5), la idempotencia y las cuotas (E9);
  - la campana, `ITenantScope` y `SecurityEvent`.
- **Deja para las siguientes:**
  - `IMcpActionWriter`: cada área de KAN-334 suma su `McpWriter` para salir por MCP y saca su ruta de los pendientes de `CapabilityCoverageTests`;
  - B14 de la E15 (respuestas por MCP) se reescribe sin `FormRecordMcpCapabilitySource`: alcanza con que sus lecturas y su dataset estén en el catálogo, y con sus exclusiones;
  - desde la E16, cada etapa declara sus capacidades una vez y el MCP las toma solo;
  - la exportación `.xlsx`/`.csv` por MCP y el ingreso de personas por OAuth, que el usuario dejó para después.

## Cambios al contrato

- **K1 (2026-12-09):** selectores paginados de empresa y rol con el permiso propio de Integraciones en cada acceso. Alta y rotación usan `DurableReference` y devuelven `Integrations.Credential.SecretAlreadyIssued` al repetir una operación confirmada con la misma clave, para no guardar ni volver a entregar el secreto. El F0 aprobado agrega `platform.settings.read` al GET de configuración, incluido por `platform.settings.manage`. `integrationFeedbackRetentionDays` se publica en la respuesta; es opcional al actualizar, con 90 días por defecto y persistencia en B8.
- **B5 (2026-12-06):** `ReportTexts.Name(definition, culture)` y `ReportTexts.Column(definition, key, culture)` piden la cultura (ya no hay versión sin ella: el turno corre fuera del pedido). `ReportDatasetDefinition.ToCapability()` da la `ReadCapability` con que `CapabilityInvoker` autoriza un dataset (sin parámetros) y `ReportQueryPolicy.All` lista los registrados: el MCP los usa igual. La herramienta del Asistente es `report` `{dataset: "members@1", query: {filters, groupBy, metrics, sort}}`, con la lista precargada `report_datasets` `{datasets: [{dataset, name, dimensions, metrics}]}`; un segundo reporte del turno es `Assistant.Report.OnePerTurn`. El reporte guardado es `tenant."AssistantReports"` (`Dataset`, `DatasetVersion`, `Query` jsonb, `SubjectUserIds`).

## Para decidir

Nada abierto: D1–D5 resueltas por el usuario el 2026-12-05, y D6 el 2026-12-06. Lo técnico quedó en «Decisiones técnicas».
