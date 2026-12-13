# Integraciones MCP

Una organización con el módulo Integraciones puede darles a sistemas externos credenciales con roles propios. Desde Configuración › Integraciones, quien tiene permiso puede crear, editar, rotar y dar de baja las credenciales. Los operadores de Plataforma las administran a pedido de la organización y registran un motivo en cada escritura.

## Administrar credenciales

En Configuración › Integraciones, `integrations.manage` permite administrar credenciales y leer sus comentarios cuando el módulo está habilitado. La credencial tiene sus propios roles de organización o empresa. Desde la organización se pueden asignar solo permisos propios. Una credencial jamás recibe el rol Dueño ni el permiso efectivo `integrations.manage`.

Al crear o rotar se elige un vencimiento de 30, 90, 180 o 365 días. La campana avisa en los siete días previos. La baja es definitiva. En Plataforma, `platform.integrations.read` abre el listado y `platform.integrations.manage` permite escribir con motivo obligatorio. Cada operación registra su evento en la organización correspondiente.

Al actualizar una instalación existente, una migración concede los dos permisos de Integraciones a quienes ya administran operadores de Plataforma (`platform.operators.manage`). La concesión queda en Auditoría. Los cambios de permisos posteriores se conservan al reiniciar.

La API identifica las credenciales ajenas con `Integrations.Credential.NotFound`, los nombres repetidos con `Integrations.Credential.NameTaken` y un intento de asignar el rol Dueño con `Integrations.Credential.OwnerRoleNotAllowed`.

## Conectar un cliente

`POST /mcp` acepta MCP Streamable HTTP sin sesión en el servidor. Configurá el cliente con la dirección HTTPS de la instalación terminada en `/mcp` y el encabezado `Authorization: Bearer <secreto>`. Guardá el secreto cuando lo copies al crear o rotar la credencial. Desde que se confirma una rotación, los pedidos nuevos con el secreto anterior reciben 401.

El servidor enumera las herramientas disponibles en cada llamada según los roles, las empresas y los módulos habilitados. Esas condiciones se comprueban también cuando se pide ejecutar una herramienta.

## Cuotas y auditoría

Después del límite por IP, cada pedido autenticado aplica las cuotas de la organización y de la credencial. La cuota `integrationCall` se administra desde Configuración de Plataforma. De entrada permite 120 pedidos por credencial en 60 segundos. Un 429 informa `Retry-After`.

La API verifica el secreto contra su huella guardada. Los cambios quedan atribuidos a la integración o al operador de Plataforma que los confirmó. Las escrituras MCP pasan por las mismas reglas y servicios de negocio que usa la web. Para las operaciones que llevan clave de idempotencia, el recibo de una escritura confirmada se puede recuperar aunque la respuesta se haya perdido.

## Herramientas

`tools/list` publica el esquema exacto de lo que esta credencial puede usar. Los ejemplos muestran los argumentos y una respuesta ilustrativa abreviada. Los reportes reciben `metrics` y, opcionalmente, `filters`, `groupBy` y `sort`. La lista de métricas, dimensiones y operadores depende de cada dataset. Devuelven hasta 50 filas agregadas con sus columnas, el total y el indicador `truncated`.

Los destinos y las referencias de empresa usan identificadores UUID. Las acciones validan los campos con los mismos servicios que las pantallas. Una versión desactualizada da un conflicto. Repetir una acción con la misma clave de idempotencia y los mismos argumentos recupera el recibo sin repetir el efecto.

### `org_users_v1`

Lista personas de la organización, con `users.read`. `page` y `pageSize` son obligatorios. `status` es opcional.

Llamada `{"name":"org_users_v1","arguments":{"page":1,"pageSize":10}}`. Respuesta `{"value":{"items":[],"totalCount":0}}`.

### `org_find_person_v1`

Busca personas de la organización por `search`, con `users.read`. También indica `page` y `pageSize`.

Llamada `{"name":"org_find_person_v1","arguments":{"search":"Ana","page":1,"pageSize":10}}`. Respuesta `{"value":{"items":[],"totalCount":0}}`.

### `org_invitations_v1`

Lista invitaciones, con `users.read`. Indica `status` como `Pending` o `Expired`, además de `page` y `pageSize`.

Llamada `{"name":"org_invitations_v1","arguments":{"status":"Pending","page":1,"pageSize":10}}`. Respuesta `{"value":{"items":[],"totalCount":0}}`.

### `org_pending_v1`

Muestra los pendientes cuyo manejo permiten los roles y el alcance de la credencial. Se llama sin argumentos. Cada área comprueba sus permisos.

Llamada `{"name":"org_pending_v1","arguments":{}}`. Respuesta `{"value":[]}`.

### `org_companies_v1`

Lista empresas con `companies.read`. Recibe `page` y `pageSize`, con `status` o `search` opcionales.

Llamada `{"name":"org_companies_v1","arguments":{"page":1,"pageSize":10}}`. Respuesta `{"value":{"items":[],"totalCount":0}}`.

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

Lee las entradas de auditoría, con `audit.read`. Recibe `cursor`, `fromUtc` y `toUtc` opcionales.

Llamada `{"name":"org_audit_v1","arguments":{"fromUtc":"2026-12-01T00:00:00Z"}}`. Respuesta `{"value":{"items":[],"nextCursor":null,"hasMore":false}}`.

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

Lista las definiciones de la organización con `forms.read` y Formularios habilitado. Admite texto de búsqueda y estado.

Llamada `{"name":"org_forms_v1","arguments":{"page":1,"pageSize":10}}`. Respuesta `{"value":{"items":[],"totalCount":0}}`.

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

### `form_submissions_v1`

Ejecuta `form_submissions@1` con Formularios habilitado y `formrecords.read`. `count` cuenta respuestas, `respondents` cuenta identidades distintas e `items` suma la cantidad de ítems guardados, incluidos los vacíos. Las dimensiones base son `form`, `received`, `company`, `respondent` e `isCustomer`. Una respuesta con varias empresas cuenta en cada grupo de empresa y una sola vez en el total sin agrupar.

Fijá un formulario con `form eq` para usar las claves de `org_form_record_columns_v1`. Los números de nivel respuesta admiten métricas como `sum:field:<id>`. Para un cálculo con monto, agrupá o filtrá por `currency:field:<id>`. Las opciones múltiples aportan una pertenencia por respuesta y valor agrupado. Una subcolumna con varias opciones sirve como dimensión. Las referencias de una subcolumna «De un catálogo» se agrupan por etiqueta sellada. El resultado estructurado identifica esos grupos con claves válidas solamente en ese resultado. Los adjuntos solo aportan presencia y cantidad. Las métricas viajan como texto decimal exacto.

Llamada `{"name":"form_submissions_v1","arguments":{"metrics":[{"key":"count"},{"key":"items"}]}}`. Respuesta `{"columns":[{"key":"count"},{"key":"items"}],"rows":[["2","5"]],"totalRows":1,"truncated":false}`.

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

Cambia el tamaño máximo por archivo de Formularios de la organización de la credencial, con `forms.manage` y el módulo habilitado. Para configurar el cliente, una persona con acceso de Empresa a esa misma organización obtiene el identificador de `activeTenantId` en `GET /api/me`. Ese valor va en `target`. Con `forms.read` puede consultar la versión en `GET /api/organization/forms/settings` (0 antes del primer guardado).

Llamada `{"name":"forms_settings_edit_v1","arguments":{"target":"00000000-0000-4000-8000-000000000001","version":0,"maxFileMiB":12}}`. Respuesta `{"version":1}`.

### `forms_settings_edit_v2`

Edita la configuración de archivos y documentos de la organización de la credencial. Requiere el módulo Formularios habilitado y `forms.manage`. Usá el mismo `target` y la misma consulta de `version` que en la versión 1. Enviá `maxFileMiB` aunque sólo quieras ajustar un límite documental. Podés incluir `loadsPerSpreadsheet`, `pdfPages`, `rereadsPerPersonPerDay`, `similarDocumentsToSuggest`, `proposedExpiryDays` y `discardedRetentionDays`. Los límites documentales omitidos conservan su valor y los enviados respetan los máximos de Plataforma.

Llamada `{"name":"forms_settings_edit_v2","arguments":{"target":"00000000-0000-4000-8000-000000000001","version":1,"maxFileMiB":12,"loadsPerSpreadsheet":2,"pdfPages":5}}`. Respuesta `{"version":2}`.

### `assistant_agent_edit_v2`

Edita el perfil, los conocimientos o los casos de un asistente de WhatsApp de la organización. Requiere `whatsapp.manage` y la versión vigente del asistente.

Llamada `{"name":"assistant_agent_edit_v2","arguments":{"target":"00000000-0000-4000-8000-000000000001","version":7,"presentation":"Puedo ayudarte con tus pedidos."}}`. Respuesta `{"version":8,"knowledgeVersion":3}`.

### `assistants_create_v1`

Da de alta un asistente secundario. Requiere `whatsapp.manage`. Repetí la misma clave de idempotencia para recuperar el alta si se perdió la respuesta.

Llamada `{"name":"assistants_create_v1","arguments":{"name":"Pedidos","idempotencyKey":"00000000-0000-4000-8000-000000000002"}}`. Respuesta `{"id":"00000000-0000-4000-8000-000000000001","name":"Pedidos","isPrimary":false,"isActive":true,"profile":null,"cases":[],"limits":{"customers":{"maxReplyLength":0,"repliesPerDay":0,"formOffersPerDay":0,"reofferDeclined":null},"internal":{"maxReplyLength":0,"repliesPerDay":0,"formOffersPerDay":0,"reofferDeclined":null}},"version":1,"knowledge":null,"knowledgeVersion":null,"conversationQuota":null}`.

### `assistants_remove_v1`

Da de baja un asistente secundario activo. Requiere `whatsapp.manage` y la versión vigente. Los equipos que lo usaban pasan al principal.

Llamada `{"name":"assistants_remove_v1","arguments":{"target":"00000000-0000-4000-8000-000000000001","version":7}}`. Respuesta `{"version":8}`.

### `whatsappteams_assistant_edit_v1`

Asigna un asistente a un equipo de WhatsApp de la organización. Requiere `whatsapp.manage` y la versión vigente del equipo. El valor `primary` usa el asistente principal de la organización.

Llamada `{"name":"whatsappteams_assistant_edit_v1","arguments":{"target":"00000000-0000-4000-8000-000000000001","version":7,"assistantId":"primary"}}`. Respuesta `{"version":8}`.

### `whatsappattention_edit_v1`

Configura la atención de Clientes e Internos con `whatsapp.manage` y ambos módulos habilitados. Usá el `activeTenantId` de la organización como `target`. Enviá la versión más reciente de las dos bandejas consultadas en `GET /api/organization/whatsapp/attention`, o 0 antes del primer guardado. Los campos `customersMode` e `internalMode` usan `Person` o `Assistant`. La vuelta usa `Idle`, `Resolved` o `Never`. Los minutos corresponden a `Idle`.

Llamada `{"name":"whatsappattention_edit_v1","arguments":{"target":"00000000-0000-4000-8000-000000000001","version":0,"customersMode":"Assistant","customersReturnRule":"Resolved"}}`. Respuesta `{"customers":{"mode":"Assistant","returnRule":"Resolved","idleMinutes":null,"version":109},"internal":{"mode":"Person","returnRule":"Never","idleMinutes":null,"version":109}}`.

### `unansweredtopics_dismiss_v1`

Descarta un tema de preguntas sin respuesta de la organización de la credencial. Requiere Asistente y WhatsApp habilitados y `whatsapp.manage`. Usá el identificador y la versión que devuelve `GET /api/organization/whatsapp/unanswered-topics`.

Llamada `{"name":"unansweredtopics_dismiss_v1","arguments":{"target":"00000000-0000-4000-8000-000000000001","version":7}}`. Respuesta `{"version":8}`.

### `missingforms_dismiss_v1`

Descarta un tema de formularios que faltan de la organización de la credencial. Requiere Asistente y Formularios habilitados y `forms.manage`. Usá el identificador y la versión que devuelve `GET /api/organization/forms/missing`.

Llamada `{"name":"missingforms_dismiss_v1","arguments":{"target":"00000000-0000-4000-8000-000000000001","version":7}}`. Respuesta `{"version":8}`.

### `submit_feedback_v1`

Recibe comentarios sin permiso adicional para una credencial válida. `kind` admite `missing`, `unexpected`, `error`, `unclear` u `other`. `detail` admite entre 1 y 500 caracteres. Si enviás `tool`, tiene que ser una de tus herramientas en vivo. `traceId` es opcional.

Llamada `{"name":"submit_feedback_v1","arguments":{"kind":"unclear","tool":"org_users_v1","detail":"Necesito un ejemplo del filtro de estado."}}`. Respuesta `{"received":true}`.

## Comentarios del agente

`submit_feedback_v1` permite que una integración explique qué le faltó o qué resultado no esperaba. La organización ve el comentario en la ficha de la credencial que lo mandó. Plataforma recibe cantidades por tipo y herramienta. El plazo de conservación se configura en Privacidad y retención.

## Primer despliegue

Dejá `integrations` apagado en el primer despliegue que incorpora el actor de integración. Habilitalo después de desplegar una versión que ya conviva con esos lectores en todas las copias, incluida la imagen disponible para la vuelta atrás. [ADR 0060](../decisions/0060-dos-versiones-conviven.md)

Las invitaciones hechas por una credencial se presentan al destinatario a nombre de la organización. La auditoría conserva qué integración invitó. La migración se niega a borrar ese dato al volver al esquema anterior.

## Carpetas

| Carpeta | Responsabilidad |
|---|---|
| `src/ArquitecturaBaseMultitenant.Api/Modules/Integrations` | Contrato HTTP, autenticación, transporte y catálogo MCP |
| `src/ArquitecturaBaseMultitenant.Application/Modules/Integrations` | Gestión de credenciales, autorización, comentarios y avisos |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Integrations` | Persistencia, políticas RLS, trabajo diario y métricas |
| `src/ArquitecturaBaseMultitenant.Domain/Integrations` | Credenciales, asignaciones, vencimiento y comentarios |
| `src/modules/integrations` del front | Listado, editores, secreto de un solo uso y comentarios |

## Lo verifica

- `IntegrationCredentialManagementTests`, `IntegrationCredentialIsolationTests` e `IntegrationRolePermissionTests` comprueban administración, rotación, aislamiento, permisos y escrituras.
- `IntegrationCredentialExpiryJobTests`, `IntegrationFeedbackTests` y `McpIpAdmissionTests` comprueban avisos entre réplicas, retención y cuotas.
- `CapabilityCoverageTests` cruza las escrituras HTTP de Empresa con las del MCP. `McpDocumentationTests` cruza el catálogo público con los nombres documentados acá.
