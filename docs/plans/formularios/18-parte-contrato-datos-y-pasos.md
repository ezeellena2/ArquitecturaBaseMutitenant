# E18 · Fotos y documentos: contrato, datos y pasos (spec, parte)

**Estado:** cerrado · código listo el 2026-12-10 · parte de la [spec de la E18](18-fotos-y-documentos.md), que dice qué leer y cómo se cierra.

## Contrato

**La [0075](../../decisions/0075-archivos-en-el-nucleo.md) no cambia este contrato:** rutas, cuerpos y errores siguen iguales; por dentro delegan en la pieza de archivos del núcleo.

**Formularios,** en `/api/organization/forms`, con `[Access(Access.Business)]` y `[FeatureGate("forms")]`:

| Ruta | Permiso | Pide | Devuelve |
| --- | --- | --- | --- |
| `GET /{id}/records/{recordId}/files/{fileId}/thumbnail` | `formrecords.read` | — | 200 JPEG, en línea |
| `GET /{id}/records/{recordId}/files/{fileId}/content` | `formrecords.read` | — | 200 el original: en línea si es foto; si no, adjunto |
| `GET /settings` | `forms.read` (286) | — | 200 `{maxFileMiB, platformMaxFileMiB, version}`: `maxFileMiB` guardado y `platformMaxFileMiB` del `ModuleLimitResolver` (0069); sin fila, valores por defecto con `version` 0 |
| `PUT /settings` | `forms.manage` | `{maxFileMiB, version}` | 200 `VersionResponse`; el primero crea la fila; 409 con otra versión |

**Configuración de Formularios de Plataforma** (270 y 311), en `/api/platform/forms/settings`, con `[Access(Access.Platform)]`, `platform.settings.manage` e `[InstalledModuleRoute(FormsApiModule.ManagementRoute, InstalledModuleRouteCategory.PlatformManagement)]` (sin feature gate): `GET` y `PUT` con `{maxFileMiB, version}` y 409. Bajar el máximo no toca lo guardado por cada organización: en cada uso vale el menor de los dos.

**Rutas que cambian:**

| Ruta | Qué suma |
| --- | --- |
| `GET /{id}` y `PUT /{id}/draft` | `questions[]`: tipos `Photo` y `Document`, con `photoSource?` (`CameraOrGallery` o `CameraOnly`), `minFiles?` y `maxFiles?`; `GET /{id}` suma `maxFileMiB`, el tope efectivo para la (i) (270) |
| `POST /{id}/publication-checks` y `POST /{id}/publications` | `Forms.Draft.TooManyFiles` y 503 `Forms.Publication.FilesUnavailable`; `ResponseTooLarge` (E14) mide contra 64 KiB si hay una pregunta de archivo |
| `GET /{id}/records/columns` | columnas `Photo` y `Document` con `sortable: false` (264) |
| `POST …/records/search` y el detalle | `{kind: "files", files[{id, fieldId, name, kind, mediaType, size, hasThumbnail}]}` en orden: primera miniatura y cantidad en la planilla, y cada archivo en su control en la respuesta (266) |
| `POST …/records/search` | `answered`, `unanswered` y `notAsked` sobre preguntas de archivo, sin faceta en la planilla (143) |
| `POST …/records/export` | celda `2: frente-local.jpg; gondola.jpg` |
| `GET /{id}/lifecycle` [E17] | `hasFiles?` (`null` sin `formrecords.read`, igual que `recordCount`) |

`GET /api/me` suma la capacidad `form-files` por `IModuleCapabilityContributor` en el acceso de empresa: `available` si hay almacenamiento y `forms` está encendida; `canConfigure` y `canReadUsage` en falso.

**Chat,** en `WhatsAppConversationsControllerBase` para `customers`, `internal` y Plataforma, con el permiso de cada bandeja y sin la feature de formularios:

| Ruta | Pide | Devuelve |
| --- | --- | --- |
| `POST conversations/{id}/attachments` | multipart: archivo y `text?` (hasta 1024), con la barrera común de `Api/Uploads/` (`KAN-460`), `[Idempotent(Mode = IdempotencyMode.DurableReference)]` e `[IdempotencyDurable]` con el adaptador del núcleo y su contribuidor `whatsapp:chat-file` ([0077](../../decisions/0077-patrones-transversales-pre-e18.md), `KAN-457`) | 202 `{messageId}` |
| `GET conversations/{id}/files/{fileId}/thumbnail` | — | 200 JPEG, en línea |
| `GET conversations/{id}/files/{fileId}/content` | — | 200 el original (foto, audio y video en línea, audio/video con rangos; documento como adjunto) |

| Bandeja | Subida | Miniatura | Original |
| --- | --- | --- | --- |
| Clientes | `POST /api/organization/whatsapp/customers/conversations/{id}/attachments` | `GET /api/organization/whatsapp/customers/conversations/{id}/files/{fileId}/thumbnail` | `GET /api/organization/whatsapp/customers/conversations/{id}/files/{fileId}/content` |
| Internos | `POST /api/organization/whatsapp/internal/conversations/{id}/attachments` | `GET /api/organization/whatsapp/internal/conversations/{id}/files/{fileId}/thumbnail` | `GET /api/organization/whatsapp/internal/conversations/{id}/files/{fileId}/content` |
| Plataforma | `POST /api/platform/whatsapp/conversations/{id}/attachments` | `GET /api/platform/whatsapp/conversations/{id}/files/{fileId}/thumbnail` | `GET /api/platform/whatsapp/conversations/{id}/files/{fileId}/content` |

Los mensajes de la conversación suman `file?{id, name, kind, mediaType, size, state, hasThumbnail}`, con `kind` `Image`, `Audio`, `Video` o `Document`, `size` en bytes, `name` de descarga y `state` `Pending` (también mientras reintenta), `Stored`, `Failed` o `Skipped` («Mandó un documento», sin descarga). La lista de chats nunca trae nombres de archivos y `lastForm` muestra `Receiving` como `Saving`. La tarjeta `form` suma `formId?`, `recordId?`, `files[]`, `fileCount?` (anunciados mientras `Receiving`), `state: Receiving` y, en un rechazo de archivo, `errorCode` y `errorFieldLabel`.

En las bandejas de la organización y de Plataforma, `form.retrying?: boolean` se publica en K1 y se informa desde B5. Vale `true` cuando `Receiving` espera un reintento programado del mensaje entrante; se omite en los demás casos, incluido el acceso Personal. F4 muestra «Reintentando» con ese indicador y recibe las actualizaciones por los avisos SSE. `errorCode` y `errorFieldLabel` se reservan para el rechazo.

K1 agrega `Photo` y `Document` a `WhatsAppFormValueType`. B12 devuelve en `form.values` la identidad `fieldId` y la etiqueta `label` de esas preguntas, con `value: null` y sin datos de catálogo. F4 asocia cada archivo con su etiqueta por `fieldId`. Personal omite esas filas de `form.values`, además de los archivos y su indicador de reintento.

**Puertos:**
- `StructuredQuestionType` suma `Photo` y `Document`; `StructuredFormQuestion`, `PhotoSource`, `MinFiles` y `MaxFiles`; `StructuredFormVersion`, `MaxFileBytes` (B3).
- `StructuredRecordCapture` suma `Files[FieldId, Position, File]` (archivo verificado por `IFileIntake`), y `StructuredRecordCard` suma `DefinitionId` y `Files`.
- Desde `IStructuredRecordSink.CaptureAsync`, Forms confirma los archivos que vincula y descarta los sobrantes fuera de la UoW. Si la confirmación de la base queda incierta, el diario conserva los objetos para reconciliarlos. `TryReplayAsync` recupera la respuesta del mismo recibo antes de volver a descargar: valida contexto, valores y la huella por campo y posición, incluido el tamaño si se conoce.
- `StructuredAnswerRules` suma `FileRejectedCode` y `FileDownloadFailedCode` (como `InvalidResponseCode`, sin referencia a `Domain.Forms`); `IStructuredFormSource` suma `FindSendableByVersionAsync` (B16).
- En `Application/Interfaces/Integrations/Files/`: `IFileStorageStatus` (`bool IsConfigured`); `IFileContentInspector` (`Inspect(stream, declaredKind)` devuelve tipo real y dimensiones de foto; `CreateThumbnailAsync`); `IFileUseContributor` (tipos, tope, miniatura, quién lee, error 404 y entrega); e `IFileIntake` (`I/Files/FileIntake.cs`: `IntakeAsync(use, stream, declared, limit)` verifica y guarda fuera de la UoW, más `ConfirmAsync` y `DiscardAsync` tras el commit).
- `IStoredFileService` (`A/Interfaces/Services/OpenAsync(use, fileId, variant)`) y `StoredFileWriter` (`A/Services/Files/`, agrega y libera dentro de la UoW del dueño). El retorno de `IFileStore.PutAsync` pasa de `StoredFile` a `StoredObject`.

**Errores.** Los de Forms van en `Domain/Forms/` (`FormRecordErrors.cs`, `FormDraftErrors.cs`, `FormPublicationErrors.cs` y `FormSettingsErrors.cs`) con `FormsTexts{,.en}.resx`; los `WhatsApp.*` van en `Domain/WhatsApp/WhatsAppErrors.cs` con `WhatsAppTexts{,.en}.resx`.

| Código | Tipo | Cuándo | es | en |
| --- | --- | --- | --- | --- |
| `Forms.Record.FileNotFound` | NotFound | ajeno, inexistente o falta el archivo guardado | No encontramos el archivo. | We couldn't find the file. |
| `Forms.Draft.TooManyFiles` | Validation (`questions`, `limit: 10`, `length`) | la suma de los máximos pasa de 10 | WhatsApp acepta 10 archivos por respuesta. | WhatsApp accepts 10 files per response. |
| `Forms.Draft.QuestionInvalid` (E14) | Validation | mínimo/máximo de archivos u origen fuera de regla | el de la E14 | — |
| `Forms.Publication.FilesUnavailable` | ServiceUnavailable | pregunta de archivo sin almacenamiento | Falta configurar dónde se guardan los archivos. | File storage isn't set up yet. |
| `Forms.Record.FileRejected` | Validation (`fieldId`) | no coinciden hash, tamaño o tipo | Un archivo no es lo que dice. | A file isn't what it claims to be. |
| `Forms.Record.FileDownloadFailed` | Failure (`fieldId`) | no bajó tras los reintentos | No se pudo bajar un archivo de WhatsApp. | A file couldn't be downloaded from WhatsApp. |
| `Forms.Settings.Invalid` | Validation (`maxFileMiB`) | fuera de 1 y el tope efectivo (0069), o en Plataforma fuera de 1 a 25 (270) | Elegí un tamaño entre 1 y {0} MB. | Choose a size between 1 and {0} MB. |
| `WhatsApp.Flow.TooManyFiles` | Validation | más de 10 archivos o más de 100 MiB en una respuesta | La respuesta trae más de 10 archivos o más de 100 MiB. | The response has more than 10 files or more than 100 MiB. |
| `WhatsApp.Chat.FileNotFound` | NotFound | ajeno, inexistente o falta el archivo guardado | No encontramos el archivo. | We couldn't find the file. |
| `WhatsApp.Chat.FileTooLarge` | Validation (`file`, con `limit`) | pasa el tope de Meta para su tipo | El archivo pasa el tope de WhatsApp para su tipo. | The file is over WhatsApp's limit for its type. |
| `WhatsApp.Chat.FileUnsupported` | Validation (`file`) | tipo no admitido por Meta o distinto de su contenido | WhatsApp no acepta este tipo de archivo. | WhatsApp doesn't accept this file type. |
| `WhatsApp.Chat.UploadBusy` | TooManyRequests (`Retry-After`) | esa persona ya está subiendo un archivo en cualquier copia | Ya estás subiendo un archivo. Esperá a que termine. | You're already uploading a file. Wait for it to finish. |
| `WhatsApp.Chat.UploadQueueFull` | TooManyRequests (`Retry-After`) | la copia o la organización no tienen lugar | Hay muchos archivos subiéndose ahora. Probá de nuevo en un momento. | Many files are being uploaded right now. Try again in a moment. |
| `WhatsApp.Chat.UploadTimedOut` | Validation | el cuerpo no llegó en su plazo | El archivo tardó demasiado en subir. Probá de nuevo. | The file took too long to upload. Try again. |

Al adjuntar valen además `WhatsApp.Conversation.WindowClosed` y los 409 de envío de la E11.

**El lugar de la subida** (`KAN-460`, [0064](../../decisions/0064-reglas-de-toda-la-ia.md) §4): `AssistantUploadSlotAttribute` y `AssistantUploadLimiter` se extraen a una pieza común en `P/Uploads/` sin copia (`DuplicateCodeTests` en 0), sumando la lectura segura de `FormCatalogFileSlotAttribute` (`EnableBuffering()` antes del primer byte, `DeadlineBody` con `ReadFormAsync(CancellationToken.None)` sin abortar la conexión, `MinDataRate` en HTTP/1.1 y traducción de 413), mientras el cupo de IA queda en Asistente. Corre después de sesión y permiso, y antes de idempotencia y `[FromForm]`: toma un lugar por persona entre copias (`IExclusiveSlots`, `whatsapp-chat-upload`) y uno de la copia con cola justa por organización (Plataforma = `Guid.Empty`). Sin lugar no se lee el archivo. Topes técnicos por copia en `WhatsApp:ChatUploads:*` (`ConcurrencyLimit`, `QueueLimit`, `QueuePerOrganization`, `BodyTimeout`), validados al arrancar.

Según la [0060](../../decisions/0060-dos-versiones-conviven.md) y la decisión 123, el worker de E18 sigue
leyendo los envíos anteriores; los campos del archivo son optativos en el payload cifrado. Una versión anterior a E18 no
entiende los adjuntos salientes de esta etapa ni el valor Media de sus confirmaciones. El primer despliegue (E10, después del
bloque) entra con la lectura y la escritura ya presentes. Si se necesitara desplegar o volver a una imagen anterior a E18 con
adjuntos en cola, la variante de payload y el valor de confirmación necesitarían el paso previo de compatibilidad de la 0060.

## Datos

Seis migraciones: `<fecha>_StoredFiles.cs`, `<fecha>_FormSettings.cs`, `<fecha>_FormRecordFiles.cs`, `<fecha>_WhatsAppChatFiles.cs`, `<fecha>_WhatsAppFlowSessionFiles.cs` y `<fecha>_WhatsAppFlowSessionReplacement.cs`. En tablas existentes, índices con `CONCURRENTLY` y FKs/checks con `NOT VALID` (`MigrationSqlTests`). Paquetes nuevos en `Directory.Packages.props` solo para Infrastructure: `SkiaSharp` (y nativos Linux) y `OpenMcdf`. Cada migración anota la excepción de la [0060](../../decisions/0060-dos-versiones-conviven.md) para `Photo`, `Document` y `Receiving` (la E10 va después del bloque, 123).

**StoredFiles** (`ITenantOwned`, `tenant`, `FORCE RLS`) y **PlatformStoredFiles** (`platform`), con `StoredFileBase` y sin auditoría propia ([0075](../../decisions/0075-archivos-en-el-nucleo.md) §1): `Id`, `Use`, `StorageKey`, `ThumbnailKey?`, `FileName` (`bytea`, cifrado con la mecánica de la [0065](../../decisions/0065-contenido-del-chat-cifrado.md) y propósito propio de archivos de la organización o Plataforma), `MediaType`, `ByteLength`, `Sha256` (texto 64), `Width?`, `Height?`, `CreatedAtUtc` y `ReleasedAtUtc?` (con índice parcial en lo liberado). La función `SECURITY DEFINER` `platform.find_organizations_with_released_files` devuelve solo los ids de organizaciones con archivos liberados hace más de 1 h (`KAN-456`).

**Configuración de Formularios** (270): `FormOrganizationSettings` (`ITenantOwned`, `tenant`, `FORCE RLS`, `IAuditable`, `IVersioned`) y `FormPlatformSettings` (`platform`, `IGlobalSecurityAudited` con `PlatformSettingsChanged`, [0050](../../decisions/0050-auditoria-global-de-modulos.md), `IVersioned`), una fila cada una con `MaxFileMiB` (`smallint`, 1 a 25, 25 por defecto), leídas de la base en cada uso. `FormVersions.MaxFileBytes` guarda el tope sellado al publicar (`null` lee 25 MiB).

**FormRecordFiles** (`ITenantOwned`, `tenant`, `FORCE RLS`, sin auditoría):

| Columna | Tipo | Regla |
| --- | --- | --- |
| `TenantId`, `RecordId`, `FieldId`, `Position` | uuid, uuid, uuid, smallint | FK compuesta a `FormRecords`; PK por las cuatro |
| `FileId` | uuid | FK a `StoredFiles`, único |

**WhatsAppChatFiles** (`ITenantOwned`, `tenant`, `FORCE RLS`) y **PlatformWhatsAppChatFiles** (`platform`), con base común:

| Columna | Tipo | Regla |
| --- | --- | --- |
| `Id`, `ChatId`, `MessageId` | uuid | FK al chat y al mensaje; uno por mensaje |
| `FileId` | uuid? | FK a `StoredFiles` (o `PlatformStoredFiles`) cuando se guardó |
| `MetaMediaId` | texto? | id de entrada de Meta, como texto |
| `DeclaredFileName` | bytea? | nombre declarado por Meta, cifrado como el chat mientras no se guardó |
| `State` | texto | `Pending`, `Retrying`, `Stored`, `Failed` o `Skipped` (`Retrying` sale como `Pending` en la API) |
| `CreatedAtUtc` | fecha y hora UTC | hora del mensaje, indexada para que la retención encuentre los adjuntos sin texto ni autor |
| `MediaType`, `Sha256` | texto? | declaraciones del webhook mientras espera la descarga. Se contrastan con los metadatos de Meta y se limpian al cerrar el vínculo. |

La política de adjuntos del chat, aplicada tanto al recibir como al enviar, usa MB decimales: 5.000.000 bytes por foto, 16.000.000 por audio o video y 100.000.000 por documento. La captura de formularios tiene su propio límite.

El envío durable usa `DurableIdempotencyBindings` / `PlatformDurableIdempotencyBindings` (`IDurableIdempotencyWriter`, `KAN-457`) y Wolverine lleva los reintentos de descarga. La migración `WhatsAppChatFiles` crea `messaging.wolverine_queue_whatsapp` con `id`, `body`, `message_type`, `keep_until` y `timestamp`. Crea también `messaging.wolverine_queue_whatsapp_scheduled` con esas columnas y `execution_time`. Las dos reciben `GRANT` DML para `mt_app` y una guarda en `Down`, según `20261208035600_DedicatedQueues.cs`.

**Otras columnas:** `WhatsAppFlowSessions` suma el estado `Receiving`, `ExpectedFileCount?` para mostrar la cantidad anunciada, el índice parcial `(TenantId, BindingId)` sobre `Pending` y `Receiving`, y `ReplacedBySessionId` (B16). `ListExpiredOffersAsync` y `tenant.list_whatsapp_organizations_with_expired_flow_offers` (`WhatsAppFlowSessionCleanupJob`, KAN-456) excluyen `Receiving` y conservan su `ProtectedOffer`. `WhatsAppMessages` sube `ProtectedFlowResponse` a 96 KiB y suma `MediaId`, `MediaMimeType`, `MediaSha256` y `EncryptedFileName` (`ClearText` y `ClearPersonalData` vacían el nombre, y `ListExpiredTextAsync` incluye mensajes que solo tienen nombre de archivo). En un recibo `failed` 131052 sin envío propio (B16), el webhook completa `ChannelId` y `ContactId` sobre `WhatsAppMessages`. `WhatsAppOutboundMessages` suma `OrganizationId?` (nulo en Plataforma) y `FileId?` para que `OutboxDrain` abra `StoredFiles` bajo `FORCE RLS` con `TenantJobRunner`. El diario de `IFileStore` usa una sola categoría y anota el dueño.

La recepción reserva el mensaje y la sesión en una transacción. La descarga de todos los archivos tiene hasta 90 s en total, acotados por el lease del recibo y con tiempo reservado para cerrar. Ante una falla transitoria, el mismo recibo sigue en `Receiving`; se guardan juntos `NextAttemptAtUtc` y el despertador, con las demoras de `WhatsAppFlowReplySchedule` (H11). En el reintento del mismo recibo se busca primero un comprobante ya guardado para poder cerrar la tarjeta aunque Meta esté caído. El estado en espera se proyecta desde el recibo en la consulta de mensajes del chat.

**Liberar y borrar** ([0075](../../decisions/0075-archivos-en-el-nucleo.md) §6): `WhatsAppMessageRetentionJob` vacía los mensajes vencidos (incluidos los que tienen archivo sin texto ni autor) y en esa misma UoW quita el vínculo, libera con `StoredFileWriter` y encola `DeleteStoredFiles` en `work`. Las respuestas no se purgan (23). Las claves de objeto son opacas sin organización.

## Pasos

B15 se implementa después de B2 para cubrir enseguida la escritura MCP de Configuración de Formularios y publicar el contrato que usa F7.

Abreviaturas: `D/`, `A/`, `I/` y `P/` son las capas del back; `F/`, el front; `[E14]`, `[E15]` y `[E17]`, piezas que dejaron esas etapas.

**Back:**

| # | Qué hace | Archivos | Copia de | Test |
| --- | --- | --- | --- | --- |
| B1 | Pieza de archivos: inspección, entidades y `IFileIntake` ([0075](../../decisions/0075-archivos-en-el-nucleo.md) §1–§4) | `A/Interfaces/Integrations/Files/{IFileContentInspector,IFileUseContributor,IFileIntake}.cs`; `I/Files/{FileContentInspector,FileIntake}.cs`; `D/Common/FileSignaturePolicy.cs`; `D/Files/{StoredFileBase,StoredFile,PlatformStoredFile}.cs`; `A/Services/Files/StoredFileWriter.cs`; diario unificado en `LocalFileStore.cs`; `StoredFile` del modelo → `StoredObject`; `<fecha>_StoredFiles.cs` | `AssistantAttachmentPolicy.cs`, `AssistantAttachmentBase.cs`, `AssistantAttachmentService.cs` | cada tipo admitido (incluidos PowerPoint y texto), dañado, cifrado y extensión cambiada; bomba de píxeles rechazada con `SKCodec` sin decodificar; tope OOXML; EXIF en miniatura; falla `OpenMcdf` = dañado; `U+202E`; corte en el tope sin tocar la base; `FileName` cifrado por organización; `StoredFileArchitectureTests` (ninguna entidad fuera de `D/Files/` con `StorageKey`/`ThumbnailKey` salvo la excepción de Asistente, y Application sin SkiaSharp) |
| B2 | Preguntas, configuración y sellado (cuidando el tope de 8 dependencias en `FormDefinitionService`, `FormDraftEditor` y `FormPublicationPolicy`) | `FormQuestionType.cs`, `StructuredFormModels.cs`, `FormDraft.cs`, `FormDraftEditor.cs`, `FormDetailBuilder.cs` (lee `maxFileMiB`), `FormVersionCreator.cs`; `D/Forms/Form{Organization,Platform}Settings.cs`, `FormSettingsService.cs` y sus dos controllers; `FormFilePublicationPolicy.cs` (`*Policy`) llamada desde `FormPublicationPolicy.CheckDraftAsync`; `FormsModuleLimitContributor.cs` (en `Maximums` de `ModuleLimitArchitectureTests`); `<fecha>_FormSettings.cs` | `Assistant{Organization,Platform}Settings.cs`, `AssistantSettingsService.cs`, `WhatsAppModuleLimitContributor.cs` | mínimo/máximo; suma > 10; sin almacenamiento en `publication-checks` y `publications` (503); 409; `Forms.Settings.Invalid`; `SecurityEvent` de Plataforma; bajar máximo en Plataforma sella el menor sin tocar lo guardado ni otra organización; versión sin `MaxFileBytes` lee 25; `FormOrganizationSettings` en `FormsPersonalDataPurgeTests` |
| B3 | El Flow con pantallas (`flow-static-7.3-r10`) | `WhatsAppFlowBuilder.cs`, `WhatsAppFlowLimits.cs`, `WhatsAppFlowReplyVerifier.cs` [E14] | ellos mismos | una pantalla por archivo; IDs solo letras y `_`; catálogo en otra pantalla (`${screen.<primera>.data.<x>}`); verificador acepta r9 y r10; `max-file-size-kb` sellado; 64 KiB con archivos y 16 KiB sin ellos |
| B4 | Cliente de medios de Meta | `A/Modules/WhatsApp/Interfaces/Integrations/IWhatsAppMediaClient.cs`, `I/Modules/WhatsApp/WhatsAppMediaClient.cs` registrado con `ExternalHttpClientExtensions` (`KAN-458`) | `ExternalHttpClientExtensions.cs`, `WhatsAppGraphClient.cs` | hosts permitidos con punto delante del sufijo; solo HTTPS y sin redirecciones; timeout 90 s; id JSON numérico conservado como texto; token de la WABA solo a esos hosts |
| B5 | Captura con archivos en `WhatsAppInboundDrain`: baja y pasa por `IFileIntake` fuera de la UoW en 90 s, con esperas H11 y estado `Receiving` | `WhatsAppFlowFileCapture.cs`, `WhatsAppFlowReplyClaimWriter.cs`, `WhatsAppFlowReplyService.cs`, `WhatsAppFlowSessionRepository.cs` y `tenant.list_whatsapp_organizations_with_expired_flow_offers`, `WhatsAppFormMessageStateBuilder.cs`, `WhatsAppConversationReader.cs`, `<fecha>_WhatsAppFlowSessionFiles.cs` | `AssistantAttachmentService.cs` (subir → UoW → confirmar/descartar), `WhatsAppInboundProcessor.cs` | opcional omitida; hash/tipo inválido; reintentos y rechazo tras 5 fallas y 24 h; sin número ni valores al rechazar; sesión repetida no duplica; > 64 KiB rechazada y visible; oferta intacta y estado visible mientras `Receiving` |
| B6 | Guardar archivos de respuesta en Forms (`forms:record`) en la misma UoW (con helper para no superar 8 dependencias en `FormRecordWriter`) | `D/Forms/FormRecordFile.cs`; `A/Modules/Forms/Services/{FormsFileUseContributor,FormRecordFileWriter}.cs`; `FormRecordWriter.cs` y `FormRecordService.cs`; configuración, migración `<fecha>_FormRecordFiles.cs` y registro en `FormsPersonalDataPurgeTests` | `FormRecordWriter.cs`, `FormsModuleLimitContributor.cs` | todo o nada en una transacción y confirmación post-commit; rollback descarta objetos; reintento con otras claves devuelve el mismo número y descarta excedentes; aislamiento |
| B7 | Ver y descargar unificados (`KAN-451`) | `A/Interfaces/Services/IStoredFileService.cs`, `A/Services/Files/StoredFileService.cs`, `P/Files/StoredFileResults.cs`; rutas en `BusinessFormRecordsController.cs`; migra descargas generadas y elimina `FormFileResults.cs` y `WhatsAppFileResults.cs` | `AssistantAttachmentService.DownloadAsync`, `AssistantFileResults.cs` | permiso antes y después de abrir; falta fila/vínculo/objeto = 404 del uso; `no-store`, `nosniff`, `inline` con `filename*` o adjunto; extensión del tipo verificado; otra organización = 404 |
| B8 | Planilla, condiciones, detalle, Excel y `hasFiles` | `FormRecordColumnsBuilder.cs`, `FormRecordReader.cs`, `FormRecordCondition.cs`, `FormRecordFiltersPolicy.cs`, `FormRecordQueryFilters.cs`, `FormRecordSheetBuilder.cs` [E15], `FormDetailBuilder.BuildLifecycleAsync` [E17] | ellos mismos | `answered` con archivo; `hasFiles` nulo sin `formrecords.read`; cantidad y nombres en Excel; columna no ordenable; una consulta por página sin N+1 |
| B9 | Consumidor `DeleteStoredFiles` en `work` y `StoredFileSafetyNetJob` horario en Hangfire ([0075](../../decisions/0075-archivos-en-el-nucleo.md) §6–§7) | `A/Models/Files/DeleteStoredFiles.cs`; consumidor y `StoredFileSafetyNetJob.cs` en `I/Files/`; función `platform.find_organizations_with_released_files` en `<fecha>_StoredFiles.cs`; registro en `BackgroundCatalogTests` | `AssistantRetentionJob.cs`, `OutboxRetentionRepository.cs`, `TenantJobRunner.cs` | borrado idempotente sin tocar no liberados; a las 24 h confirma claves presentes y borra huérfanos por dueño (incluidas organizaciones suspendidas); a la hora reencola liberados descubriendo con `SECURITY DEFINER` y `TenantJobRunner.RunAsync(tenantIds, ...)` (sin `RunBusinessesAsync`), de a 100 |
| B10 | Archivos entrantes del chat en la cola dedicada `whatsapp` y purga a 90 días (272) | `D/WhatsApp/{WhatsAppChatFileBase,WhatsAppChatFile,PlatformWhatsAppChatFile}.cs`; `WhatsAppInboundMediaWriter.cs` (`*Writer`, manteniendo `WhatsAppOrganizationInboundWriter` ≤ 8 dependencias) y `PlatformWhatsAppInboundWriter.cs` encolando `DownloadChatMedia(TenantId, ChatId, MessageId)` (`requiresKeyRing: true`, sin `runsAsPlatform` ni `allowsSystemRouting`, `DoublingDelays(30 s, 1 h, 24 h)`); listener `whatsapp` en `QueuesRegistration.cs`; `WhatsAppChatFileService.cs`, `WhatsAppChatFileUseContributor.cs`; `WhatsAppMessageRetentionService.cs` y `WhatsAppChatRetentionRepository.cs`; `<fecha>_WhatsAppChatFiles.cs` | consumidor Wolverine de `KAN-398`, `20261208035600_DedicatedQueues.cs`, `WhatsAppChatMessageBase.cs` | cada tipo y `Skipped`; `Retrying` y `Failed` en `GiveUpAsync`; una descarga lenta en `whatsapp` no tapa `work`; organización y Plataforma; retención libera archivo de mensajes vencidos (también sin texto ni autor) y vacía `EncryptedFileName`; módulo apagado o anillo ajeno no procesa; dos copias bajan una sola vez; `BackgroundCatalogTests.WhatsApp` y `MessagingSchemaDriftTests.WhatsApp` |
| B11 | Mandar archivo desde el chat con barrera común `P/Uploads/` (`KAN-460`), idempotencia durable (`KAN-457`) y `OutboxDrain` bajo RLS | `P/Uploads/` (reusada por Asistente); `WhatsAppChatFileDurableContributor.cs` (`whatsapp:chat-file`); `WhatsAppReplyIssuer.IssueFileAsync`, `WhatsAppOutboundMessage.cs` (`OrganizationId?` y `FileId?`), `WhatsAppCloudClient.cs` (abre `StoredFiles` con `TenantJobRunner.RunInScopeAsync(OrganizationId, ...)`), `WhatsAppMessageKind.Media` y `WhatsAppDeliveryObserver.cs`; ruta en `WhatsAppConversationsControllerBase.cs`; `SpreadsheetImportLimitsTests.cs` | `AssistantUploadSlotAttribute.cs`, `FormCatalogFileSlotAttribute.cs`, `IDurableIdempotencyContributor`, `WhatsAppReplyIssuer.IssueAsync` | ventana cerrada; topes por tipo; replay durable con autor y hash del cuerpo completo (dos multiparts truncados distintos con igual clave = 422); fallo en `/media` reintenta como «no salió»; duda en `/messages` = `Uncertain` (0066); epígrafe de audio sale solo si el audio fue aceptado; 1 subida por persona y cola justa por organización (Plataforma = una); timeout responde ProblemDetails sin cortar conexión y 413 traduce a tamaño; `DuplicateCodeTests` en 0 |
| B12 | Ver archivos del chat (`whatsapp:chat`) y tarjeta `form` | lectura de mensajes y rutas en `WhatsAppConversationsControllerBase.cs`; `WhatsAppConversationLinkWriter.CopyFormReplyAsync` sin archivo; `FormRecordSource.cs` y `FormRecordCardBuilder.cs` | rutas de B7 | sin permiso de bandeja, otra conversación u otra organización = 404; foto/audio/video en línea con rangos; lista de chats sin nombres; copia a Personal sin archivo; tarjeta sin `formrecords.read` no expone archivos |
| B13 | Capacidad, contratos y ejemplos reales | `FormsCapabilityContributor.cs`; `FormsContractContributor.Forms.cs` y `FormsContractExamplesCoverageTests.cs` (cubriendo `/api/platform/forms/settings` y retirando las entradas de la E18 de `NotReachableYet`); `WhatsAppAttentionContractContributor*.cs` | `AssistantCapabilityContributor.cs` | 401, 403 y feature apagada = 404; `RouteIsolationMatrixTests`; `ClosedStageNo501ContractTests` (`KAN-459`) |
| B14 | Medios de prueba (solo `Testing`) | `TestFeatures/WhatsAppBrowser/RecorridoWhatsAppMediaClient.cs` y órdenes de responder con archivos, recibir foto en el chat y disparar `failed` 131052 | `WhatsAppBrowserControl.cs`, `RecorridoWhatsAppModule.cs` | E2E y recorrido; fuera de `Testing` no registra |
| B15 | Acción `forms.settings.edit@1` (`Page`, `forms.manage`, `maxFileMiB` fijo 1..25) y chequeo de módulo en enlace (`KAN-447`) | `FormSettingsActionSource.cs` en `FormsModule.cs`; `Action.*` en `FormsTexts{,.en}.resx`; escenario en `TestFeatures/AssistantActions/`; `AssistantActionScreen.FormSettings`, `AssistantRouteKey.BusinessFormSettings` y chequeo de feature `forms` en `AssistantConversationPolicy.IsAvailableLinkAsync` | `FormDefinitionActionSource.cs` | tests de arquitectura de acciones y cobertura MCP, batería genérica y enlace oculto con `forms` apagado |
| B16 | Respuesta perdida 131052 (300): recibo en el webhook y `ResendLostFlowReply(TenantId, ReceiptMessageId)` en `work` con `allowsSystemRouting: true` | `WhatsAppWebhookReader.cs` (`recipient_id`) y `WhatsAppWebhookWriter.cs` (completa `ChannelId` y `ContactId` en el recibo y encola con delay > timeout de envío, sin `string` en el mensaje por `QueuedMessageShapeTests`); `WhatsAppFlowReplyLossService.cs` y consumidor; `WhatsAppFormSendPolicy.cs`, `WhatsAppFormIssuer.cs`, `WhatsAppChatMessage.OutboundForm` (autor nulo); `ReplacedBySessionId` y `<fecha>_WhatsAppFlowSessionReplacement.cs`; `Flow.ResendMessage` | `WhatsAppFormSendService.SendFormAsync` y consumidor de B10 | reenvía solo sesiones con archivo (también dos en el mismo chat), no posteriores ni reemplazadas; chat tomado por otro, sin permiso o fuera de 24 h no reenvía; `failed` de envío propio no reenvía aunque llegue antes que `accepted`; otra organización intacta; recibo repetido idempotente; `QueuedMessageShapeTests` y `TransactionBoundaryTests` |

**Front:**

| # | Qué hace | Archivos | Copia de | Test |
| --- | --- | --- | --- | --- |
| F1 | Tipos y cliente API | `F/src/modules/forms/api/{records,settings}.ts`, `F/src/modules/whatsapp/chats/api/chats.ts` | API de E17 | validación zod estricta contra ejemplos |
| F2 | Editor, publicación y páginas de Configuración | `QuestionEditor.tsx`, `FormPreviewPhone.tsx`, `PublishDialog.tsx` [E14]; `F/src/modules/forms/settings/{OrganizationFormSettingsPage,PlatformFormSettingsPage}.tsx`; registro bajo `placement: "administration"` en `F/src/modules/forms/registration.ts` (aparece en escritorio y en `MorePage.tsx` del teléfono; guarda `platform.settings.manage` en Plataforma, 311); `docs/contracts/frontend-routes.json` del back | tableros v187 ajustados y `F/src/modules/assistant/settings/` | tope en la (i); origen en la pieza (262); grisado sin `form-files` (43) y `FilesUnavailable` al publicar; 409, modo «Solo lectura» en organización y avisos al bajar el máximo |
| F3 | Piezas comunes de archivos ([0075](../../decisions/0075-archivos-en-el-nucleo.md)) | `F/src/shared/ui/{PhotoViewer,FileThumbnail,FileDownloadLink}.tsx`, `F/src/shared/hooks/useFileUpload.ts` | `WA-Chats-Visor` | teclado y foco; miniaturas perezosas con token como `blob:` (sin `<img src>` directo); 403 cierra el visor; progreso, tope, clave idempotente y error en subida; axe |
| F4 | Tarjeta de respuesta en el chat | `F/src/modules/whatsapp/chats/components/FormMessageCard.tsx` [E14] | `WA-Chats-Respuesta-18` | `Receiving`, reintento, guardada con miniaturas/«+N»/documentos y ambos rechazos nombrando la pregunta con «Mandar de nuevo» |
| F5 | Planilla, respuesta, Excel y dar de baja | `F/src/modules/forms/{pages/FormRecordsPage.tsx,pages/RecordFullPage.tsx,lib/values.ts,lib/recordForm.ts}`, `F/src/modules/forms/components/records/{RecordForm,RecordValues,ExportDialog}.tsx` [E15] y `LifecycleDialogs.tsx` [E17] | `FRM-Respuestas-18`, `FRM-Respuesta-18`, `FRM-Respuesta-Completa-18`, `FRM-Dar-De-Baja-18` | columna sin tipos (206) ni orden (264); zona «Fotos y documentos» al final (266); «Descargar ▾»; texto con `hasFiles` al dar de baja |
| F6 | Archivos del chat | `F/src/modules/whatsapp/chats/components/{ChatComposer,MessageThread}.tsx` y lista de conversaciones | `WA-Chats-Adjuntos`, `M-WA-Chats-Adjuntos` | adjuntar con `useFileUpload` (sin `crypto.randomUUID()` directo en el componente, `datos-y-api-guard.test.ts`), grisado fuera de 24 h, progreso y error; audio/video con tipo y tamaño sin duración fija (312); fallo `Failed` («No pudimos bajar la foto»); «Sin confirmar» con revisión (0066); lista dice «Vos: Documento» sin nombre; organización y Plataforma |
| F7 | Propuesta del asistente (B15) | `useAssistantProposal` en `OrganizationFormSettingsPage.tsx`; `business.forms.settings` en `F/src/modules/assistant/api/stream.ts` y `lib/assistantLinks.ts` | adaptador de Roles | todo lo propuesto se ve y se guarda lo que se ve |

**Al cerrar:** `docs/features/formularios.md`, `docs/features/whatsapp.md`, `docs/architecture/backend.md`, `docs/guides/quitar-{formularios,whatsapp}.md` y la ficha [archivos](../../rules/archivos.md) actualizan sus secciones y retiran las marcas `(E18)`.

## Archivos que los pasos no nombran

- **Dominio y Application:** `A/Modules/Forms/Interfaces/Services/IFormSettingsService.cs`, `A/Modules/Forms/Interfaces/Persistence/{IFormSettingsReader,IFormSettingsRepository,IFormFileRepository}.cs` (con reader, repositorio y configuraciones EF en `I/Modules/Forms/Persistence/`); `A/Modules/WhatsApp/Interfaces/Services/{IWhatsAppChatFileService,IWhatsAppFlowReplyLossService}.cs` y `A/Modules/WhatsApp/Interfaces/Persistence/{IWhatsAppChatFileRepository,IPlatformWhatsAppChatFileRepository}.cs`.
- **Pieza de archivos y subidas:** `A/Interfaces/Persistence/IStoredFileRepository.cs` y su implementación con configuraciones en `I/Persistence/Configurations/{Tenant,Platform}/`; `AGENTS.md` cortos y filas en `docs/architecture/arbol.md` para `D/Files/`, `A/Services/Files/`, `P/Files/` y `P/Uploads/`.
- **Api:** `P/Modules/Forms/Controllers/{BusinessFormSettingsController,PlatformFormSettingsController}.cs` (`IInstalledModuleRouteAvailability` en `FormsApiModule.cs`), `Contracts/Update{Organization,Platform}FormSettingsHttpRequest.cs` y sus validadores.
- **Tests:** `tests/…Api.IntegrationTests/Files/{FileContentInspectorTests,StoredFileLifecycleTests}.cs`, `tests/…ArchitectureTests/Files/StoredFileArchitectureTests.cs`, `FormOrganizationSettings` y `FormRecordFiles` en `FormsPersonalDataPurgeTests.cs`, y los registros nuevos en `BackgroundCatalogTests` y `MessagingSchemaDriftTests.WhatsApp`.
- **Front:** galería en `../ArquitecturaBaseMutitenantFront/scripts/capturas/etapa-18.json`.
