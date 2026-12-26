# E26 · Carpetas de formularios y catálogos (spec)

**Estado:** en curso · Código listo el 2026-12-26, según el [plan](plan.md); falta la verificación de la etapa. Diseño aprobado por el usuario el 16/12/2026 y cinco decisiones de producto del 25/12. Alcance funcional de [KAN-785](https://ezequielellena0003.atlassian.net/browse/KAN-785), decisiones 231 y 265. Lo que hace hoy está en la [ficha](../../../../features/formularios-carpetas.md).

## Qué leer ✓

1. [E26 y decisiones 231 y 265](../../hoja-de-ruta.md#e26--carpetas-de-formularios-y-catálogos-ab-cm1-a-cm6), [orden de entrega](../../../plan-de-desarrollo.md#orden-aprobado-del-traspaso-22) y [Formularios](../../../../features/formularios.md).
2. [Aislamiento](../../../../rules/multitenancy.md), [permisos](../../../../rules/permisos.md), [módulos](../../../../rules/modulos-habilitados.md), [concurrencia](../../../../rules/concurrencia.md), [idempotencia](../../../../rules/idempotencia.md) y [caché](../../../../rules/cache.md).
3. El código: `FormFolderService`, `FormFolderAssignmentService` y `FormFolderQueryService`; en el front, `src/modules/forms/components/folders/`.

## Qué se construye

Las carpetas ordenan elementos de la organización en dos niveles. Un formulario o catálogo puede estar en varias carpetas. Moverlo, quitarlo o borrar su carpeta conserva el contenido, sus permisos y su alcance por empresa. Solo aparecen en el menú formularios activos que la persona puede abrir. La administración de carpetas permite verlas vacías. Un catálogo se asigna desde «Carpetas…» y sigue fuera del menú de formularios.

## Pantallas ✓

**Modernización aprobada el 17/12/2026.** En [V4A](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/da83aa32a50bf22b327a7ab51447b72aa57e960f/docs/design/estudio/V4A-Formularios/README.md) usar A01–A07 para navegación, selección y acceso, A08 para el filtro de catálogos y A19 para el destino de la copia. Elegir las versiones de escritorio y M- con su marca. Para las filas cubiertas por [LC4](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/51d7ce703a64bab86880455b778044476a8bbe7a/docs/design/estudio/Formularios-Compactos/README.md) rige la presentación compacta. V4A conserva navegación y estados. Los CM1–CM6 siguen como antecedentes de comportamiento y referencia para estados alternativos. El contrato y los permisos de E26 se mantienen.

Los [12 tableros del Estudio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/5e36c67a9a4e4e16ad16a3df0e1360add869bc8e/docs/design/estudio/E26-CM1/canvas.json) tienen aprobación visual en Genérico, Nexobyte, Tower Travel y Del Sud. Cada ID incluye su par con prefijo `M-`. Son seis pares y 48 combinaciones de tablero y marca. Las revisiones exactas están en el manifiesto. Recorridos de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/5e36c67a9a4e4e16ad16a3df0e1360add869bc8e/docs/design/recorridos/e26-carpetas-escritorio.json) y [teléfono](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/5e36c67a9a4e4e16ad16a3df0e1360add869bc8e/docs/design/recorridos/e26-carpetas-telefono.json), 12 pasos por tamaño.

| Par aprobado | Recorrido y resultado esperado |
| --- | --- |
| `E26-CM1` | Abrir una carpeta entre los módulos y Administración. Mantener orden alfabético, panel, grupo plegable por subcarpeta, selección y migas. En teléfono, «Más» y la hoja de la carpeta. |
| `E26-CM2` | Crear por nombre y emoji, agregar formularios con búsqueda y selección múltiple. Distinguir borradores. Ante conflicto conservar marcas y ofrecer volver a leer. |
| `E26-CM3` | Filtrar Formularios y Catálogos por carpeta o sin carpeta, sin panel adicional. Asignar varias desde fila o editor. Solo quien administra formularios puede crear al asignar. |
| `E26-CM4` | Editar, crear subcarpeta, mover al primer nivel o a otra carpeta y confirmar borrado con recuento. Explicar por qué una carpeta con hijos no puede anidarse. |
| `E26-CM5` | Abrir las respuestas si puede verlas, si no lo que le toca aprobar, la carga o el diseño, en ese orden. Si además carga, ofrecer agregar una respuesta. Ocultar acciones sin permiso. |
| `E26-CM6` | Probar carga, vacío, solo catálogos, subcarpeta vacía, nombre repetido, error, reintento, cuota, conflicto, texto largo, revocación y apagado. |

## Contrato ✓

Acceso empresarial autenticado (`[Access(Access.Business)]`), módulo Formularios habilitado (`[FeatureGate("forms")]`) y organización tomada únicamente del claim `tenant_id` (sin permisos nuevos). Se revalidan permiso efectivo, vigencia de la organización y referencias del mismo ámbito al leer, guardar y entregar. Cuotas con los perfiles cerrados vigentes de lectura y escritura autenticada ([cuotas](../../../../rules/cuotas.md)), sin limitadores por proceso.

> **Ajuste de producto cerrado el 25/12/2026 (IW1-B de ArquitecturaBase):** los íconos de carpeta adoptan el modelo de **emoji único** (`FormIcon`: un solo elemento Unicode de hasta 32 caracteres, por defecto `📁` `U+1F4C1` cuando no se elige otro, válido en carpetas de primer nivel y en subcarpetas), reemplazando la lista fija de doce íconos de los tableros previos. Se cierran además: nombre único por nivel/padre, borrado de raíz con subcarpetas avisando recuentos y conservando formularios y catálogos, acceso completo de destinos de carpetas para `formcatalogs.manage`, y cobertura integral en Asistente y MCP (lectura, escritura y artículos de ayuda/conocimiento).

### Criterios de aceptación (base funcional aprobada)

| Operación | Regla y control |
| --- | --- |
| Consultar menú | Proyección de menú (`GET /folders/menu`) y panel (`GET /folders/{id}/panel`) separadas de los listados administrativos. Probar por separado `formrecords.create`, `formrecords.read`, `formapprovals.decide` y `forms.manage` según CM5. Filtrar por acceso efectivo antes de contar. Quien solo carga entra sin requerir `forms.read` ni recibir el diseño. |
| Filtrar listados | Conservar los permisos de `GET /api/organization/forms`, `/overview`, `/entry`, `/pending` y `GET /api/organization/forms/catalogs`. Paginar y buscar en servidor. Probar más de 20 formularios, selección entre páginas, dos niveles y el máximo de carpetas, sin revelar nombres o cantidades ajenas. |
| Crear, editar, mover, borrar o asignar formularios | Exigir `forms.manage`. Creación idempotente y cambios con revisión. Emoji único (`📁` por defecto) en ambos niveles. Releer bajo bloqueo para impedir ciclos, tercer nivel, edición perdida o referencias cruzadas. |
| Asignar catálogos | Exigir `formcatalogs.manage` sobre catálogos y otorgar acceso a todos los destinos existentes (sin revelar datos de formularios). Asignar no otorga gestión de carpetas. Conservar la eliminación de catálogo de la [decisión 320](../../../traspasos/22/spec.md#diseño-aprobado-del-traspaso-22) como acción independiente. |
| Usar plantilla de biblioteca | Elegir carpeta opcional. La copia de un estándar va a su carpeta del sistema por `systemKey`. Doble toque con la misma `Idempotency-Key` y destino devuelve el mismo borrador (201). La misma clave con otro destino se rechaza por reutilización de clave (`422 Request.IdempotencyKeyReused`, [idempotencia](../../../../rules/idempotencia.md)). |

Recurso ajeno o inaccesible por organización, 404. Permiso insuficiente en el ámbito propio, 403. Frente a revisión obsoleta, 409 con recuperación sin sobrescribir cambios. Validar también navegación directa, cambio a Personal y retiro de acceso durante la operación.

### Rutas nuevas (`BusinessFormFoldersController`, prefijo `/api/organization/forms/folders`)

| Método y ruta | Permiso efectivo | Idempotencia / versión | Qué entra y qué sale |
| --- | --- | --- | --- |
| `GET /menu` | Cualquiera de `forms.manage`, `forms.read`, `formrecords.read`, `formrecords.create` o `formapprovals.decide` (validado en servicio vía `IPermissionService.GetOrganizationPermissionsAsync`, como `HomeController.cs:21`; sin ninguno → `403`). | Lectura | **Solo el riel lateral.** Sale `200 FormFolderMenuResponse`: `{ canManageFolders, folders: FormFolderMenuRootItem[] (maxItems: 500) }`, orden alfabético por `name, id`. Cada ítem: `{ id, name, icon, systemKey, version }`, donde `icon` es el emoji efectivo (`📁` si no tiene uno propio). Con `forms.manage` incluye carpetas raíz vacías; con otros permisos solo raíces con ≥ 1 formulario activo visible en la raíz o sus subcarpetas. |
| `GET /{id:guid}/panel` | Mismos 5 permisos alternativos que `/menu` (sin ninguno → `403`). | Lectura | **Solo el panel de una carpeta raíz.** Sale `200 FormFolderPanelResponse`: `{ id, name, icon, systemKey, version, canManage, catalogCount, forms (maxItems: 100), totalFormCount, hasMoreForms, subfolders (maxItems: 499) }`. Cada subcarpeta incluye su `icon` (emoji efectivo). `catalogCount` es `int` solo con `forms.manage` + `formcatalogs.read` (si no, `null`). Cada formulario (`FormFolderMenuFormItem`): `{ id, name, openTarget, canAddRecord }`, **solo activos publicados** (`ActiveVersionId != null && DeactivatedAtUtc == null`). `openTarget`: `"Records"` (`formrecords.read`) → `"Approvals"` (`formapprovals.decide`, con tareas pendientes según `FormApprovalQueryFilters.Pending`) → `"Entry"` (`formrecords.create`, audiencia `Employees` o `Both`) → `"Design"` (`forms.read`). `canAddRecord`: `formrecords.create` + audiencia permite empleados. Subcarpetas sin formularios visibles se omiten salvo para `forms.manage`. El panel entero trae hasta 2.000 formularios (`MaxPanelForms`): si no entran, cada carpeta trae menos de 100, con su `totalFormCount` exacto y `hasMoreForms` en `true`. Carpeta inexistente, ajena, subcarpeta o sin contenido visible para quien no administra → `404 Forms.Folder.NotFound`. |
| `GET /options` | Cualquiera de los 5 permisos de formularios o `formcatalogs.read` (sin ninguno → `403`). | Lectura paginada (`10/20/50/100`) | **Selector para filtros y asignación.** Query: `page`, `pageSize`, `search`, `scope` (`"forms"` \| `"catalogs"`), `rootsOnly` (`bool?`, solo `forms.manage`), `excludeFolderId` (`Guid?`), `ids` (`Guid[]`, hasta 100: trae solo esas, para nombrar las ya elegidas; una ajena, borrada o que no ve no viene). Sale `200 PagedResult<FormFolderOptionRow>`: `{ id, parentFolderId, parentName, name, icon, systemKey }` (ordenado por raíz y subcarpeta alfabéticamente; los selectores muestran `Padre / Subcarpeta`). **Nunca** expone cantidades ni nombres de formularios. **Visibilidad:** con `forms.manage` o `formcatalogs.manage` devuelve todas las carpetas existentes de la organización; con solo `formcatalogs.read` devuelve solo carpetas con ≥ 1 catálogo; con permisos de formularios sin `forms.manage` devuelve solo carpetas con ≥ 1 formulario de los que muestran sus listados: todos con `forms.read`, los publicados con `formrecords.read`, los de «Cargar» (activos de cualquier audiencia y dados de baja con respuestas propias) con `formrecords.create` y los de «Pendientes» con `formapprovals.decide`. Así toda carpeta que nombra una fila está en el filtro. |
| `GET /{id:guid}` | `forms.manage` | Lectura | Detalle para editar, mover y confirmar borrado. Sale `200 FormFolderDetailResponse`: `{ id, parentFolderId, parentName, name, icon, systemKey, version, subfolderCount, formCount, catalogCount, directFormCount, directCatalogCount, canMove, canDelete }`. `formCount` y `catalogCount` reflejan el total del árbol afectado si se borra (raíz + subcarpetas), excluyendo formularios con borrado lógico, sin revelar nombres de catálogos. |
| `POST /` | `forms.manage` | `[Idempotent]` (`BufferedJson`, `Idempotency-Key`) | Entra `CreateFormFolderHttpRequest`: `{ name, parentFolderId?, icon?, formIds? (maxItems: 200) }`. `icon` es un único emoji opcional en ambos niveles (`null` muestra `📁`). Sale `201 FormFolderCreatedResponse` + `Location`: `{ id, parentFolderId, name, icon, systemKey, version }`. |
| `PUT /{id:guid}` | `forms.manage` | `version` (`uint`) → `200 VersionResponse` | Renombra y/o cambia el emoji (en raíz o subcarpeta; si `icon` es `null` conserva el actual, o `📁` al restablecer). Entra `UpdateFormFolderHttpRequest`: `{ name, icon?, version }`. |
| `PUT /{id:guid}/parent` | `forms.manage` | `version` (`uint`) → `200 VersionResponse` | Mueve a primer nivel (`parentFolderId: null`) o adentro de una carpeta raíz (`parentFolderId: Guid`), conservando su emoji (o aplicando `icon` si se envía). Entra `MoveFormFolderHttpRequest`: `{ parentFolderId?, icon?, version }`. |
| `DELETE /{id:guid}?version=` | `forms.manage` | `version` (`uint` query) | Borrado físico de la carpeta (y de sus subcarpetas si es raíz, previo aviso con recuentos) y eliminación de sus vínculos; conserva todos los formularios y catálogos. Con un aviso viejo responde `409 General.ConcurrencyConflict`, porque la versión de una raíz avanza también con lo que cambia adentro. Sale `204`. |
| `GET /{id:guid}/forms` | `forms.manage` | Lectura paginada (`10/20/50/100`) | Formularios asignables para «Agregar formularios» (`search`, `page`, `pageSize`). Incluye publicados activos y borradores (excluye borrados lógicos). Sale `200 PagedResult<FormFolderFormOptionRow>`: `{ id, name, status, assigned }`. La `version` se toma de `GET /{id}` (o `menu`/`panel`). |
| `PUT /{id:guid}/forms` | `forms.manage` | `version` (`uint`) → `200 VersionResponse` | Asignación/desasignación incremental desde la carpeta (soporta selección multipágina en catálogos grandes). Entra `UpdateFormFolderFormsHttpRequest`: `{ version, addFormIds (maxItems: 200), removeFormIds (maxItems: 200) }`. La `version` que devuelve sirve para el pedido siguiente; sin cambios es la misma. Ante `409`, el front conserva las marcas locales y ofrece «Volver a leer». |

### Rutas de asignación por elemento (en controladores existentes)

| Método y ruta | Permiso efectivo | Concurrencia | Qué entra y qué sale |
| --- | --- | --- | --- |
| `GET /api/organization/forms/{id:guid}/folders` | `forms.manage` | Lectura | Sale `200 FormAssignedFoldersResponse`: `{ revision, folderIds (maxItems: 500), version }`. `version` es el mismo conjunto como número, el que piden las acciones del Asistente y MCP. `revision` es el token determinístico SHA-256 base64url del conjunto ordenado de `folderIds` actuales (evita falsos 409 contra el editor de borrador, regla T7 de `FormLifecycleWriter.cs:16`). |
| `PUT /api/organization/forms/{id:guid}/folders` | `forms.manage` | `revision` (`string`) | Entra `UpdateAssignedFoldersHttpRequest`: `{ revision, folderIds (maxItems: 500) }`. Valida que el formulario y todas las carpetas existan en la organización. Si `revision` no coincide bajo bloqueo → `409 General.ConcurrencyConflict`. Actualiza vínculos y avanza `ModifiedAtUtc`/`xmin` de las carpetas que cambiaron y de la raíz que las contiene, para detectar conflictos cruzados con `PUT /folders/{id}/forms` y con quien iba a borrarlas. Sale `200 FormAssignedFoldersResponse` con la nueva `revision`. |
| `GET /api/organization/forms/catalogs/{id:guid}/folders` | `formcatalogs.manage` | Lectura | Sale `200 FormAssignedFoldersResponse`: `{ revision, folderIds (maxItems: 500), version }`. |
| `PUT /api/organization/forms/catalogs/{id:guid}/folders` | `formcatalogs.manage` | `revision` (`string`) | Entra `UpdateAssignedFoldersHttpRequest`: `{ revision, folderIds (maxItems: 500) }`. Valida existencia del catálogo (bajo bloqueo compatible con decisión 320) y de todas las carpetas de la organización; no requiere ni expone permisos de formularios. Sale `200 FormAssignedFoldersResponse`. |

### Extensiones aditivas en rutas existentes

- **Listados de Formularios** (los cuatro endpoints usados por `FormsPage.tsx:645-654`):
  - `GET /api/organization/forms` (`FormListHttpQuery.cs:11`, `forms.read`), `GET /api/organization/forms/overview` (`formrecords.read`), `GET /api/organization/forms/entry` (`BusinessFormEntryController.cs:32`, `formrecords.create`) y `GET /api/organization/forms/pending` (`BusinessFormApprovalsController.cs:25`, `formapprovals.decide`): aceptan `folderId?: Guid` y `withoutFolder?: bool` (enviar ambos → `400 Forms.Folder.InvalidFilter`). Un `folderId` inexistente o ajeno devuelve página vacía (`totalCount = 0`), como `categoryId` en `FormTemplateReader.cs:26`, sin revelar existencia ajena. Filtrar por una carpeta raíz incluye sus subcarpetas (como `folderTree.ts:15` de ArquitecturaBase).
  - Sus filas (`FormSummaryResponse`, `FormOverviewResponse`, `FormEntryListItemResponse`, `PendingFormApprovalResponse`) suman campos aditivos: `folders: FormFolderBadge[]` (`maxItems: 3`, cada uno `{ id, name, icon, parentName? }`) y `folderCount: int`.
- **Listado de Catálogos:** `GET /api/organization/forms/catalogs` (`FormCatalogListHttpQuery.cs:11`, `formcatalogs.read`) acepta `folderId?: Guid` (si es raíz incluye sus subcarpetas) y `withoutFolder?: bool`; `FormCatalogRow` suma `folders: FormFolderBadge[]` (`maxItems: 3`) y `folderCount: int`.
- **Biblioteca (`BusinessFormTemplatesController.cs:68-88`, `forms.manage`):**
  - `GET /api/organization/forms/templates/{id}/use-proposal`: `FormTemplateUseProposalResponse` suma `systemFolder: FormTemplateSystemFolderResponse?` (`{ systemKey, folderId?, name, icon }`).
  - `POST /api/organization/forms/templates/{id}/use`: `UseFormTemplateHttpRequest` (`FormLibraryHttpContracts.cs:23`) suma `folderId?: Guid`. Conserva `[Idempotent(Mode = IdempotencyMode.DurableReference)]` (`FormTemplateUseIdempotencyContributor.cs:15`): repetir la misma `Idempotency-Key` con el mismo `folderId` reenvía `201` con el mismo borrador; repetirla con otro `folderId` responde `422 Request.IdempotencyKeyReused`. Si la plantilla define `systemFolderKey` en `FormTemplateDraft`, el servidor aprovisiona/resuelve la carpeta del sistema por `systemKey` en la misma transacción; si llega otro `folderId`, responde `409 Forms.Folder.SystemDestinationRequired`, y si el nombre de esa carpeta lo tiene otra del sistema, `409 Forms.Folder.NameTaken` (`folderId`). La clave admite minúsculas, números, punto y guion (`FormFolder.IsValidSystemKey`) y se comprueba al guardar y al publicar la plantilla.
- **Documento con una plantilla parecida:** `POST /api/organization/forms/documents/{id}/form-drafts`: `CreateFormDocumentDraftHttpRequest` suma `folderId?: Guid`, el destino de la copia cuando lleva `templateId`, con las mismas reglas y los mismos errores de carpeta que `/templates/{id}/use`.

### Catálogo de errores, validación de emoji y topes del contrato

- **Topes publicados (`FormFolderLimits` + `FormsContractContributor.Bounds`):** `MaxFoldersPerOrganization = 500`, `MaxDepth = 2`, `FormsTextLimits.FolderName = 80`, `FormsTextLimits.FolderSystemKey = 64`, `FormIcon.MaxLength = 32`, `MaxMenuFormsPerFolder = 100`, `MaxPanelForms = 2.000`, `MaxOptionIds = 100`, `MaxSubfoldersPerRoot = 499`, `MaxBatchFormIds = 200`, `MaxRowFolderBadges = 3`.
- **Regla de emoji (`FormIcon`, desde `ArquitecturaBase.Domain.Modules.BusinessForms.FormIcon`):** un único elemento de texto (`StringInfo.GetNextTextElementLength(icon) == icon.Length`), longitud ≤ 32, almacenable, que empiece por pictograma Unicode (`OtherSymbol >= 0x2190`), keycap (`\u20E3` sobre dígito/`#`/`*`) o símbolo con selector emoji (`\uFE0F`), también ©️, ®️, ™️ e ℹ️. ◽ y ◾ valen sin el selector. Sin valor se proyecta `📁` (`\U0001F4C1`).
- **Códigos propios (`FormFolderErrors`, `Area.Entidad.Motivo`, todos en `FormsTexts.resx` y `.en.resx` y en OpenAPI):**
  - `400 Forms.Folder.IconInvalid` (`icon`), `400 Forms.Folder.InvalidFilter` (`folderId`).
  - `404 Forms.Folder.NotFound`.
  - `409 Forms.Folder.NameTaken` (`name`; `folderId` al copiar una plantilla), `409 Forms.Folder.LimitReached`, `409 Forms.Folder.MaxDepthExceeded` (`parentFolderId`), `409 Forms.Folder.HasSubfolders`, `409 Forms.Folder.CannotMoveIntoSelf` (`parentFolderId`), `409 Forms.Folder.SystemProtected`, `409 Forms.Folder.SystemDestinationRequired` (`folderId`).
  - Más los estándar del núcleo: `400 Validation.Failed`, `400 Request.IdempotencyKeyRequired`, `401 Http.Unauthorized`, `403 Http.Forbidden`, `403 Legal.AcceptanceRequired`, `404 Http.NotFound`, `404 Forms.Definition.NotFound`, `404 Forms.Catalog.NotFound`, `409 General.ConcurrencyConflict` (`version` / `revision`), `409 Request.InProgress`, `422 Request.IdempotencyKeyReused`, `429 RateLimit.Exceeded`, `500 General.Unexpected`.

### Matriz por operación, Asistente, MCP, conocimiento contextual y auditoría

Cobertura integral conforme a [nuevo-desarrollo](../../../../guides/nuevo-desarrollo.md#matriz-por-operación), la Regla del Asistente Contextual, [ADR 0068](../../../../decisions/0068-acciones-del-asistente.md), [ADR 0074](../../../../decisions/0074-ia-integral-reportes-y-mcp.md) y `CapabilityCoverageTests.cs:11-38` (cero excepciones nuevas en `httpOnlyRoutes` / `McpWriteCoverage.tsv`). El Asistente y una IA conectada por MCP contestan sobre las carpetas, encuentran lo que falta ordenar y hacen cada operación con los permisos vigentes:

| Operación / capacidad | HTTP (permiso) | Asistente (chat / voz) | WhatsApp | Reportes semánticos | MCP | Auditoría |
| --- | --- | --- | --- | --- | --- | --- |
| Menú y panel (UI) | `GET /folders/menu`, `/{id}/panel` (5 permisos alternativos) | Lectura `org_form_folder_menu` (proyección filtrada para responder dónde abrir un formulario) | No: en la app | No | Sí (`org_form_folder_menu_v1`, filtrada por permisos de la credencial) | No |
| Listar, buscar y detallar carpetas | `GET /folders/options`, `GET /folders/{id}` (permisos de formularios o catálogos) | Sí: `org_form_folders` y `org_form_folder` + filtro `folderId`/`withoutFolder` y carpetas en `org_forms` y `org_form_catalogs` (para hallar elementos sin carpeta y sugerir organización) | No: en la app | No (metadato acotado ≤ 500, no registro operativo) | Sí (`org_form_folders_v1`, `org_form_folder_v1`, filtros en `org_forms_v1` y `org_form_catalogs_v1`) | No |
| Comprensión, ayuda y sugerencias | Artículos embebidos (`IHelpArticleReader`) | Sí: artículos `forms/folders.es.md` y `.en.md` en `Articles/index.json` (`help_article`), explicando propósito, 2 niveles, emojis, permisos, borrado seguro y cómo sugerir estructuras | No: en la app | No | Sí: `org_help_v1` y MCP Resources (`resources/list` y `resources/read`), filtrados por permisos y módulos activos | No |
| Crear carpeta o subcarpeta | `POST /folders` (`forms.manage`) | Sí (`formfolders.create@1`, con confirmación) | No: en la app | No | Sí (`FormFolderMcpWriter`, `formfolders_create_v1`) | `AuditTrailInterceptor` (`IAuditable` en `FormFolder`) |
| Editar nombre o emoji | `PUT /folders/{id}` (`forms.manage`) | Sí (`formfolders.edit@1`, con confirmación) | No: en la app | No | Sí (`FormFolderMcpWriter`, `formfolders_edit_v1`) | `AuditTrailInterceptor` (`IAuditable`) |
| Mover carpeta | `PUT /folders/{id}/parent` (`forms.manage`) | Sí (`formfolders.move@1`, con confirmación) | No: en la app | No | Sí (`FormFolderMcpWriter`, `formfolders_move_v1`) | `AuditTrailInterceptor` (`IAuditable`) |
| Borrar carpeta (avisando recuentos) | `DELETE /folders/{id}` (`forms.manage`) | Sí (`formfolders.remove@1`, con confirmación y recuentos exactos) | No: en la app | No | Sí (`FormFolderMcpWriter`, `formfolders_remove_v1`) | `AuditTrailInterceptor` (`IAuditable`): una entrada por cada carpeta borrada |
| Asignar formularios desde carpeta | `PUT /folders/{id}/forms` (`forms.manage`) | Sí (`formfolders.forms.assign@1`, con confirmación) | No: en la app | No | Sí (`FormFolderMcpWriter`, `formfolders_forms_assign_v1`) | `IAuditLog.Record` en `FormFolder` (IDs y recuentos, sin datos personales) |
| Asignar carpetas a un formulario | `PUT /forms/{id}/folders` (`forms.manage`) | Sí (`forms.folders.assign@1`, con confirmación) | No: en la app | No | Sí (`FormFolderMcpWriter`, `forms_folders_assign_v1`) | `IAuditLog.Record` en `FormDefinition` (IDs y recuentos) |
| Asignar carpetas a un catálogo | `PUT /catalogs/{id}/folders` (`formcatalogs.manage`) | Sí (`formcatalogs.folders.assign@1`, con confirmación) | No: en la app | No | Sí (`FormFolderMcpWriter`, `formcatalogs_folders_assign_v1`) | `IAuditLog.Record` en `FormCatalog` (IDs y recuentos, separado de uso histórico 320) |
| Usar plantilla con carpeta | `POST /templates/{id}/use` (`forms.manage` + `formcatalogs.manage` si trae catálogos) | Exclusión de canal ya vigente en `CapabilityCoverageTests.cs:90` | No: en la app | No | Excluido (mantiene `FormWorkflowRoutes`) | Auditoría existente de copia + `IAuditLog.Record` en `FormDefinition` con su carpeta |

**Por WhatsApp, ninguna.** Quien escribe como cliente no tiene cuenta. A un empleado vinculado, el canal le ofrece una lista cerrada, consultar y preparar formularios y catálogos (`AssistantAuthoringTools`), y rechaza cualquier otra herramienta aunque tenga el permiso. Es igual para todos los módulos: las acciones esperan a que el canal tenga lugar ([ADR 0068](../../../../decisions/0068-acciones-del-asistente.md), punto 11), y las carpetas entran con lo que ya declaran. El rechazo lo prueba `AssistantAccessPolicyTests`.

## Datos ✓

### Ubicación H01, clasificación y retención

- **Ubicación H01 ([inventario](../../../almacenamiento/10-almacenamiento-hibrido/inventario.md)):** `operativa` (esquema `tenant`, junto con `FormDefinitions` y `FormCatalogs`, sin claves foráneas entre bases).
- **Datos personales:** ninguno (`empresa`; solo marcas de auditoría `CreatedByUserId`/`ModifiedByUserId`/`AssignedByUserId`, igual que `FormCatalogs`).
- **Retención (`TableRetention.txt`):** las 3 tablas se registran como `se conserva | organización de formularios y catálogos de la organización; se borra con la organización o la carpeta`.
- **Retiro del módulo:** registrar tablas, índices, políticas, artículos de ayuda y entradas en [quitar-formularios.md](../../../../guides/quitar-formularios.md).

### Esquema (`tenant`, todas `ITenantOwned` con `EnableTenantRls` y `GRANT SELECT, INSERT, UPDATE, DELETE TO mt_app`)

1. **`tenant."FormFolders"`** (`FormFolder : Entity, ITenantOwned, IAuditable, IVersioned`; **sin `ISoftDeletable`**):
   - Columnas: `TenantId uuid NOT NULL`, `Id uuid NOT NULL`, `ParentFolderId uuid NULL`, `IsRoot boolean NOT NULL`, `ParentIsRoot boolean NULL`, `Name varchar(80) NOT NULL`, `NameNormalized varchar(80) NOT NULL`, `Icon varchar(32) NULL` (emoji único opcional; `null` proyecta `📁`), `SystemKey varchar(64) NULL`, columnas de `IAuditable` y `xmin` (`IVersioned`).
   - Restricciones de integridad (garantizan 2 niveles y ausencia de ciclos en PostgreSQL sin triggers):
     - `PK_FormFolders (TenantId, Id)` y alterna `AK_FormFolders_TenantId_Id_IsRoot UNIQUE (TenantId, Id, IsRoot)`.
     - `CK_FormFolders_IsRoot`: `"IsRoot" = ("ParentFolderId" IS NULL)`.
     - `CK_FormFolders_ParentIsRoot`: `("ParentFolderId" IS NULL AND "ParentIsRoot" IS NULL) OR ("ParentFolderId" IS NOT NULL AND "ParentIsRoot" = true)`.
     - `CK_FormFolders_NoSelfParent`: `"ParentFolderId" IS DISTINCT FROM "Id"`.
     - `FK_FormFolders_Parent`: `(TenantId, ParentFolderId, ParentIsRoot) REFERENCES tenant."FormFolders" (TenantId, Id, IsRoot) ON DELETE RESTRICT` (impide 3.er nivel, ciclos y anidar una carpeta que tiene subcarpetas).
   - Índices:
     - `UX_FormFolders_TenantId_SystemKey`: `UNIQUE (TenantId, SystemKey) WHERE "SystemKey" IS NOT NULL`.
     - `UX_FormFolders_TenantId_Parent_Name`: `UNIQUE (TenantId, ParentFolderId, NameNormalized) NULLS NOT DISTINCT` (nombre único por nivel/padre, confirmado).
     - `IX_FormFolders_TenantId_Parent_Name_Id`: `(TenantId, ParentFolderId, Name, Id)` (orden alfabético del menú y paginación estable).
     - `IX_FormFolders_Search_Name`: GIN trigram sobre `public.f_unaccent(lower("Name"))` (`gin_trgm_ops`) para búsqueda en `/options`.
2. **`tenant."FormFolderForms"`** (`FormFolderForm : ITenantOwned`, sin `Entity`, como `FormSuggestionTarget.cs:6`):
   - Columnas: `TenantId uuid NOT NULL`, `FolderId uuid NOT NULL`, `FormId uuid NOT NULL`, `AssignedAtUtc timestamptz NOT NULL`, `AssignedByUserId uuid NOT NULL`.
   - `PK_FormFolderForms (TenantId, FolderId, FormId)`.
   - FKs compuestas del mismo ámbito: `(TenantId, FolderId) -> tenant."FormFolders" (TenantId, Id) ON DELETE CASCADE` y `(TenantId, FormId) -> tenant."FormDefinitions" (TenantId, Id) ON DELETE CASCADE`.
   - Índice inverso: `IX_FormFolderForms_TenantId_FormId_FolderId (TenantId, FormId, FolderId)` (filtro de listados y `GET /forms/{id}/folders`).
3. **`tenant."FormFolderCatalogs"`** (`FormFolderCatalog : ITenantOwned`, mismo patrón):
   - Columnas: `TenantId uuid NOT NULL`, `FolderId uuid NOT NULL`, `CatalogId uuid NOT NULL`, `AssignedAtUtc timestamptz NOT NULL`, `AssignedByUserId uuid NOT NULL`.
   - `PK_FormFolderCatalogs (TenantId, FolderId, CatalogId)`.
   - FKs compuestas del mismo ámbito: `(TenantId, FolderId) -> tenant."FormFolders" (TenantId, Id) ON DELETE CASCADE` y `(TenantId, CatalogId) -> tenant."FormCatalogs" (TenantId, Id) ON DELETE CASCADE`.
   - Índice inverso: `IX_FormFolderCatalogs_TenantId_CatalogId_FolderId (TenantId, CatalogId, FolderId)`.
   - **Sin triggers de decisión 320:** no inserta en `FormCatalogUses` ni `FormCatalogHistoryKeys` y no altera ninguno de los 19 triggers ni las 3 funciones verificadas por `tenant.catalog_capture_writers()` (`20261222231257_FormCatalogContinuity.cs:22-45`).
4. **Estándares en biblioteca (`FormTemplateDraft`):** se agrega propiedad opcional `SystemFolderKey` (`string?`, máx. 64) al paquete JSON de `FormTemplateDraft` (`FormTemplatePackage.cs`), sin alterar columnas de `platform."FormTemplates"`. La versión anterior ignora propiedades desconocidas (ADR 0060).

### Migración aditiva y convivencia de dos versiones ([migracion](../../../../guides/migracion.md), ADR 0060)

- Una única migración puramente aditiva (`FormFolders`), iniciada con `SET LOCAL lock_timeout = '5s';`. Crea las 3 tablas nuevas, sus claves, restricciones, índices, políticas RLS (`EnableTenantRls`) y grants a `mt_app`. No altera ninguna tabla existente ni sus índices o triggers.
- **Convivencia:** la versión vieja desconoce las tablas nuevas; sus borrados físicos de catálogos (320) limpian vínculos automáticamente por `ON DELETE CASCADE`, y sus borrados lógicos de formularios quedan excluidos de las consultas de la versión nueva por el filtro global `SoftDelete` sobre `FormDefinitions`. En `FormLifecycleWriter.DeleteAsync`, la versión nueva además elimina explícitamente los vínculos en `FormFolderForms` del formulario borrado.
- **`Down`:** toma `LOCK TABLE` en las 3 tablas nuevas, verifica sin `FORCE RLS` que no haya filas y aborta si existen datos; si están vacías, elimina las 3 tablas en orden (`FormFolderCatalogs`, `FormFolderForms`, `FormFolders`).

### Borrado de carpetas, concurrencia, coordinación con decisión 320, avisos en vivo y caché

- **Qué pasa al borrar una carpeta:** se borran físicamente la carpeta y (si es raíz) sus subcarpetas, junto con todos sus vínculos en `FormFolderForms` y `FormFolderCatalogs`, dentro de una única transacción (`IUnitOfWork.ExecuteInTransactionAsync`), previo aviso con recuentos exactos. **Todos los formularios y catálogos se conservan intactos** (con sus permisos, alcance por empresa, versiones, respuestas e historial 320). Los vínculos los borra la base por `ON DELETE CASCADE`, sin leerlos: con miles, borrarlos de a uno tendría frenada a la organización. Por `FK_FormFolders_Parent ON DELETE RESTRICT`, salen primero las subcarpetas y después la raíz. La versión de una raíz avanza cuando se crea, se mueve o se borra una subcarpeta y cuando cambian los formularios o catálogos de una, así quien confirma con un aviso viejo recibe `409` y vuelve a leer los recuentos. Asignar sin cambios no la avanza ni deja auditoría. Las carpetas con `SystemKey != null` bloquean borrado y movimiento (`409 Forms.Folder.SystemProtected`) y permiten renombrar o cambiar emoji conservando su clave.
- **Orden estricto de bloqueos (acíclico en todo el módulo, cumple `RowLockOrderTests`):**
  1. `FormPersonDataRepository.DefinitionsLockKey(tenantId)` (si la operación ya lo exige, p. ej. `FormCatalogRepository.LockForDeletionAsync`).
  2. `FormDefinitionRepository.LockStateAsync(formId)` (`FOR UPDATE`) en `FormLifecycleWriter.DeleteAsync` y `PUT /forms/{id}/folders`: dos personas que eligen carpetas distintas para un formulario sin carpetas no tienen otra fila en común. `FormFolderRepository.LockExistingFormIdsAsync(formIds)` (`ORDER BY "DefinitionId" FOR SHARE`) en `PUT /folders/{id}/forms` y en el alta con `formIds`, que lo esperan sin esperarse entre ellos.
  3. `FormCatalogRepository.LockAsync(catalogIds)` (`"forms-catalog"` ordenado por `Guid`) + `FOR KEY SHARE` en `FormCatalogs` (en `PUT /catalogs/{id}/folders`) o `LockForDeletionAsync` (`FOR UPDATE` en `FormCatalogDeletionService.DeleteAsync`).
  4. `FormFolderRepository.LockOrganizationAsync()` (advisory `"forms-folders-org"` por organización — serializa tope de 500, altas, ediciones, movimientos, borrado de subárbol y aprovisionamiento de carpeta del sistema sin frenar a otras organizaciones). Las asignaciones y los borrados de formularios y catálogos lo toman compartido adentro del nivel 5: no se esperan entre ellos y el árbol no les cambia en el medio.
  5. `FormFolderRepository.LockFoldersAsync(folderIds)` (`SELECT ... FROM tenant."FormFolders" WHERE "TenantId" = ... AND "Id" = ANY(...) ORDER BY "Id" FOR UPDATE`): las carpetas pedidas y la raíz que contiene a cada una, en una sola ida.
- **Coordinación con decisión 320 (`FormCatalogDeletionService.cs:28-49`):**
  - Pertenencia a carpeta ≠ evidencia histórica de uso (`FormCatalogUses` / `FormCatalogHistoryKeys`).
  - `PUT /catalogs/{id}/folders` bloquea el catálogo primero (nivel 3) y luego las carpetas destino ordenadas por `Id` (nivel 5).
  - `FormCatalogDeletionService.DeleteAsync` mantiene intacto su chequeo de uso histórico (nivel 1 + 3); una vez confirmado sin uso, bloquea las carpetas vinculadas ordenadas por `Id` (nivel 5) y avanza su versión, borra explícitamente las filas de `FormFolderCatalogs` (con `ON DELETE CASCADE` como resguardo) y elimina el catálogo en la misma transacción.
  - Pruebas obligatorias. En `FormFolderAssignmentTests`: asignación y borrado concurrentes en ambos órdenes (sin huérfanos). En `FormCatalogDeletionTests`: catálogo con uso real asignado a carpeta sigue rechazando borrado y conserva vínculos, y verificación de continuidad de los 19 triggers de `FormCatalogContinuity`.
- **Actualización del menú (SSE, sin sondeo periódico):**
  - Emitir `LiveNoticeKind.Forms` (sin nombres ni datos privados en el evento) al crear, editar, mover o borrar carpetas, al modificar asignaciones de formularios, y al publicar, reactivar, dar de baja o borrar un formulario.
  - Ampliar `FormsLiveNoticeGuard.cs:28` para entregar `LiveNoticeKind.Forms` a miembros con cualquiera de `forms.read`, `formrecords.read`, `formrecords.create` o `formapprovals.decide`. En el front (`liveNotices.ts:44`), el tópico `"forms"` invalida `["forms", "folders"]` junto con `["forms", "definitions"]`.
- **Política de caché (decisión técnica explícita):** **sin caché Redis en E26.** El menú depende de `FormDefinitions` y `FormDefinitionStates` (tablas ya escritas por la versión anterior: agregar una nueva etiqueta en `CacheTags.Changed` y leerla en el mismo despliegue violaría [cache.md](../../../../rules/cache.md) y ADR 0060, además de acoplar `Infrastructure/Caching` al módulo removible `Forms`). La lectura directa en PostgreSQL queda acotada a ≤ 500 raíces y 1–2 consultas indexadas por pedido, complementada por TanStack Query + SSE.

## Pasos ✓

Contrato, back y front están hechos. Cada tarea, con sus archivos y sus pruebas, está en el [plan](plan.md).

## Acciones del asistente ✓

Siete acciones y las lecturas de la [matriz](#matriz-por-operación-asistente-mcp-conocimiento-contextual-y-auditoría), con la visibilidad y los permisos de la pantalla. Se ofrecen en el Asistente cuando el modelo está calificado.

## Qué verificar al arrancar ✓

Al verificar la etapa, revisar enlaces, permisos vigentes, biblioteca, carpetas del sistema, límites y los tableros exactos del Estudio.

## Decisiones tomadas

Rigen 231 y 265. Los seis pares son parte de la única E26.

## Fuera de esta etapa

La selección por inicial de la decisión 191 y los procesos de ARCA conservan sus propias entregas. Soporte es independiente de Carpetas.

## Cómo se cierra ✓

Aplicar los dos hitos vigentes. Probar contrato, aislamiento entre dos organizaciones y empresas, versiones simultáneas, apagado y retiro del módulo. Verificar en la galería los seis pares en cuatro marcas, 1440 y 390, con controles a 768 y 320, ambos idiomas y recorrido real. Actualizar ficha funcional y manual con la implementación.

## Requisitos previos

Ninguno pendiente. Tiene que estar disponible antes de las integraciones de la decisión 76 y de la etapa 2 de ARCA.
