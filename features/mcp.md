---
title: "Integraciones"
sidebarTitle: "Integraciones y MCP"
icon: "plug"
description: "Cómo otro sistema o un programa de IA usa la aplicación."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/organizacion/integraciones) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Módulo quitable `integrations`: una organización les da a sistemas externos credenciales con roles propios, y esos sistemas leen, piden reportes y hacen cambios por un servidor MCP (Model Context Protocol) con las mismas reglas que la web.

La [ADR 0079](/decisions/0079-conexiones-mcp-salientes-del-asistente) describe un diseño aparte para las conexiones salientes del Asistente. El servidor de Integraciones sigue la [ADR 0074](/decisions/0074-ia-integral-reportes-y-mcp) y su enmienda en el índice de decisiones. Cómo lo usa una persona: [Conectar un sistema externo por MCP](/manual/organizacion/integraciones).

## El recorrido de un pedido

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["La organización crea una credencial con sus roles"] --> B["El sistema externo se conecta con ella"]
  B --> C["Ve solo las herramientas que sus roles permiten"]
  C --> D["Pide un dato, un reporte o un cambio"]
  D -->|"La credencial y el permiso valen"| E["Se hace igual que en la web"]
  D -->|"Ya no valen"| X["Se rechaza"]
  E --> F["Un cambio queda en la auditoría, a su nombre"]
```

**Por ejemplo:** un programa de la organización pide las invitaciones pendientes con `org_invitations_v1`. Si ninguno de los roles de su credencial tiene `users.read`, esa herramienta ni figura en la lista.

## Quién puede qué

**El cliente externo inicia la conexión** al servidor de la aplicación. Las credenciales que se crean en Integraciones no permiten conectar el Asistente a una base SQL Server externa ni ejecutar SQL libre. Para comprobar el alcance real, [consultá las herramientas del cliente](/manual/organizacion/conectar-un-cliente-mcp#qué-herramientas-expone) y [probá dos empresas con la misma credencial](/manual/pruebas/organizacion#integraciones).

| | Organización (`integrations.manage`) | Plataforma |
|---|---|---|
| Ver el listado | sí, en Configuración › Integraciones | con `platform.integrations.read`, en la pestaña Integraciones de la organización |
| Crear, rotar y dar de baja | sí | con `platform.integrations.manage`, a pedido y con motivo obligatorio |
| Editar nombre, descripción y roles | sí | no |
| Leer los comentarios del agente | sí | no: solo cantidades por tipo y herramienta (`IntegrationFeedbackMetrics`) |

- Cada escritura deja su evento en la auditoría de la organización; las de Plataforma, además, un `SecurityEvent` con el motivo.
- Con el módulo apagado en la organización, sus credenciales no autentican y no se pueden crear, rotar ni dar de baja (`Integrations.ModuleDisabled`).

## Rutas

En `tools/list`, `annotations.readOnlyHint` distingue las consultas de las escrituras y `destructiveHint` señala las eliminaciones. Son indicaciones para el cliente y no dan permisos. Las lecturas con `ExternalText` publican en `_meta.externalText` las rutas relativas a `value` que pueden incluir texto de terceros. La vista previa usa esa declaración para `readsThirdPartyText`.

| Método y ruta | Permiso | Qué hace |
|---|---|---|
| `GET /api/organization/integrations` | `integrations.manage` | Lista paginada, con filtro por estado. |
| `GET /api/organization/integrations/tools?credentialId=` | `integrations.manage` | Dirección pública y catálogo de herramientas instaladas. Con una credencial propia, indica el último uso y cuáles descubriría en `tools/list`. Una ajena da 404. Una vencida o revocada no ve ninguna. |
| `GET /api/organization/integrations/{id}` | `integrations.manage` | La ficha de una credencial. |
| `POST /api/organization/integrations` | `integrations.manage` | Crea y devuelve el secreto una sola vez (201, con `Idempotency-Key`). |
| `PUT /api/organization/integrations/{id}` | `integrations.manage` | Edita nombre, descripción y roles, con `version`. |
| `POST /api/organization/integrations/{id}/rotate` | `integrations.manage` | Genera un secreto nuevo con un vencimiento nuevo; el anterior deja de andar. |
| `POST /api/organization/integrations/{id}/revoke` | `integrations.manage` | Da de baja, definitiva. |
| `GET /api/organization/integrations/{id}/feedback` | `integrations.manage` | Los comentarios del agente, paginados. |
| `GET /api/organization/integrations/companies`, `…/roles` | `integrations.manage` | Las empresas y los roles que se pueden asignar. |
| `GET /api/platform/tenants/{tenantId}/integrations` | `platform.integrations.read` | El listado de una organización. |
| `POST …/integrations`, `…/{id}/rotate`, `…/{id}/revoke`, `GET …/companies`, `…/roles` | `platform.integrations.manage` | Lo mismo a pedido, cada escritura con `reason`. |
| `POST /mcp` | la credencial | El servidor MCP ([abajo](#conectar-un-cliente)). |

## Credenciales

**La vida de una credencial:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Secreto nuevo, que se muestra una sola vez"] --> B["Activa"]
  B -->|"Rotar"| A
  B -->|"Llega su fecha"| C["Vencida: no entra"]
  C -->|"Rotar"| A
  B -->|"Dar de baja"| D["De baja, para siempre"]
  C -->|"Dar de baja"| D
```

- **Los roles** son de organización o de empresa, como los de una persona. Desde la organización solo se dan permisos que quien pide tiene ([ADR 0061](/decisions/0061-nadie-da-lo-que-no-tiene)). Una credencial nunca recibe el rol Dueño (`Integrations.Credential.OwnerRoleNotAllowed`) ni ejerce `integrations.manage`, aunque un rol lo traiga (`Permissions.IntegrationEffective`).
- **El nombre** es único entre las credenciales activas (`Integrations.Credential.NameTaken`).
- **El vencimiento** se elige al crear y al rotar entre 30, 90, 180 y 365 días (`IntegrationCredentialRequestValidators`). La campana avisa a quienes administran integraciones `IntegrationCredential.ExpiryNoticeDays` días antes, una sola vez aunque corran varias copias. Con el módulo apagado no avisa; al prenderlo, el aviso en vivo sale esa noche. Vencida, deja de autenticar hasta rotarla.
- **El secreto** se muestra una sola vez y se guarda solo su huella. Repetir el pedido con la misma clave de idempotencia no lo vuelve a mostrar: responde `Integrations.Credential.SecretAlreadyIssued`.
- **La baja** es definitiva (`Integrations.Credential.AlreadyRevoked` si ya estaba dada de baja).
- **Un rol que todavía usa una credencial**, también vencida, no se borra ni cambia dónde vale: ver [Roles](/features/roles).

## Actor de integración

- `POST /mcp` autentica con su propio esquema (`IntegrationCredentialAuthenticationHandler`): busca la credencial por el prefijo del secreto, compara la huella en tiempo constante y rechaza una vencida o dada de baja.
- El principal es de Empresa, con la organización de la credencial en `tenant_id` y su id en `integration_credential_id`, sin cuenta humana. `ICurrentUser.IntegrationCredentialId` lo identifica en el resto del sistema.
- Los permisos salen de los roles de la credencial en la organización y en sus empresas (`IntegrationCapabilityCaller`, con `IPermissionService.GetIntegrationPermissionsAsync`).
- En la auditoría figura «Integración» con su nombre (`AuditActorKind.Integration`). Una invitación hecha por una credencial se presenta al destinatario a nombre de la organización, guarda qué credencial invitó (`Invitation.InviterIntegrationCredentialId`) y sigue vigente si la credencial se rota o se da de baja.

## Conectar un cliente

En [Conectar por MCP](/manual/organizacion/conectar-un-cliente-mcp), quien administra integraciones puede copiar la dirección y la configuración del cliente, y comparar las herramientas de cada credencial. Esa vista previa no registra actividad. Al crear o rotar una credencial, **Probar la conexión** usa el secreto todavía visible para consultar `tools/list`. Después solo se puede comprobar el último uso registrado.

- `POST /mcp` acepta MCP Streamable HTTP sin sesión en el servidor. El cliente usa la dirección HTTPS de la instalación terminada en `/mcp` y el encabezado `Authorization: Bearer <secreto>`.
- El orden de cada pedido (`IntegrationCredentialMiddleware`): la cuota por IP; la credencial y que la organización esté activa (si no, 401 `Integrations.Credential.Invalid`); el módulo prendido (si no, 404); las cuotas `tenant` e `integrationCall` de la credencial, que se ajustan en la configuración de Plataforma ([Límites de uso](/rules/cuotas)), y el último uso. Un 429 informa `Retry-After`.
- El último uso se registra como máximo una vez por minuto por credencial. El servicio evita escrituras seguidas y la base comprueba el intervalo entre réplicas y que el prefijo siga vigente.
- Desde que se confirma una rotación, el secreto anterior recibe 401.
- Las escrituras pasan por los mismos servicios y reglas que la web, quedan atribuidas a la integración y, con clave de idempotencia, recuperan su recibo aunque la respuesta se haya perdido ([No duplicar](/rules/idempotencia)).
- **Con la organización en mantenimiento o con sus datos sin responder**, `initialize`, `tools/list` y `resources/list` siguen y cada `tools/call` devuelve un resultado con `isError: true` y `{ code, detail, traceId }` ([errores](#errores)). `resources/read` contesta lo mismo como error del protocolo. Quien no tiene la herramienta o la guía recibe que no está disponible, como siempre. En mantenimiento no ejecuta nada ni gasta la `idempotencyKey`: el cliente espera unos minutos y repite con la misma clave. Con los datos sin responder no se garantiza, porque puede cortarse a la mitad: antes de repetir un cambio, comprueba si quedó guardado. En los dos casos vuelve a leer antes de editar o quitar, porque la `version` pudo cambiar en el medio. Hoy ninguna organización queda así: hacen falta los traslados entre bases (E10-H).

## Herramientas

- `tools/list` publica, en cada llamada, lo que esta credencial puede usar según sus roles, sus empresas y los módulos prendidos, y se vuelve a comprobar al ejecutar (`McpCapabilityCatalog`).
- Se publican las lecturas y los reportes del acceso Empresa del [catálogo de capacidades](/features/reportes#catálogo-de-capacidades), y solo las acciones que tienen un escritor MCP (`IMcpActionWriter`) para su ruta de guardado. Por eso, por ejemplo, anular una respuesta o los datos de las personas de Formularios no salen por MCP.
- Los reportes reciben `metrics` y, opcionalmente, `filters`, `groupBy` y `sort`; devuelven hasta 50 filas agregadas con sus columnas, el total y `truncated` ([Reportes](/features/reportes)).
- Las fichas de empresa y sus miembros permiten omitir `companyId`. Si hay una sola empresa activa autorizada, se usa esa. Si hay varias, `Capability.CompanyRequired` devuelve opciones con identificador y nombre para elegir y volver a consultar.
- Los destinos y las empresas van por UUID. Una versión vieja da conflicto. Repetir una acción con la misma clave de idempotencia y los mismos argumentos devuelve el recibo sin repetir el efecto.
- Los textos de una acción se limpian al entrar, como en la web ([textos libres](/rules/textos-libres)): dos nombres que se ven igual son el mismo.
- Un error trae `code`, `detail` y `traceId`. Si el problema está en un argumento, suma `errors` con el motivo de cada uno, por ejemplo en `parentFolder`. En una lista dice la posición.
- Cada herramienta publicada tiene una llamada y una respuesta abreviadas en su ficha. La consulta de módulos se describe en [Módulos](/features/modulos-operacion#org_modules_v1). Las lecturas devuelven los datos dentro de `value`.

### `org_brand_v1`

Consulta la marca guardada con `settings.read`. El identificador de la organización sirve de destino y la versión permite detectar cambios de otra sesión. Los colores en automático se representan con `null`. La respuesta incluye la autoría del último cambio y hasta diez versiones para consultar.

Llamada `{"name":"org_brand_v1","arguments":{}}`. Respuesta `{"value":{"id":"00000000-0000-4000-8000-000000000001","version":0,"colors":{"primary":null,"menu":null,"menuAccent":null,"topBar":null,"header":null,"alternateRow":null},"font":"inter","adjustments":[],"savedAtUtc":null,"savedBy":null,"revisions":[]}}`.

### `org_brand_preview_v1`

Con `settings.manage`, compara la marca vigente con una propuesta, sin guardar. Admite los mismos colores y la misma letra que [la edición](#brand_edit_v1). Devuelve las correcciones de contraste en `adjustments` y un enlace al editor de la organización.

Llamada `{"name":"org_brand_preview_v1","arguments":{"font":"poppins"}}`. Respuesta `{"value":{"id":"00000000-0000-4000-8000-000000000001","version":0,"before":{"version":0,"colors":{"primary":null,"menu":null,"menuAccent":null,"topBar":null,"header":null,"alternateRow":null},"font":"inter"},"colors":{"primary":null,"menu":null,"menuAccent":null,"topBar":null,"header":null,"alternateRow":null},"font":"poppins","adjustments":[],"link":"/org/marca"}}`.

### `brand_edit_v1`

Con `settings.manage`, guarda para toda la organización. Usá como `target` y `version` el `id` y la `version` de [la consulta](#org_brand_v1). Indicá al menos una elección. Cada color (`primary`, `menu`, `menuAccent`, `topBar`, `header`, `alternateRow`) recibe `#RRGGBB` o `auto`. Para `font` elegí `inter`, `public-sans`, `ibm-plex-sans`, `source-sans-3`, `hanken-grotesk`, `nunito-sans` o `poppins`. Se conservan los campos omitidos. Si cambió la versión, consultá de nuevo antes de guardar.

Llamada `{"name":"brand_edit_v1","arguments":{"target":"00000000-0000-4000-8000-000000000001","version":0,"font":"poppins"}}`. Respuesta `{"version":1,"adjustments":[]}`.

### `org_users_v1`

Lista personas de la organización, con `users.read`. `page` y `pageSize` son obligatorios. `status` es opcional.

Llamada `{"name":"org_users_v1","arguments":{"page":1,"pageSize":10}}`. Respuesta `{"value":{"items":[],"totalCount":0}}`.

### `org_user_v1`

Consulta la ficha de una persona de la organización por `memberId`, con `users.read`.

Llamada `{"name":"org_user_v1","arguments":{"memberId":"00000000-0000-4000-8000-000000000001"}}`. Respuesta `{"value":{"memberId":"00000000-0000-4000-8000-000000000001","displayName":"Bruno Díaz"}}`.

### `org_find_person_v1`

Busca personas de la organización por `search`, con `users.read`. También indica `page` y `pageSize`.

Llamada `{"name":"org_find_person_v1","arguments":{"search":"Ana","page":1,"pageSize":10}}`. Respuesta `{"value":{"items":[],"totalCount":0}}`.

### `org_invitations_v1`

Lista invitaciones, con `users.read`. Indica `status` como `Pending` o `Expired`, además de `page` y `pageSize`.

Llamada `{"name":"org_invitations_v1","arguments":{"status":"Pending","page":1,"pageSize":10}}`. Respuesta `{"value":{"items":[],"totalCount":0}}`.

### `org_form_record_search_v2`

Con `formrecords.read`, conserva los filtros de la versión 1 y agrega `filters.state`. Admite `Received`, `PendingApproval`, `Approved`, `Rejected` y `Voided`. Cada fila incluye el estado de la planilla.

Llamada `{"name":"org_form_record_search_v2","arguments":{"formId":"00000000-0000-0000-0000-000000000001","page":1,"pageSize":10,"filters":{"state":["PendingApproval"]}}}`. Respuesta `{"value":{"items":[{"displayNumber":"PED-000001","state":"PendingApproval"}],"totalCount":1}}`.

### `org_form_record_v2`

Consulta el mismo detalle autorizado de la versión 1 con `formrecords.read` e incluye su estado.

Llamada `{"name":"org_form_record_v2","arguments":{"formId":"00000000-0000-0000-0000-000000000001","recordId":"00000000-0000-0000-0000-000000000002"}}`. Respuesta `{"value":{"displayNumber":"PED-000001","state":"Approved","questions":[],"values":{}}}`.

### `org_pending_v1`

Muestra los pendientes cuyo manejo permiten los roles y el alcance de la credencial. Se llama sin argumentos. Cada área comprueba sus permisos. La credencial no tiene una cola personal de aprobaciones. Para contar las pendientes de la organización usá `form_submissions_v2` por estado.

Llamada `{"name":"org_pending_v1","arguments":{}}`. Respuesta `{"value":[]}`.

### `org_companies_v1`

Lista empresas con `companies.read`. Recibe `page` y `pageSize`, con `status` o `search` opcionales.

Llamada `{"name":"org_companies_v1","arguments":{"page":1,"pageSize":10}}`. Respuesta `{"value":{"items":[],"totalCount":0}}`.

### `org_company_v1`

Consulta la ficha de una empresa por `companyId`, con `companies.read` o `company.members.read` sobre esa empresa.

Llamada `{"name":"org_company_v1","arguments":{"companyId":"00000000-0000-4000-8000-000000000001"}}`. Respuesta `{"value":{"id":"00000000-0000-4000-8000-000000000001","name":"Delta Norte S.A."}}`.

### `org_company_members_v1`

Lista las personas de la empresa indicada en `companyId`, con `company.members.read` para esa empresa. Recibe `page` y `pageSize`, con `status` opcional.

Llamada `{"name":"org_company_members_v1","arguments":{"companyId":"00000000-0000-4000-8000-000000000001","page":1,"pageSize":10}}`. Respuesta `{"value":{"items":[],"totalCount":0}}`.

### `org_roles_v1`

Lista roles, con `roles.read`. Recibe `page` y `pageSize`, con `roleId` y `companyId` opcionales.

Llamada `{"name":"org_roles_v1","arguments":{"page":1,"pageSize":10}}`. Respuesta `{"value":{"items":[],"totalCount":0}}`.

### `org_role_members_v1`

Lista personas asignadas al `roleId`, con `roles.read` y `users.read`. Recibe `page` y `pageSize`.

Llamada `{"name":"org_role_members_v1","arguments":{"roleId":"00000000-0000-4000-8000-000000000001","page":1,"pageSize":10}}`. Respuesta `{"value":{"items":[],"totalCount":0}}`.

### `org_audit_v1`

Lee las entradas de auditoría, con `audit.read`. Recibe `cursor`, `fromUtc`, `toUtc`, `category`, `actorId`, `actorKind` y `search` opcionales.

Llamada `{"name":"org_audit_v1","arguments":{"fromUtc":"2026-12-01T00:00:00Z"}}`. Respuesta `{"value":{"items":[],"nextCursor":null,"hasMore":false}}`.

### `org_assistant_usage_v1`

Consulta el consumo mensual del Asistente de la organización, con `assistant.configure` y el módulo `assistant` habilitado. Recibe `month` (`AAAA-MM`), `page` y `pageSize`, con `groupBy` opcional.

Llamada `{"name":"org_assistant_usage_v1","arguments":{"month":"2026-12","page":1,"pageSize":10}}`. Respuesta `{"value":{"month":"2026-12","totalQueries":0}}`.

### `members_v1`

Ejecuta el reporte `members@1` con `users.read`. Admite contar personas y agrupar por estado, fecha de alta, rol, empresa o persona.

Llamada `{"name":"members_v1","arguments":{"metrics":[{"key":"count"}]}}`. Respuesta `{"columns":[{"key":"count"}],"rows":[[3]],"totalRows":1,"truncated":false}`.

### `audit_entries_v1`

Ejecuta `audit_entries@1` con `audit.read`. Las métricas incluyen `count` y `actors`.

Llamada `{"name":"audit_entries_v1","arguments":{"metrics":[{"key":"actors"}]}}`. Respuesta `{"columns":[{"key":"actors"}],"rows":[[1]],"totalRows":1,"truncated":false}`.

### `whatsapp_chats_v1`

Ejecuta `whatsapp_chats@1` si WhatsApp está habilitado y la credencial tiene `whatsapp.customers` y `whatsapp.internal`. La métrica es `count`.

Llamada `{"name":"whatsapp_chats_v1","arguments":{"metrics":[{"key":"count"}]}}`. Respuesta `{"columns":[{"key":"count"}],"rows":[[2]],"totalRows":1,"truncated":false}`.

### `org_forms_v1`

Lista las definiciones de la organización con `forms.read` y Formularios habilitado. Admite texto de búsqueda, estado y `folderId` o `withoutFolder` para detectar formularios sin carpeta. Cada fila trae sus carpetas (hasta 20, y `folderCount` dice cuántas son) y `foldersVersion`, la `version` que pide [`forms_folders_assign_v1`](#forms_folders_assign_v1).

Llamada `{"name":"org_forms_v1","arguments":{"page":1,"pageSize":10,"withoutFolder":true}}`. Respuesta `{"value":{"items":[{"id":"00000000-0000-4000-8000-000000000010","name":"Pedido","folders":[],"folderCount":0,"foldersVersion":3449494362}],"totalCount":1}}`.

### `org_form_v1`

Consulta una definición con `forms.read`, incluidas las condiciones, fórmulas y pertenencia a un bloque de ítems.

Llamada `{"name":"org_form_v1","arguments":{"formId":"00000000-0000-0000-0000-000000000001"}}`. Respuesta `{"value":{"name":"Pedido","questions":[]}}`.

### `org_form_lifecycle_v1`

Consulta el estado de los envíos y el retiro con `forms.read`. El resumen de ciclo de vida omite la cantidad de respuestas para credenciales. La planilla se consulta con `formrecords.read`.

Llamada `{"name":"org_form_lifecycle_v1","arguments":{"formId":"00000000-0000-0000-0000-000000000001"}}`. Respuesta `{"value":{"openSends":0,"recordCount":null}}`.

### `org_form_records_overview_v1`

Lista los formularios publicados para quien tiene `formrecords.read`. Admite búsqueda y estado.

Llamada `{"name":"org_form_records_overview_v1","arguments":{"page":1,"pageSize":10}}`. Respuesta `{"value":{"items":[],"totalCount":0}}`.

### `org_form_record_columns_v1`

Consulta las columnas y sus tipos con `formrecords.read`, incluidos los bloques y sus preguntas.

Llamada `{"name":"org_form_record_columns_v1","arguments":{"formId":"00000000-0000-0000-0000-000000000001"}}`. Respuesta `{"value":{"formName":"Pedido","columns":[]}}`.

### `org_form_record_search_v1`

Busca en la planilla de respuestas con `formrecords.read`. En `filters` admite `search`, `companies` (ids o `none`), `respondents` (tipo `Member` o `Contact` e id), `versions`, `received` y `conditions`. Las condiciones de preguntas de un mismo bloque se cumplen en un mismo ítem. `received` admite un rango UTC con fin exclusivo o `preset` (`Today`, `Last7Days`, `ThisMonth`) en la zona de la organización. Si faltan `filters.search` o `filters.received`, se usan respectivamente los argumentos anteriores `search` y `submittedFromUtc`/`submittedToUtc`.

`sort` admite `number`, `submittedAtUtc`, `respondentKind`, `channel`, `field` (con `sortFieldId`) y `catalogField` (con `sortFieldId` y `sortCatalogFieldId`). El prefijo `-` invierte el orden. Los adjuntos devuelven cantidad y si se respondieron.

Llamada `{"name":"org_form_record_search_v1","arguments":{"formId":"00000000-0000-0000-0000-000000000001","page":1,"pageSize":10}}`. Respuesta `{"value":{"items":[],"totalCount":0}}`.

### `org_form_record_v1`

Consulta la respuesta sellada con `formrecords.read`. La conversación y su bandeja aparecen solo si WhatsApp está habilitado y la credencial tiene el permiso vigente de esa bandeja, `whatsapp.customers` o `whatsapp.internal`, en la organización. Los adjuntos solo devuelven cantidad y si se respondieron.

Llamada `{"name":"org_form_record_v1","arguments":{"formId":"00000000-0000-0000-0000-000000000001","recordId":"00000000-0000-0000-0000-000000000002"}}`. Respuesta `{"value":{"displayNumber":"PED-000001","questions":[],"values":{}}}`.

### `form_catalogs_v1`

Ejecuta `form_catalogs@1` con Formularios habilitado y `formcatalogs.read`. Las métricas `count` y `options` cuentan catálogos y opciones.

Llamada `{"name":"form_catalogs_v1","arguments":{"metrics":[{"key":"count"},{"key":"options"}]}}`. Respuesta `{"columns":[{"key":"count"},{"key":"options"}],"rows":[[1,2]],"totalRows":1,"truncated":false}`.

### `form_submissions_v2`

Con `formrecords.read`, suma el estado y excluye revisiones sustituidas. Las consultas que indican la versión 1 conservan sus dimensiones. Las lecturas personales `my_notices`, `my_approvals` y `my_submissions` quedan fuera de MCP externo.

Llamada `{"name":"form_submissions_v2","arguments":{"metrics":[{"key":"count"}],"groupBy":[{"dimension":"state"}]}}`. Respuesta `{"columns":[{"key":"state"},{"key":"count"}],"rows":[["Approved","2"]],"totalRows":1,"truncated":false}`.

### `form_submissions_v1`

Ejecuta `form_submissions@1` con Formularios habilitado y `formrecords.read`. `count` cuenta respuestas, `respondents` cuenta identidades distintas e `items` suma la cantidad de ítems guardados, incluidos los vacíos. Las dimensiones base son `form`, `received`, `company`, `respondent` e `isCustomer`. Una respuesta con varias empresas cuenta en cada grupo de empresa y una sola vez en el total sin agrupar.

Fijá un formulario con `form eq` para usar las claves de `org_form_record_columns_v1`. Los números de nivel respuesta admiten métricas como `sum:field:<id>`. Para un cálculo con monto, agrupá o filtrá por `currency:field:<id>`. Las opciones múltiples aportan una pertenencia por respuesta y valor agrupado. Una subcolumna con varias opciones sirve como dimensión. Las referencias de una subcolumna «De un catálogo» se agrupan por etiqueta sellada. El resultado estructurado identifica esos grupos con claves válidas solamente en ese resultado. Los adjuntos solo aportan presencia y cantidad. Las métricas viajan como texto decimal exacto.

Llamada `{"name":"form_submissions_v1","arguments":{"metrics":[{"key":"count"},{"key":"items"}]}}`. Respuesta `{"columns":[{"key":"count"},{"key":"items"}],"rows":[["2","5"]],"totalRows":1,"truncated":false}`.

### `org_form_settings_v1`

Con `forms.read` y Formularios activo, muestra los límites de archivos y documentos. `id` y `version` sirven para ambas versiones de `forms_settings_edit`.

Llamada `{"name":"org_form_settings_v1","arguments":{}}`. Respuesta `{"value":{"id":"00000000-0000-4000-8000-000000000001","version":0,"maxFileMiB":10}}`.

### `org_form_catalog_v1`

Con `formcatalogs.read` y Formularios activo, pide el `catalogId` obtenido en `org_form_catalogs_v1`. En un catálogo manual, `search`, `page` y `pageSize` permiten filtrar y recorrer las opciones. La respuesta incluye la versión para editar opciones o descartar una propuesta.

Llamada `{"name":"org_form_catalog_v1","arguments":{"catalogId":"00000000-0000-4000-8000-000000000001"}}`. Respuesta `{"value":{"id":"00000000-0000-4000-8000-000000000001","version":7,"name":"Repuestos","options":{"items":[],"totalCount":0}}}`.

### `org_form_missing_topics_v1`

Con `forms.manage`, Formularios y Asistente activos, lista los temas de formularios solicitados que faltan. Admite `search` y `status`. Por defecto muestra los pendientes.

Llamada `{"name":"org_form_missing_topics_v1","arguments":{"page":1,"pageSize":10}}`. Respuesta `{"value":{"items":[{"id":"00000000-0000-4000-8000-000000000001","topic":"Devoluciones","version":7}],"totalCount":1}}`.

### `org_form_documents_v1`

Con `formrecords.read` y Formularios activo, busca documentos por `formId`, `state` o `search`. Con `documentId` solo, informa si el documento sigue en lectura. Omite el contenido, los campos extraídos y los enlaces al archivo.

Llamada `{"name":"org_form_documents_v1","arguments":{"documentId":"00000000-0000-4000-8000-000000000001"}}`. Respuesta `{"value":{"items":[{"id":"00000000-0000-4000-8000-000000000001","fileName":"pedido.pdf"}],"isReading":true,"totalCount":1}}`.

### `org_whatsapp_assistants_v1`

Con `whatsapp.manage`, WhatsApp y Asistente activos, busca por `search` o `status` sin crear un asistente principal. Usá `assistantId` para consultar una ficha. `version` incluye los cambios de conocimiento para editar. `removalVersion` corresponde a la baja.

Llamada `{"name":"org_whatsapp_assistants_v1","arguments":{"assistantId":"00000000-0000-4000-8000-000000000001"}}`. Respuesta `{"value":{"id":"00000000-0000-4000-8000-000000000001","name":"Ventas","isPrimary":false,"isActive":true,"version":9,"removalVersion":7}}`.

### `org_whatsapp_teams_v1`

Con `whatsapp.manage` y WhatsApp activo, busca por nombre con `search` o consulta una ficha con `teamId`. Muestra la bandeja, la cantidad de integrantes y la versión para cambiar el asistente del equipo.

Llamada `{"name":"org_whatsapp_teams_v1","arguments":{"teamId":"00000000-0000-4000-8000-000000000001"}}`. Respuesta `{"value":{"id":"00000000-0000-4000-8000-000000000001","name":"Ventas","inbox":"Customers","memberCount":3,"version":7}}`.

### `org_whatsapp_attention_v1`

Con `whatsapp.manage`, WhatsApp y Asistente activos, devuelve la atención de ambas bandejas. `id` identifica la organización y `version` toma la versión más reciente de las dos.

Llamada `{"name":"org_whatsapp_attention_v1","arguments":{}}`. Respuesta `{"value":{"id":"00000000-0000-4000-8000-000000000001","version":7,"customers":{"mode":"Assistant"},"internal":{"mode":"Person"}}}`.

### `org_whatsapp_unanswered_topics_v1`

Con `whatsapp.manage`, WhatsApp y Asistente activos, lista temas sin respuesta. Admite `status` y `search`. Sin estado explícito consulta los pendientes.

Llamada `{"name":"org_whatsapp_unanswered_topics_v1","arguments":{"page":1,"pageSize":10}}`. Respuesta `{"value":{"items":[{"id":"00000000-0000-4000-8000-000000000001","topic":"Plazos de entrega","version":7}],"totalCount":1}}`.

### `org_whatsapp_settings_v1`

Con `settings.read` y WhatsApp activo, informa los plazos de conservación de los chats y la duración de las sesiones de los flujos.

Llamada `{"name":"org_whatsapp_settings_v1","arguments":{}}`. Respuesta `{"value":{"chatRetentionDays":30,"flowSessionHours":2}}`.

### `roles_create_v1`

Crea un rol con `roles.manage`. Pide `name`, `scope`, `permissions` e `idempotencyKey`. Admite `description` y `companyId` según el alcance.

Llamada `{"name":"roles_create_v1","arguments":{"name":"Lectura operativa","scope":"Organization","permissions":["users.read"],"idempotencyKey":"00000000-0000-4000-8000-000000000002"}}`. Respuesta `{"id":"00000000-0000-4000-8000-000000000001"}`.

### `roles_edit_v1`

Edita un rol con `roles.manage`. Recibe `target`, `version` y los campos a cambiar `name`, `description` o `permissions`.

Llamada `{"name":"roles_edit_v1","arguments":{"target":"00000000-0000-4000-8000-000000000001","version":7,"permissions":[{"op":"add","value":"users.invite"}]}}`. Respuesta `{"version":8}`.

### `roles_remove_v1`

Quita un rol con `roles.manage`. Recibe `target` y `version`.

Llamada `{"name":"roles_remove_v1","arguments":{"target":"00000000-0000-4000-8000-000000000001","version":8}}`. Respuesta `{"removed":true}`.

### `users_invite_v1`

Invita a una persona con `users.invite`. Pide `email` e `idempotencyKey`, y admite `roles` o `companyId` con `companyRoles`. Los roles se indican por nombre exacto.

Llamada `{"name":"users_invite_v1","arguments":{"email":"ana@example.com","idempotencyKey":"00000000-0000-4000-8000-000000000002"}}`. Respuesta `{"invitationId":"00000000-0000-4000-8000-000000000001"}`.

### `users_edit_v1`

Edita las asignaciones de una persona con `users.manage`. Recibe `target`, `version`, `roles` o `companyId` con `companyRoles`. Los roles se indican por nombre exacto.

Llamada `{"name":"users_edit_v1","arguments":{"target":"00000000-0000-4000-8000-000000000001","version":7,"roles":["Lectura operativa"]}}`. Respuesta `{"version":8}`.

### `users_remove_v1`

Quita a una persona con `users.manage`. Pide `target`, `version` e `idempotencyKey` por el aviso que genera.

Llamada `{"name":"users_remove_v1","arguments":{"target":"00000000-0000-4000-8000-000000000001","version":8,"idempotencyKey":"00000000-0000-4000-8000-000000000002"}}`. Respuesta `{"removed":true}`.

### `catalogoptions_edit_v1`

Edita opciones de un catálogo con Formularios habilitado y `formcatalogs.manage`. Recibe `target`, `version` y `options` con operaciones `add`, `change` o `remove`. Indica `key` al cambiar o quitar, y `row` al agregar o cambiar según las columnas del catálogo. La clave identifica la opción por su código o texto exacto.

Llamada `{"name":"catalogoptions_edit_v1","arguments":{"target":"00000000-0000-4000-8000-000000000001","version":7,"options":[{"op":"remove","key":"AZUL"}]}}`. Respuesta `{"version":8}`.

### `formcatalogs_discard_v1`

Descarta un catálogo propuesto pendiente con Formularios habilitado y `formcatalogs.manage`. Recibe el identificador exacto en `target` y la versión vigente en `version`. Aprobar y activar requiere la revisión de una persona en el editor.

Llamada `{"name":"formcatalogs_discard_v1","arguments":{"target":"00000000-0000-4000-8000-000000000001","version":7}}`. Respuesta `{"removed":true}`.

### `forms_settings_edit_v1`

Cambia el tamaño máximo por archivo de Formularios de la organización de la credencial, con `forms.manage` y el módulo habilitado. Con `forms.read`, la credencial obtiene en `org_form_settings_v1` el `id` que envía como `target` y la `version` vigente (0 antes del primer guardado).

Llamada `{"name":"forms_settings_edit_v1","arguments":{"target":"00000000-0000-4000-8000-000000000001","version":0,"maxFileMiB":12}}`. Respuesta `{"version":1}`.

### `forms_settings_edit_v2`

Edita la configuración de archivos y documentos de la organización de la credencial. Requiere el módulo Formularios habilitado y `forms.manage`. Usá el mismo `target` y la misma consulta de `version` que en la versión 1. Enviá `maxFileMiB` aunque sólo quieras ajustar un límite documental. Podés incluir `loadsPerSpreadsheet`, `pdfPages`, `rereadsPerPersonPerDay`, `similarDocumentsToSuggest`, `proposedExpiryDays` y `discardedRetentionDays`. Los límites documentales omitidos conservan su valor y los enviados respetan los máximos de Plataforma.

Llamada `{"name":"forms_settings_edit_v2","arguments":{"target":"00000000-0000-4000-8000-000000000001","version":1,"maxFileMiB":12,"loadsPerSpreadsheet":2,"pdfPages":5}}`. Respuesta `{"version":2}`.

### `assistant_agent_edit_v2`

Edita el perfil, los conocimientos o los casos de un asistente de WhatsApp de la organización. Requiere `whatsapp.manage` y la `version` de la ficha en `org_whatsapp_assistants_v1`.

Llamada `{"name":"assistant_agent_edit_v2","arguments":{"target":"00000000-0000-4000-8000-000000000001","version":7,"presentation":"Puedo ayudarte con tus pedidos."}}`. Respuesta `{"version":8,"knowledgeVersion":3}`.

### `assistants_create_v1`

Da de alta un asistente secundario. Requiere `whatsapp.manage`. Repetí la misma clave de idempotencia para recuperar el alta si se perdió la respuesta.

Llamada `{"name":"assistants_create_v1","arguments":{"name":"Pedidos","idempotencyKey":"00000000-0000-4000-8000-000000000002"}}`. Respuesta `{"id":"00000000-0000-4000-8000-000000000001","name":"Pedidos","isPrimary":false,"isActive":true,"profile":null,"cases":[],"limits":{"customers":{"maxReplyLength":0,"repliesPerDay":0,"formOffersPerDay":0,"reofferDeclined":null},"internal":{"maxReplyLength":0,"repliesPerDay":0,"formOffersPerDay":0,"reofferDeclined":null}},"version":1,"knowledge":null,"knowledgeVersion":null,"conversationQuota":null}`.

### `assistants_remove_v1`

Da de baja un asistente secundario activo con `whatsapp.manage`. Para comprobar que sigue vigente, enviá `removalVersion` de `org_whatsapp_assistants_v1` en el campo opcional `version`. Los equipos que lo usaban pasan al principal.

Llamada `{"name":"assistants_remove_v1","arguments":{"target":"00000000-0000-4000-8000-000000000001","version":7}}`. Respuesta `{"version":8}`.

### `whatsappteams_assistant_edit_v1`

Asigna un asistente a un equipo de WhatsApp de la organización. Requiere `whatsapp.manage` y la versión vigente del equipo. El valor `primary` usa el asistente principal de la organización.

Llamada `{"name":"whatsappteams_assistant_edit_v1","arguments":{"target":"00000000-0000-4000-8000-000000000001","version":7,"assistantId":"primary"}}`. Respuesta `{"version":8}`.

### `whatsappattention_edit_v1`

Configura la atención de Clientes e Internos con `whatsapp.manage` y ambos módulos habilitados. Usá el `id` de `org_whatsapp_attention_v1` como `target` y su `version`, que vale 0 antes del primer guardado. Los campos `customersMode` e `internalMode` usan `Person` o `Assistant`. La vuelta usa `Idle`, `Resolved` o `Never`. Los minutos corresponden a `Idle`.

Llamada `{"name":"whatsappattention_edit_v1","arguments":{"target":"00000000-0000-4000-8000-000000000001","version":0,"customersMode":"Assistant","customersReturnRule":"Resolved"}}`. Respuesta `{"customers":{"mode":"Assistant","returnRule":"Resolved","idleMinutes":null,"version":109},"internal":{"mode":"Person","returnRule":"Never","idleMinutes":null,"version":109}}`.

### `unansweredtopics_dismiss_v1`

Descarta un tema de preguntas sin respuesta de la organización de la credencial. Requiere Asistente y WhatsApp habilitados y `whatsapp.manage`. Tomá el `id` de `org_whatsapp_unanswered_topics_v1` como `target` y su `version` para detectar si hubo nuevas preguntas. La versión es opcional.

Llamada `{"name":"unansweredtopics_dismiss_v1","arguments":{"target":"00000000-0000-4000-8000-000000000001","version":7}}`. Respuesta `{"version":8}`.

### `missingforms_dismiss_v1`

Descarta un tema de formularios que faltan de la organización de la credencial. Requiere Asistente y Formularios habilitados y `forms.manage`. Usá el `id` de `org_form_missing_topics_v1` como `target` y su `version` para detectar si cambió el tema. La versión es opcional.

Llamada `{"name":"missingforms_dismiss_v1","arguments":{"target":"00000000-0000-4000-8000-000000000001","version":7}}`. Respuesta `{"version":8}`.

### `org_form_folders_v1`

Lista y busca carpetas con cualquiera de `forms.manage`, `forms.read`, `formrecords.read`, `formrecords.create`, `formapprovals.decide`, `formcatalogs.read` o `formcatalogs.manage`. Admite `page`, `pageSize`, `search`, `scope` (`forms` o `catalogs`) y `rootsOnly` (solo con `forms.manage`). Un filtro que la credencial no puede usar vuelve como `Validation.Failed` en ese argumento.

Llamada `{"name":"org_form_folders_v1","arguments":{"page":1,"pageSize":20,"scope":"forms"}}`. Respuesta `{"value":{"items":[{"id":"00000000-0000-4000-8000-000000000001","parentFolderId":null,"parentName":null,"name":"Ventas","icon":"📁","systemKey":null}],"totalCount":1,"page":1,"pageSize":20}}`.

### `org_form_folder_v1`

Consulta una carpeta con `forms.manage`: su `version`, que piden las escrituras, y los recuentos de su subárbol, para mirarlos antes de borrarla.

Llamada `{"name":"org_form_folder_v1","arguments":{"folderId":"00000000-0000-4000-8000-000000000001"}}`. Respuesta `{"value":{"id":"00000000-0000-4000-8000-000000000001","parentFolderId":null,"parentName":null,"name":"Ventas","icon":"📁","systemKey":null,"version":1,"subfolderCount":1,"formCount":3,"catalogCount":1,"directFormCount":2,"directCatalogCount":1,"canMove":false,"canDelete":true}}`.

### `org_form_folder_menu_v1`

Dice dónde se abre un formulario, con cualquiera de `forms.manage`, `forms.read`, `formrecords.read`, `formrecords.create` o `formapprovals.decide`. Con `search` devuelve una fila por cada carpeta donde está un formulario activo que coincide, de a una página (`page` y `pageSize`), y `folderId` limita la búsqueda a una carpeta raíz. Sin `search` devuelve las carpetas raíz que la credencial puede ver o, con `folderId`, el panel de esa carpeta con sus formularios y subcarpetas; el de una subcarpeta trae solo sus formularios.

Llamada `{"name":"org_form_folder_menu_v1","arguments":{"search":"Remito"}}`. Respuesta `{"value":{"items":[{"formId":"00000000-0000-4000-8000-000000000010","formName":"Remito","folderId":"00000000-0000-4000-8000-000000000002","folderName":"Despacho","parentFolderId":"00000000-0000-4000-8000-000000000001","parentFolderName":"Operaciones","openTarget":"Entry","canAddRecord":true}],"totalCount":1,"page":1,"pageSize":20}}`.

### `org_form_catalogs_v1`

Lista catálogos de la organización con `formcatalogs.read` y admite `folderId` o `withoutFolder` para detectar catálogos sin carpeta. Cada fila trae sus carpetas (hasta 20, y `folderCount` dice cuántas son) y `foldersVersion`, la `version` que pide [`formcatalogs_folders_assign_v1`](#formcatalogs_folders_assign_v1).

Llamada `{"name":"org_form_catalogs_v1","arguments":{"page":1,"pageSize":20,"withoutFolder":true}}`. Respuesta `{"value":{"items":[{"id":"00000000-0000-4000-8000-000000000020","name":"Sucursales","source":"Manual","valueType":"Text","optionsCount":4,"isActive":true,"usable":true,"usedByCount":1,"folders":[],"folderCount":0,"foldersVersion":3449494362}],"totalCount":1,"page":1,"pageSize":20}}`.

### `helpdesk_create_v1`

La acción `helpdesk.create@1` abre un pedido compartido a nombre de una integración con el permiso `helpdesk.request` y Soporte activo. Acepta un problema (`Problem`) o una mejora (`Improvement`). No admite capturas, pedidos privados ni un autor elegido por el cliente. Para recuperar el comprobante sin duplicar el pedido, repetí los mismos datos y la misma clave.

Llamada `{"name":"helpdesk_create_v1","arguments":{"type":"Problem","title":"No puedo descargar el informe","description":"La descarga se interrumpe al finalizar.","idempotencyKey":"00000000-0000-4000-8000-000000000002"}}`. Respuesta `{"id":"00000000-0000-4000-8000-000000000001","path":"/org/soporte/00000000-0000-4000-8000-000000000001","message":"Soporte recibió el pedido. El enlace requiere iniciar sesión. En Soporte lo puede consultar quien tenga permiso para ver los pedidos de toda la organización."}`.

### `formfolders_create_v1`

Crea una carpeta de primer nivel o una subcarpeta con `forms.manage`. Pide `name` e `idempotencyKey`, y admite `parentFolder` (carpeta raíz por nombre exacto o identificador; sin ella queda en el primer nivel) e `icon` (emoji único opcional).

Llamada `{"name":"formfolders_create_v1","arguments":{"name":"Ventas","icon":"💼","idempotencyKey":"00000000-0000-4000-8000-000000000002"}}`. Respuesta `{"id":"00000000-0000-4000-8000-000000000001","parentFolderId":null,"name":"Ventas","icon":"💼","systemKey":null,"version":1}`.

### `formfolders_edit_v1`

Edita el nombre o el emoji de una carpeta con `forms.manage`. Recibe `target`, `version` y lo que cambia, `name` o `icon`: lo que no se manda queda como está.

Llamada `{"name":"formfolders_edit_v1","arguments":{"target":"00000000-0000-4000-8000-000000000001","version":1,"name":"Comercial","icon":"📊"}}`. Respuesta `{"version":2}`.

### `formfolders_move_v1`

Mueve una carpeta con `forms.manage`. `parentFolder` va siempre: una carpeta raíz por nombre exacto o identificador, o vacío para dejarla en el primer nivel. Si falta, no se mueve y responde `Validation.Failed` en `parentFolder`.

Llamada `{"name":"formfolders_move_v1","arguments":{"target":"00000000-0000-4000-8000-000000000002","version":1,"parentFolder":"00000000-0000-4000-8000-000000000001"}}`. Respuesta `{"version":2}`.

### `formfolders_remove_v1`

Borra una carpeta (y sus subcarpetas si es raíz) y sus vínculos con `forms.manage`, conservando todos los formularios y catálogos. Antes leé en [`org_form_folder_v1`](#org_form_folder_v1) la `version` y cuántas subcarpetas, formularios y catálogos incluye.

Llamada `{"name":"formfolders_remove_v1","arguments":{"target":"00000000-0000-4000-8000-000000000001","version":2}}`. Respuesta `{"removed":true}`.

### `formfolders_forms_assign_v1`

Agrega o quita formularios en una carpeta con `forms.manage`. Recibe `target`, `version` y `forms` con hasta 200 nombres exactos, identificadores u operaciones `add`/`remove`. Agregar y quitar el mismo en un pedido da error en su lugar de la lista.

Llamada `{"name":"formfolders_forms_assign_v1","arguments":{"target":"00000000-0000-4000-8000-000000000001","version":2,"forms":[{"op":"add","value":"00000000-0000-4000-8000-000000000010"}]}}`. Respuesta `{"version":3}`.

### `forms_folders_assign_v1`

Agrega o quita carpetas de un formulario con `forms.manage`. Recibe `target` (el formulario), `folders` y `version`, que es el `foldersVersion` de su fila en [`org_forms_v1`](#org_forms_v1) o la `version` que devolvió la última asignación. No es la del formulario ni la de la carpeta.

Llamada `{"name":"forms_folders_assign_v1","arguments":{"target":"00000000-0000-4000-8000-000000000010","version":3449494362,"folders":[{"op":"add","value":"00000000-0000-4000-8000-000000000001"}]}}`. Respuesta `{"revision":"EeWU9IGVjBDjAV0L8ER6IvBoqKZH9HXfFc4serS48_E","folderIds":["00000000-0000-4000-8000-000000000001"],"version":2568068001}`.

### `formcatalogs_folders_assign_v1`

Agrega o quita carpetas de un catálogo con `formcatalogs.manage`. Recibe `target` (el catálogo), `folders` y `version`, que es el `foldersVersion` de su fila en [`org_form_catalogs_v1`](#org_form_catalogs_v1) o la `version` que devolvió la última asignación.

Llamada `{"name":"formcatalogs_folders_assign_v1","arguments":{"target":"00000000-0000-4000-8000-000000000020","version":3449494362,"folders":[{"op":"add","value":"00000000-0000-4000-8000-000000000001"}]}}`. Respuesta `{"revision":"EeWU9IGVjBDjAV0L8ER6IvBoqKZH9HXfFc4serS48_E","folderIds":["00000000-0000-4000-8000-000000000001"],"version":2568068001}`.

### `org_help_v1`

Lee las guías publicadas para credenciales (`forIntegrations`), también disponibles como recursos `help://<topicKey>` con `resources/list` y `resources/read`. `topicKey` pide un tema y `search` trae hasta tres coincidencias por palabras en título, claves y texto, sin distinguir acentos. Sin ninguno de los dos, o si nada coincide, devuelve en `topics` los temas que puede pedir. Comprueba acceso Business, permisos vigentes y todos los módulos de la pantalla antes de buscar y al entregar. Una guía de empresa exige los permisos juntos en una misma empresa. La cuenta personal, sus avisos y la gestión de credenciales quedan fuera.

Los artículos vienen con el Asistente. En una instalación sin ese módulo la herramienta no se ofrece, `resources/list` va vacío y el resto del servidor sigue igual.

Llamada `{"name":"org_help_v1","arguments":{"topicKey":"forms.folders","language":"es"}}`. Respuesta `{"articles":[{"topicKey":"forms.folders","title":"Carpetas de formularios y catálogos","text":"# Carpetas de formularios y catálogos"}]}`.

### `submit_feedback_v1`

Recibe comentarios sin permiso adicional para una credencial válida. `kind` admite `missing`, `unexpected`, `error`, `unclear` u `other`. `detail` admite entre 1 y 500 caracteres. Si enviás `tool`, tiene que ser una de tus herramientas en vivo. En `/mcp/vistas` vale también la de revisar. `traceId` es opcional.

Llamada `{"name":"submit_feedback_v1","arguments":{"kind":"unclear","tool":"org_users_v1","detail":"Necesito un ejemplo del filtro de estado."}}`. Respuesta `{"received":true}`.

## Revisar y confirmar en una vista

En el mismo origen hay una segunda dirección, `POST /mcp/vistas`, para los programas que muestran vistas ([MCP Apps](https://modelcontextprotocol.io/extensions/apps/overview.md)). Usa la misma credencial, el mismo módulo y las mismas cuotas que `/mcp`. La ruta elige qué herramientas se ofrecen, nunca acredita quién llama.

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["La IA pide revisar una acción"] --> B["El servidor la prepara sin guardar"]
  B --> C["La persona ve cómo quedaría"]
  C -->|"Corrige"| B
  C -->|"Verificada y toca el botón"| D["La vista pide el comprobante"]
  D --> E["El servidor vuelve a comprobar todo y guarda una vez"]
  C -->|"Sin verificar"| F["Abre la aplicación"]
```

| Operación | Herramienta | Quién la ve | Permiso | Guarda |
|---|---|---|---|---|
| Revisar | `<acción>_review_v<n>`, como `users_invite_review_v1` | la IA y la vista | el de la acción | no |
| Corregir y volver a revisar | `action_update_v1` | la vista | el de la acción | no |
| Opciones de un campo | `action_options_v1` | la vista | el de la acción y el de leer lo que se elige | no |
| Pedir el comprobante y confirmar | `action_confirm_v1` | la vista, solo en una conexión verificada | el de la acción | sí |
| Ver cómo quedó si se perdió la respuesta | `action_status_v1` | la vista, solo en una conexión verificada | el de la acción | no |

- **Las 24 acciones que ya guardan por `/mcp`** se revisan con una sola vista, que se arma con lo que cada área declara (`HasView` en su `ActionSource`). Ahí la herramienta directa no existe, tampoco si se la llama por su nombre. Lo demás, como `brand_edit_v1`, las lecturas y los reportes, sigue igual. `/mcp` no cambia.
- **Confirmar está apagado de fábrica.** Se prende sumando `<identificador>:<prefijo>` de la credencial a `Integrations:Views:ConfirmingCredentials`, después de comprobar con ese programa que la IA no recibe el borrador ni el comprobante y que no puede llamar a `action_confirm_v1`. El prefijo son los ocho caracteres públicos del secreto, los que siguen a `abmi_`, y cambian al rotarlo. **Rotar la credencial apaga la confirmación** hasta verificar el programa de nuevo y cargar el prefijo nuevo. Un valor mal escrito no deja arrancar la aplicación y el error dice cómo se escribe. Sin una conexión verificada, la vista revisa y ofrece «Abrir en la aplicación».
- **El comprobante no frena a la IA.** El servidor no distingue una llamada de la vista de otra del mismo programa: quien tenga el borrador y pueda llamar a `action_confirm_v1` consigue el comprobante y guarda. La única barrera es que el programa reserve esa herramienta y los datos privados a la vista. Por eso se comprueba en cada programa antes de prenderla.
- **Para qué sirve el comprobante.** Asegura que se guarda lo que se vio, una vez y a tiempo. Ata la credencial, la organización, la empresa, la acción, el tipo de destino, su identificador y su versión, y todo lo que se mostró. Vence a los 30 minutos de la revisión: pedirlo no los renueva. Si cambia un nombre, un permiso de un rol o el registro, hay que revisar de nuevo. El borrador que acompaña a la revisión no se acepta en su lugar, pero alcanza para pedirlo.
- **Una sola vez.** Las cinco acciones con clave recuperan su recibo al repetir. Las otras 19 van con la versión que se vio. Después de mandar el comprobante, todo error de transporte es «Sin confirmar», también un rechazo del programa, un 401, un 404 o un 429: pudo haberse guardado y perderse la respuesta. La vista no deja repetir, conserva «Abrir en la aplicación» y ofrece «Ver cómo está ahora». Con recibo, `action_status_v1` asegura que se hizo. Sin recibo, cuenta cómo está el registro, sin decir quién lo cambió.
- **Si se pierde el acceso,** también a la empresa, se retiran los datos. Si pasa justo después de guardar, la vista dice que se guardó y que ya no se puede ver el resultado. Nunca lo muestra como un rechazo.
- **Lo que recibe cada uno.** La IA, un texto corto que dice que todavía no se guardó; si el programa no avisó que muestra vistas, también el resumen. La vista, los datos de [`mcp-views.json`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/contracts/mcp-views.json) y el borrador sellado. El comprobante viaja solo en la respuesta a la vista.
- **Sin el archivo de la vista** (`wwwroot/mcp-views/accion.html`, del build del front) queda un aviso en los registros y la revisión sale en texto con el enlace. No se puede confirmar.
- **Queda afuera:** corregir filas, como las opciones de un catálogo, que se ven y se corrigen en la aplicación; las consultas en una vista; y Plataforma.

## Comentarios del agente

- `submit_feedback_v1` permite que el agente cuente qué le faltó o qué resultado no esperaba. La organización lo ve en la ficha de la credencial que lo mandó; Plataforma recibe solo cantidades por tipo y herramienta.
- Se borran solos al vencer el plazo que fija Plataforma en Privacidad y retención (`IntegrationFeedbackRetentionDays`).

## Errores

Los textos en es y en están en `IntegrationsTexts.resx`, y los de `Tenancy`, que son del núcleo, en `Errors.resx`.

| Código | Cuándo | Texto |
|---|---|---|
| `Integrations.Credential.NotFound` (404) | la credencial no existe o es de otra organización | «No encontramos la integración.» |
| `Integrations.Credential.NameTaken` (409) | otra credencial activa tiene ese nombre | «Ya hay una integración activa con ese nombre.» |
| `Integrations.Credential.OwnerRoleNotAllowed` (422) | se asigna el rol Dueño | «Una integración no puede tener el rol Dueño.» |
| `Integrations.Credential.AlreadyRevoked` (409) | la credencial ya estaba dada de baja | «La integración ya se dio de baja.» |
| `Integrations.Credential.SecretAlreadyIssued` (409) | se repite un alta o una rotación ya respondida | «El secreto ya se mostró. Si no lo guardaste, generá uno nuevo.» |
| `Integrations.Credential.Invalid` (401) | `POST /mcp` sin una credencial válida, vigente y de una organización activa | «La credencial de integración no es válida.» |
| `Integrations.ModuleDisabled` (409) | el módulo está apagado en la organización | «El módulo Integraciones está apagado para esta organización.» |
| error MCP `InvalidParams` (`McpToolEndpoint`) | la herramienta pedida no está disponible para esta credencial | «La herramienta no está disponible.» |
| `Tenancy.Tenant.Maintenance` (en el resultado) | la organización está en mantenimiento | «La organización está en mantenimiento. No se puede consultar ni guardar por ahora. Probá de nuevo en unos minutos.» |
| `Tenancy.Tenant.DataUnavailable` (en el resultado) | la base con los datos de la organización no responde | «No pudimos acceder a los datos de la organización. Probá de nuevo en unos minutos. Si era un cambio, fijate antes si quedó guardado.» |
| error MCP `InternalError`, con uno de esos dos códigos en `data.code` (`McpHelpTool`) | se lee una guía con `resources/read` en cualquiera de los dos casos | los mismos textos |
| error MCP `ResourceNotFound` (`McpHelpTool`) | el artículo pedido no existe o esta credencial no lo puede leer | «El recurso no está disponible. Listá los recursos para ver los que podés leer.» |

## Primer despliegue

Al desplegar por primera vez una versión con el actor de integración, el módulo queda apagado hasta que todas las copias, incluida la imagen de la vuelta atrás, conozcan esos lectores ([ADR 0060](/decisions/0060-dos-versiones-conviven)).

## Carpetas

| Carpeta | Responsabilidad |
|---|---|
| `src/ArquitecturaBaseMultitenant.Api/Modules/Integrations` | Contrato HTTP, autenticación, transporte y catálogo MCP |
| `src/ArquitecturaBaseMultitenant.Application/Modules/Integrations` | Gestión de credenciales, autorización, comentarios y avisos |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Integrations` | Persistencia, políticas RLS, trabajo diario y métricas |
| `src/ArquitecturaBaseMultitenant.Domain/Integrations` | Credenciales, asignaciones, vencimiento y comentarios |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Integrations` | vencimientos, comentarios y cuotas del servidor MCP |

## Lo verifica

- `IntegrationCredentialManagementTests`, `IntegrationCredentialIsolationTests` e `IntegrationRolePermissionTests` comprueban administración, rotación, aislamiento, permisos y escrituras.
- `IntegrationCredentialExpiryNoticeTests`, `IntegrationFeedbackTests` y `McpIpAdmissionTests` comprueban avisos entre réplicas, retención y cuotas.
- `McpPausedOrganizationTests` comprueba que una organización en mantenimiento o sin sus datos no ejecuta ninguna herramienta, no entrega guías ni gasta la clave, y que lo demás responde igual.
- `CapabilityCoverageTests` controla las rutas de Empresa y Plataforma y las excepciones por canal. `CapabilityDeclarationTests` cruza cada acción MCP con la consulta de su destino. `McpDocumentationTests` comprueba los ejemplos de todas las fichas.
- `McpFormManagementTests` y `McpWhatsAppManagementTests` consultan identificadores y versiones, guardan con los datos vigentes y prueban el rechazo de versiones viejas. `IntegrationToolsEndpointTests` compara la vista previa con `tools/list`.
- `McpActionViewTests` recorre la dirección de vistas: qué se ofrece en cada una, que revisar no guarda ni deja el correo en los registros, un solo cambio con dos toques en dos copias, y el rechazo por versión, permiso, otra credencial, otra organización o vencimiento. También la rotación, la empresa perdida antes y después de guardar, la respuesta perdida, el módulo apagado, altas, ediciones y bajas de cada área, y que `/mcp` conserve sus esquemas y respuestas. `McpViewContractTests` comprueba que cada acción activada se dibuja entera en los dos idiomas y cumple el contrato.
- `McpFormFolderTests` organiza carpetas solo con lo que devuelven las herramientas, prueba qué queda sin cada permiso y qué ayuda recibe cada credencial. `McpHelpTests` comprueba que el servidor siga en pie sin los artículos.

---

*Revisado el 02/01/2027.*
