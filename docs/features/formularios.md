# Formularios

**Revisado:** 2026-12-13

Módulo quitable `Forms`: una organización arma catálogos de opciones y formularios, los publica en la app o por WhatsApp, recibe respuestas numeradas y les aplica reglas, aprobaciones y comprobantes. Lo usan quien diseña, quien responde y quien revisa; Plataforma administra la biblioteca de plantillas. Para quien usa el producto: [el manual](../manual/formularios/index.mdx).

Se habla con WhatsApp y con el Asistente solo por puertos del núcleo: el núcleo nunca referencia `*.Modules.Forms` ([modulos](../rules/modulos.md), [modulos-habilitados](../rules/modulos-habilitados.md)). Las decisiones técnicas que el código cita como `(C4)` o `(T7)` están en la [ADR 0082](../decisions/0082-decisiones-tecnicas-de-formularios.md); quitar el módulo, en [quitar-formularios](../guides/quitar-formularios.md).

## Rutas y permisos

- Todas las rutas de organización van bajo `/api/organization/forms`, con `[Access(Access.Business)]`, `[FeatureGate("forms")]` y `[HasPermission]`. Con la funcionalidad `forms` apagada responden 404 y los datos se conservan ([ADR 0069](../decisions/0069-modulos-y-suscripciones.md)). Un recurso ajeno responde 404, igual que uno inexistente.
- Los permisos viven en `Permissions.Forms` y sus inclusiones en `Permissions.Includes`: `forms.manage` y `forms.publish` incluyen `forms.read`; `formrecords.export` y `formrecords.correct` incluyen `formrecords.read`; `formcatalogs.manage` incluye `formcatalogs.read`. El Dueño los recibe por migraciones de rol de sistema. Plataforma usa `platform.formtemplates.manage` (`PlatformPermissions.Forms`).

| Controller | Ruta base | Permiso de la clase o de cada ruta |
|---|---|---|
| `BusinessFormCatalogsController` | `catalogs` | `formcatalogs.read` / `formcatalogs.manage`; `used-by` pide `forms.read` |
| `BusinessFormsController` | `/` (lista, borrador, publicación, ciclo de vida) | `forms.read`, `forms.manage`, `forms.publish`; `overview` pide `formrecords.read` |
| `BusinessFormRecordsController` | `{id}/records`, `{id}/dashboard-settings` | `formrecords.read`; `export` pide `formrecords.export` |
| `BusinessFormEntryController` | `entry`, `{id}/entry`, `{id}/records` (POST), `{id}/own-records` | `formrecords.create` |
| `BusinessFormCorrectionsController` | `{id}/records/{recordId}/correction`, `corrections`, `void` | `formrecords.correct` |
| `BusinessFormRulesController` | `{id}/rules`, `{id}/pdf-design`, reintentos de ejecuciones | `formrules.manage`; `rules/proposals` suma `[FeatureGate("assistant")]` |
| `BusinessFormApprovalsController` | `pending`, `{id}/approvals`, `{id}/records/{recordId}/decision` | `formapprovals.decide` |
| `BusinessFormSuggestionsController` | `{id}/suggestions` | `formsuggestions.manage` |
| `BusinessFormPersonDataController` | `person-data` | `formpersondata.manage`; `values` suma `users.read`; `members/{memberId}` y `{id}/options`, `users.manage`; `options`, `forms.manage` |
| `BusinessFormSettingsController` | `settings` | `forms.read` / `forms.manage` |
| `BusinessFormTemplatesController` | `templates`, `template-categories` | `forms.manage` |
| `BusinessFormMissingTopicsController` | `missing` | `forms.manage`, con `forms` y `assistant` prendidas |
| `BusinessFormDocumentsController` | `documents` | `formrecords.read`; `form-proposal` y `form-drafts` suman `forms.manage` y `assistant` |
| `BusinessFormAuthoringController` | `assistant-proposals`, `catalogs/assistant-proposals`, `{id}/reading/*` | `forms.manage` / `formcatalogs.manage`; `reading/examples` suma `formrecords.read` |
| `PlatformFormSettingsController` | `/api/platform/forms/settings` | `platform.settings.manage` |
| `PlatformFormTemplatesController` | `/api/platform/forms/templates`, `template-categories` | `platform.formtemplates.manage` |

## Catálogos

- **Tres orígenes** (`FormCatalogSource`): a mano (código, texto, detalle y, si es tipado, un valor canónico, C6); de los miembros (`MembersCatalogSource`, leído con `IMemberDirectoryReader`); y de los contactos de Clientes (`IStructuredContactSource`).
- Los orígenes dinámicos filtran con condiciones unidas con «y» (`FormConditionOperators`) y se leen con el plazo corto de consulta y una fila más que el tope (`exceedsLimit`). Si cambia la `Version` de la fuente, el catálogo queda «No se puede usar» (`SourceOutdated`); los otros motivos de `FormCatalogUnusableReason` (sin opciones activas, canal no disponible, rol o empresa que ya no existen) se calculan al leer.
- Los topes son constantes de `FormCatalogLimits` y `SpreadsheetScanner`.
- **Guardar** es un solo `PUT` con la versión y solo lo que cambió (C3); sin cambios toca solo la fila del catálogo (409 común), sin auditar opciones. Dar de baja y reactivar usan el mismo `PUT`.
- Una opción que algo usa no se borra: `Forms.Catalog.ItemInUse`, con sus motivos en `uses` (`options`, `records`, `forms`, `people`, `calculations`). Un catálogo fuente de campos activos no se da de baja (`Forms.Catalog.SourceInUse`).
- **Importar y exportar** (C7–C11): pegar agrega y un archivo reemplaza; aplicar relee el mismo archivo (`sha256`) con la misma versión, y muchas bajas o errores piden confirmación (`Forms.CatalogImport.ConfirmationRequired`). Cada persona trabaja de a un archivo (`IFormWorkLease`, `Busy`), con topes por organización y de la instalación (`Forms:CatalogFiles`, `TooManyAtOnce`).
- **Vista previa y ejemplos:** `POST previews` arma las opciones sin escribir. Las listas de ejemplo (`sample-members`, `sample-contacts`) y la muestra del detalle aplican `FormCatalogFiltersPolicy`:

| Origen | Sin el permiso | Qué llega |
|---|---|---|
| Contactos | `whatsapp.customers` (lo decide el canal: `IsRestrictedForCurrentUserAsync`) | lista vacía y `restrictedReason`, sin 403; el cliente de ejemplo con id y sin nombre; elegir otro da `Forms.Catalog.SampleContactNotFound` |
| Miembros, ejemplos | `users.read` | solo los nombres, sin empresas ni roles |
| Miembros, vista previa | `users.read` ni `formcatalogs.manage` | lista vacía y `restrictedReason` (`FormCatalogSourceRestrictions`) |

- **Propuestos:** un catálogo que propone el Asistente nace «Por aprobar», con autor, canal y momento; se edita e importa, pero no se usa en formularios. `POST catalogs/{id}/approval` lo activa con la versión y `DELETE catalogs/{id}?version=` descarta solo un pendiente.
- **Lo usan** (`GET catalogs/{id}/used-by`): las referencias (`FormCatalogReferences`, `FormCatalogFieldReferences`) y los contadores los mantienen triggers de PostgreSQL, así también los escribe la versión anterior de la app ([ADR 0060](../decisions/0060-dos-versiones-conviven.md)).

## Campos de un catálogo

- Solo en catálogos a mano. Los topes de activos y guardados son de `FormCatalogField`; quitar uno libera su lugar y conserva sus valores.
- La clave nace del nombre, evita `FormCatalogField.ReservedKeys` y queda fija al guardar. Los campos viajan en el `PUT` del catálogo y `fieldIdentityMap` devuelve el `id` de los nuevos.
- Tipos (`FormCatalogFieldType`): Texto, Número entero, Número con decimales, Fecha, Sí/No y «De un catálogo», que apunta a otro catálogo a mano activo de la organización. Obligatorio y Único se comprueban sobre las opciones activas; un campo nace opcional.
- Cambiar el tipo o las reglas valida todas las opciones bajo el bloqueo del catálogo (`FormCatalogFieldChangePolicy`); un error revierte todo y llega por fila. Convertir a número o fecha usa la cultura del pedido, y lo ambiguo no convierte (C9).
- Los valores van en `FieldValuesJson` (jsonb). En el `PUT`, `items[i].fields` es un delta: ausente conserva y `null` limpia. Un valor «De un catálogo» guarda la identidad de la opción fuente; uno nuevo exige una activa.
- El papel de un campo es Dato o Filtro (`role`); los de Filtro arman los filtros por destinatario ([Datos de las personas](#datos-de-las-personas-y-filtros-por-destinatario)).
- Ordenar por un campo (`sort.column` = su `id`) compara en su tipo, con los vacíos al final. Archivos y exportación suman una columna por campo; exportar y reimportar no da diferencias.
- **En WhatsApp:** `FormCatalogPresentationBuilder` arma título y descripción de cada opción con lugares (`text`, `code`, `value`, `detail`, `field:<id>`); `presentationIssues` avisa lo que no entra, sin frenar el guardado.

## Formularios y publicación

- El borrador lo escribe `FormDraftEditor` con `PUT {id}/draft` y su versión (409 común). El contenido no tiene idioma. El prefijo (`FormPrefixResolver`) queda fijo al publicar la primera versión.
- Trece tipos de pregunta (`FormQuestionType`); los topes de preguntas y títulos están en `FormLimits`. «Elegir una» y «elegir varias» toman opciones propias o de un catálogo; un catálogo que supera el tope de WhatsApp no se publica, y `FormOfferBuilder` aplica el mismo tope al mandar.
- Para quién es (`FormAudience`): Empleados, Clientes o ambos. Dónde se completa: en la app y por WhatsApp, o solo en la app.
- **Publicar:** `POST {id}/publication-checks` dice qué cambia y qué frena; `POST {id}/publications` (`[Idempotent]`, 202) sella la versión con `FormVersionCreator` y encola el mensaje `ExecuteFormPublication` en la cola `formpublications` en el mismo guardado. `FormPublicationRunner` publica un Flow por versión y por cuenta de WhatsApp Business por `IStructuredFormChannel`.
- Hay una sola publicación abierta por formulario (`Forms.Publication.InProgress`). Una versión sale en todas las cuentas o en ninguna.
- Sin un número conectado, un formulario para Empleados (o para ambos) se publica solo en la app, al instante y sin Meta, con el aviso `NoConnectedNumber` (`FormVersion.PublishedWithoutNumber`); uno solo para Clientes frena con `ChannelUnavailable`.
- El circuito de la publicación (`FormPublicationState`, `FormPublicationWork`):

| Estado | Cómo llega y cómo sale |
|---|---|
| `Accepted` | publicar crea la publicación y su trabajo; una versión solo para la app pasa directo a `Published` |
| `Preparing` | el runner la reclama y llama al canal fuera de toda UoW; el canal reserva cada paso antes de llamar a Meta y, si se cortó, verifica en vez de repetir |
| `Publishing` | Meta la está revisando: se vuelve a consultar |
| `Unconfirmed` | Meta no aclaró: se vuelve a consultar; «Descartar esta publicación» la cierra `Failed` sin llamar a Meta (si no, `NotDiscardable`) |
| `NeedsReview` | la verificación no puede decidir; no se consulta sola. «Salió» la publica y «No salió» la cierra `Failed` (si no, `NotResolvable`) |
| `ActivationPending` → `Published` | en la misma UoW se activa la versión en `FormDefinitionStates` |
| `Failed` | un rechazo de Meta, con sus `issues` |

- Las consultas esperan de `FormPublicationWork.InitialRetryDelay` al doble hasta `MaxRetryDelay` y nunca repiten un POST. Descartar y resolver no llevan `version`: los protege el estado.
- `FormPublicationSafetyNetParticipant` reencola las publicaciones listas desde la red de seguridad ([trabajos-de-fondo](../rules/trabajos-de-fondo.md)); una falla avisa en la campana (`FormPublicationNotificationSource`).

## Respuestas

- **Entrada:** por WhatsApp (`IStructuredRecordSink`, `FormRecordSink`) o por la web (`POST {id}/records`); las dos validan contra la versión sellada y numeran con la misma secuencia (`VIS-000123`).
- La captura es idempotente por `SourceKey` (`whatsapp:<sesión>`, `web:<cuenta>:<clave>`, `document:<id>`): repetir devuelve el mismo número, y otro contenido da `Forms.Record.ReplayConflict`.
- El chat, la bandeja y «Mensajes» de WhatsApp muestran una tarjeta de la respuesta por `IStructuredRecordSource` (`FormRecordSource`); sin `formrecords.read`, solo el número.
- **Planilla:** una columna por pregunta y por dato sellado, de todas las versiones publicadas. Los filtros son privados y viajan en el cuerpo ([paginado-y-busqueda](../rules/paginado-y-busqueda.md)); la dirección compartible lleva solo orden, versiones, columnas y la respuesta abierta.
- Un solo armador, `FormRecordQueryFilters`, filtra y ordena la planilla, los conteos, la navegación, el Excel y el tablero. `notAsked` es «la pregunta no existía en esa versión» y `notShown`, «quedó oculta».
- **Detalle:** la respuesta con la definición de su versión, quién la mandó y, con el permiso de su bandeja, la conversación (`IStructuredRecordOriginSource`).
- **Excel** (`FormRecordExportService`, `FormRecordSheetBuilder`): filtros y orden de la planilla, una fila por respuesta o por ítem (`rowsPer`), con los topes de `FormLimits` (`Forms.RecordExport.TooMany`, `TooManyRows`), la barrera de la persona y un plazo (`Forms:RecordExports:Budget`); sale con `StoredFileResults`. Sin respuesta va en blanco, «—» si no existía y «No se mostró» si quedó oculta.
- **Tablero:** respuestas por día, semana o mes en la zona de quien mira; cada persona guarda sus ajustes (`FormDashboardSettings`).
- Quien solo tiene `formrecords.read` encuentra los formularios publicados en `GET overview`, con su cantidad y la última respuesta.

## Datos de las personas y filtros por destinatario

- Un dato de las personas es de texto o de un catálogo a mano activo, con una clave que no cambia; el tope por organización da `Forms.PersonData.TooMany`, también al reactivar.
- Un dato que filtra una pregunta del borrador o de la versión activa no cambia de tipo ni de fuente ni se da de baja (`Forms.PersonData.InUse`, que nombra las preguntas solo a quien tiene `forms.read`).
- Cambiar tipo o fuente de un dato con valores pide confirmar cuántas personas los pierden (`ValueRemovalNotConfirmed`, con `count`). `FormPersonDataEditor` bloquea las definiciones, el dato y su catálogo fuente antes de leer.
- Los valores van en una fila por persona (`FormPersonDataValues`, jsonb) que `FormPersonDataValueEditor` carga por delta. Guardar sin cambios no escribe ni audita. Son datos de la organización y del miembro, nunca de la cuenta.
- Cuando termina una membresía, `FormsMembershipEndParticipant` borra su fila ([organizaciones](organizaciones.md)).
- **Filtros por destinatario:** un campo de papel Filtro limita las opciones de una pregunta con un valor fijo o con el dato de quien la recibe (`recipientFilters`, `FormRecipientFilterPolicy`).
- Al mandar, `FormOfferBuilder` arma la oferta en SQL con los datos del miembro real. Un filtro que dejó de funcionar frena el envío (`Forms.Offer.RecipientDataMissing`, `FilterUnavailable`, `NotForCustomers`); nunca se saltea ni manda la lista entera.
- Al publicar avisan `MaxOptionsPerRecipient`, `NoOptionsForRecipients` y `PeopleWithoutData`. «Como si lo recibiera» (`POST catalogs/{id}/offer-previews`) y `offer-maximums` cuentan con los filtros sin guardar, sin escribir ni bloquear.
- La persona de ejemplo cuenta solo para quien ya ve los datos de las personas (`FormCatalogFiltersPolicy.CanReadPersonDataAsync`); los demás ven la vista oficial.

## Ciclo de vida y copiar

- `GET {id}/lifecycle` (`forms.read`) da lo que muestran los diálogos: envíos abiertos, respuestas y retiro de los Flows.
- **Dar de baja** (`POST {id}/deactivation`, `forms.publish`, sin `version`): `FormLifecycleWriter` escribe solo la fila de estado bajo su bloqueo y lo audita. Conserva la versión activa, la planilla y la numeración; un envío abierto se responde hasta vencer. Con una publicación abierta da `Forms.Publication.InProgress`.
- Qué se ofrece y se manda lo decide un solo filtro, `FormAvailabilityPolicy`, con su par en SQL `FormAvailabilityQueryFilters`: toda lectura que ofrezca formularios usa ese par.
- **Reactivar** es publicar: sella una versión nueva aunque el borrador no cambie, y la baja se limpia en la UoW que activa la versión. `publication-checks` dice si reactiva (`reactivates`) y `publications` lo confirma (`reactivate`); si no coincide, 409.
- **Borrar** (`DELETE {id}?version=`, `forms.manage`) es lógico (`ISoftDeletable`) y el prefijo queda reservado. No se puede con respuestas (`Forms.Definition.HasRecords`), con envíos abiertos (`HasOpenSends`) ni con una publicación abierta. Lo borrado no cuenta en «Lo usan»; lo dado de baja sí.
- **Copiar** (`GET {id}/copy-proposal`, `POST {id}/copies`, `[Idempotent]`): `FormDefinitionCopyCreator` propone el nombre con «(copia)» y el primer prefijo libre, y crea un borrador con las identidades, catálogos, presentación, filtros y sugerencias del original, sin versiones, publicaciones ni respuestas.
- El retiro de los Flows lo hace WhatsApp: Forms le dice qué versiones ya no se usan (`IStructuredFormSource.FilterRetiredAsync`) y `FormRetirementBuilder` le pregunta el estado (`IStructuredFormChannel.GetRetirementAsync`), siempre fuera de toda transacción ([WhatsApp](whatsapp.md)).

## Archivos de una respuesta

- Las preguntas Foto y Documento guardan cada archivo en la pieza común (`StoredFiles`, [archivos](../rules/archivos.md), [ADR 0075](../decisions/0075-archivos-en-el-nucleo.md)); la respuesta guarda solo el vínculo en `FormRecordFiles`. Los usos son `forms:record` (adjuntos), `forms:pdf` (comprobante) y `forms:document` (documento recibido).
- Los topes por respuesta están en `StructuredRecordFileLimits` y los tipos admitidos en `StructuredAnswerRules`. El tope por archivo lo fija la organización dentro del máximo de Plataforma (`FormFileLimits`), rige el menor, y publicar lo sella en la versión.
- Las rutas `records/{recordId}/files/{fileId}/content` y `thumbnail` piden `formrecords.read` (o el alcance propio en `own-records`) y responden 404 si falta el vínculo dentro del formulario.
- La planilla y el detalle agrupan los adjuntos por pregunta, sin filtrar ni ordenar por ellos. La captura por WhatsApp baja los medios antes de guardar ([WhatsApp](whatsapp.md)).
- **Configuración:** `GET`/`PUT settings` (organización) y `/api/platform/forms/settings`, con versión. Los límites que Plataforma puede acotar los declara `FormsModuleLimitContributor`.

## Condiciones, cálculos e ítems

- «Mostrar si» combina condiciones sobre preguntas anteriores, unidas con «y»; una pregunta oculta cuenta como sin respuesta, no guarda valor y no es obligatoria. Los topes están en `FormDraftLogic`.
- Hay un bloque de ítems por formulario, sin anidar, con mínimo y máximo; no admite Foto, Documento ni «elegir varias», y sus preguntas cuentan en el tope del formulario.
- Una fórmula usa las cuatro operaciones, paréntesis, números, preguntas, campos de catálogo y la suma de un bloque. Una división por cero, un dato que falta o un desborde la dejan sin respuesta sin frenar la carga; el resultado se guarda, con su moneda si es un monto.
- El borrador conserva las referencias incompletas y la publicación dice dónde corregirlas.
- Al capturar, el servidor evalúa la visibilidad y descarta los valores ocultos antes de validar, conserva el orden de los ítems y calcula en decimal ([numeros-y-moneda](../rules/numeros-y-moneda.md)).
- `FormRecordRowValues` guarda los valores de cada ítem por posición, con `FORCE RLS`. Las condiciones de un filtro sobre un bloque se cumplen en un mismo ítem.

## Carga web y respuestas propias

- `GET entry` lista lo que la persona puede cargar y `GET {id}/entry` trae la versión publicada; las opciones de catálogo se buscan paginadas y filtradas antes de paginar.
- Si se publica otra versión mientras se carga, la persona adopta la nueva con los valores compatibles. Repetir tras un corte conserva la clave de idempotencia.
- La barrera `forms-entry` (`FormsEntryUploadSlotAttribute`) limita el cuerpo con adjuntos. Los errores de la carga son `Forms.Entry.*` (`FormEntryErrors`).
- Un formulario solo para Clientes no se carga en la web: se responde por WhatsApp.
- **Respuestas propias:** las rutas `own-records` muestran solo las de la persona, también las que llegaron por WhatsApp con su identidad; el alcance propio protege detalle, navegación, archivos, PDF e historial. Las de un formulario dado de baja siguen disponibles.
- **Ubicación:** se toma a pedido, con latitud, longitud y precisión redondeadas (`StructuredRecordLocation`); no entra en bloques, condiciones ni fórmulas. Por WhatsApp se pide antes del Flow ([WhatsApp](whatsapp.md)).

## Reglas, aprobaciones y comprobantes

- Las reglas se guardan por revisión, aparte del diseño, y se aplican sin volver a publicar; una respuesta conserva la revisión con la que se creó. Los topes son de `FormRuleSet` y `FormPdfDesignPolicy`.
- Las ejecuciones se guardan con la respuesta y las toma el turno de la organización (mensaje `ExecuteFormAction` en la cola `forms`, [ADR 0080](../decisions/0080-turno-por-organizacion-en-las-colas.md)); `FormActionSafetyNetParticipant` rescata turnos perdidos. Lo incierto se reconsulta y una acción trabada avisa.
- Un rol sin personas que puedan decidir deja la acción `RoleWithoutMembers`, por resolver y con reintento; quien dejó el rol queda `NoLongerInRole` sin frenar a los demás.
- Citar respuestas, adjuntar el PDF o tomar de la respuesta el correo de destino requiere además `formrecords.read`.
- **Aprobación** de un nivel: una sola tarea abierta por respuesta (índice único); decidir a la vez da 409. La tarea sella «Puede decidir quien cargó» y «Exigir motivo al rechazar», y decidir valida versión, permiso y rol en la misma transacción que registra quién decidió. «Por aprobar» sale de `FormApprovalQueueService`.
- **PDF:** el diseño tiene su propia revisión (`pdf-design`); cada copia es fija, por idioma, con su vínculo privado (`forms:pdf`). Los correos usan la cola de salida, y los avisos por WhatsApp van por `IStructuredRecordActionChannel` ([WhatsApp](whatsapp.md)).

## Corregir y anular

- Corregir crea una revisión con el mismo número (el índice único filtra `SupersededAtUtc IS NULL`) y vuelve a aplicar las reglas sobre los valores guardados; nunca sobre una reemplazada o anulada.
- Con `formrecords.correct` se corrige o anula cualquier respuesta. Las rutas propias (`own-records/.../corrections` y `void`) se limitan al autor con `formrecords.create` y a estados que admiten cambio; el autor no corrige una aprobada. `FormRecordMutationGuard` aplica esas reglas.
- Anular cierra la aprobación pendiente. La planilla y el Excel muestran las vigentes por defecto.
- «Actividad» (`records/{recordId}/workflow` y `history`) conserva la aprobación y el PDF de la revisión anterior, y pagina los reintentos con fecha y autor. «Mis respuestas» muestra la decisión sin identificar a quien decidió.
- La pregunta «Correo» guarda una dirección canónica para validar, filtrar y usar en un aviso ([emails](../rules/emails.md)).

## Biblioteca de plantillas

- En la organización, `templates` lista las plantillas publicadas y `templates/{id}/use` crea un borrador y reserva su prefijo en una transacción (`[Idempotent]`). Si la plantilla trae catálogos, pide además `formcatalogs.manage` (`Forms.Template.CatalogPermissionRequired`).
- La copia conserva las identidades de preguntas, opciones y campos, así las reglas, el PDF y las fórmulas apuntan a lo mismo; los catálogos se crean siempre nuevos y el diseño del PDF entra como revisión 1.
- Cada organización cuenta una sola vez en el uso de una plantilla, aunque borre la copia (`FormTemplateUsages`, con `ON CONFLICT`).
- Las reglas sugeridas no se copian: se leen de la versión de la plantilla mientras el formulario no tenga reglas, y se aplican cuando una persona las revisa y guarda.
- En Plataforma, las escrituras piden confirmar la identidad y registran el motivo. Publicar valida el paquete y el perfil de WhatsApp sin llamar a Meta; las versiones publicadas quedan selladas. Retirar impide copias nuevas y conserva las existentes. Los topes están en `FormTemplateLimits`; republicar sin cambios da `Forms.Template.NothingToPublish` y una categoría en uso no se borra.

## Sugerencias y formularios que faltan

- Cada formulario guarda por revisión qué formularios sugerir después de una respuesta, en modo `Assistant` o `Always`, con los datos que se prellenan; el tope es `FormSuggestionLimits.PerForm`. La copia de un formulario las lleva.
- El destino tiene que seguir disponible, y la cadena evita volver a un formulario que ya apareció en ella. La planilla y el detalle muestran el origen y lo que la persona corrigió al completar.
- «Cuándo lo ofrece el asistente» (`offerWhen`) se edita en el diseño y no pide volver a publicar.
- «Armar desde un texto» (`rules/proposals`) prepara una regla que la persona revisa y guarda por el contrato habitual de reglas.
- «Formularios que faltan» agrupa por tema lo que se quiso registrar sin un formulario (`ConversationTopic`: `Unreviewed`, `Open` al revisarlo o `Dismissed`; uno descartado vuelve si llega una pregunta nueva), con control de concurrencia. Los alimenta el asistente de WhatsApp por `IStructuredMissingFormSink` ([Asistente](asistente.md)).

## Documentos recibidos

- Un documento (foto, PDF, Word o Excel) llega por WhatsApp por `IStructuredDocumentSink`; la bandeja `documents` lo lista con filtros en el cuerpo y abre el original privado (`forms:document`).
- Estados: `Received`, `Proposed`, `Unclassified`, `Confirmed`, `AutoLoaded` y `Discarded`. Cuando la lectura no sale, la fila dice el motivo (`FormDocumentUnreadReason`).
- La lectura se configura en el borrador del formulario y publicar la sella; la hacen los mensajes `ReadFormDocument` y `ExtractFormDocument` en la cola `forms` ([ADR 0056](../decisions/0056-lectura-de-documentos-con-ia.md)).
- Revisar, pasar al formulario, descartar y volver a abrir comprueban el permiso de la bandeja de origen (`Forms.Document.InboxForbidden`) y la versión (`AlreadyResolved`).
- Pasar al formulario guarda la respuesta a nombre de quien mandó el documento (`document:<id>`), enlaza el original, registra quién lo revisó y dispara las reglas; un posible repetido pide confirmación.
- «Cargar solo si es seguro» (`FormAutoLoadPolicy`, mensaje `AutoLoadFormDocument`) carga solo si reconoce el documento, pasa las validaciones, no es repetido y las últimas cargas confirmadas fueron precisas; nunca por la seguridad que declara el modelo.
- «Armar formulario con la IA» (`form-proposal`, `form-drafts`) propone un borrador o una plantilla parecida; la persona crea, revisa y publica ([ADR 0057](../decisions/0057-la-ia-propone-y-una-persona-crea.md)).
- Los límites de la bandeja los fija la organización dentro del máximo de Plataforma (`FormDocumentLimits`); las lecturas por día son de costo y van en `appsettings` (`Forms:DocumentReadsPerPersonPerDay`, `DocumentReadsPerOrganizationPerDay`). `FormDocumentRetentionJob` aplica los plazos de vencimiento y de retención.

## Asistente, reportes y MCP

- Las acciones del Asistente las declaran las fuentes `Form*ActionSource` del módulo (catálogos, propuestas de catálogo, datos de las personas, ciclo de vida, configuración, anular respuestas y documentos); la persona confirma en la pantalla o el diálogo habitual ([ADR 0068](../decisions/0068-acciones-del-asistente.md)).
- Datasets ([Reportes](reportes.md)): `form_catalogs` (`FormCatalogDatasetSource`, `formcatalogs.read`) y las respuestas (`FormSubmissionDatasetSource`). Las preguntas de archivo llevan solo cantidad y si se respondieron.
- MCP expone esas acciones y datasets por el catálogo común ([MCP](mcp.md)).

## Puertos con el núcleo y retiro

- Los puertos neutrales (`IStructured*`) tienen su versión apagada (`Disabled*`) para cuando falta Formularios, WhatsApp o el Asistente.
- `IStructuredFormDocumentSource`, `IStructuredNoticeDeliveryGuard` e `IStructuredActionSettlementObserver` no tienen versión apagada: sus consumidores los resuelven como opcionales (una lista vacía o un servicio que puede faltar).
- La baja de una cuenta la atienden `FormsAccountDeletionParticipant` y `FormDocumentAccountDeletionParticipant`: retiran documentos y avisos que copiaron sus datos y conservan las respuestas. `FormsPersonalDataPurgeTests` dice quién purga cada tabla.
- Los mensajes durables del módulo los declara `FormsQueuedMessageContributor` ([ADR 0076](../decisions/0076-mensajeria-y-trabajos-programados.md)): la publicación sola en `formpublications`; acciones y documentos en `forms`.

## Carpetas

| Carpeta | Responsabilidad |
|---|---|
| `src/ArquitecturaBaseMultitenant.Domain/Forms` | catálogos, formularios y versiones, respuestas, reglas, documentos, plantillas, topes y errores |
| `src/ArquitecturaBaseMultitenant.Application/Modules/Forms` | servicios, helpers, fuentes de acciones, validadores, modelos y textos (`FormsTexts`) |
| `src/ArquitecturaBaseMultitenant.Application/Interfaces/Integrations/StructuredData` | puertos neutrales con WhatsApp y el Asistente |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Forms` | modelo EF, repositorios, lectores, la planilla, datasets y trabajos |
| `src/ArquitecturaBaseMultitenant.Infrastructure/StructuredData` | versiones apagadas de los puertos |
| `src/ArquitecturaBaseMultitenant.Api/Modules/Forms` | controllers, contratos HTTP, barreras de archivos y el aporte al contrato |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Forms` | reglas puras |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/Forms` | políticas, armadores y fuentes de acciones |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Forms` | HTTP, aislamiento, concurrencia, volumen y migraciones |
| `tests/ArquitecturaBaseMultitenant.ArchitectureTests/Modules/Forms` | forma del módulo, contrato y purga |

El front vive en `ArquitecturaBaseMutitenantFront/src/modules/forms`.

## Lo verifica

- Domain: `FormCatalogTests`, `FormCatalogFieldTests`, `FormDefinitionStateTests`, `FormDraftLogicTests`, `FormFormulaTests` y `FormApprovalDocumentTests` frenan las reglas puras; `PermissionInclusionsTests`, las inclusiones de `Permissions.Forms`.
- Application: `FormCatalogFiltersPolicyTests` (qué ve cada permiso), `FormCatalogImportPolicyTests`, `FormRecipientFilterPolicyTests`, `FormLogicPolicyTests`, `FormRecordSheetBuilderTests` y `FormSuggestionPolicyTests`.
- API: `FormCatalogConcurrencyTests`, `FormPersonDataTests` y `FormLifecycleTests` (cada bloqueo con dos actores); `FormPublicationsTests` (el circuito de la publicación); `FormRecordsTests` y `FormRecordExportTests`; `FormRuleManagementTests`, `FormActionExecutionTests` y `FormRecordVoidTests`; `FormTemplateUseTests`; `FormDocumentRecordTests` y `FormDocumentAutoLoadTests`.
- Aislamiento y volumen: `FormCatalogIsolationTests`, `FormRecordIsolationTests` (también archivos y alcance propio), `RouteIsolationMatrixTests`, `FormCatalogVolumeTests` y `FormRecordsVolumeTests` (con `EXPLAIN`).
- Datos personales y retiro: `FormsMembershipEndTests`, `FormsAccountDeletionTests`, `FormsModuleOffKeepsDataTests` (apagar no borra), `FormsPersonalDataPurgeTests` (cada tabla tiene quién la purga), `ModuleIsolationTests` (Forms no referencia WhatsApp) y `ModuleRemovalGuideTests` (la guía de retiro nombra lo que usa el módulo).
- Contrato: `FormsContractExamplesTests` graba `docs/contracts/examples/forms.json`, `FormsContractExamplesCoverageTests` exige un ejemplo por ruta y `AssistantActionContractTests` cubre las acciones del Asistente; en el front, `contracts:check` valida esos ejemplos contra `openapi.json`.
