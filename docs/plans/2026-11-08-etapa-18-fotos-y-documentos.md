# E18 · Fotos y documentos · plan ejecutable

**Estado:** pendiente · Spec: `docs/plans/formularios/18-fotos-y-documentos.md` y su parte `18-parte-contrato-datos-y-pasos.md`, cuya tabla de pasos trae los archivos, los moldes y los tests de cada tarea; este plan anota lo que cambió. Tableros: los dieciocho, aprobados el 2026-11-26 (lienzo v187, decisión 286); antes de F2 y F6, Diseño ajusta los de la 311 y la 312 y dibuja dos estados (la spec, «Pantallas»). Contrastado con el código el 2026-12-07, con la E17 verificada (abajo). **Rediseñado el mismo día** sobre la pieza de archivos ([0075](../decisions/0075-archivos-en-el-nucleo.md)); espera la base de Wolverine y Hangfire (310), la migración `KAN-398` y las [costuras transversales previas a la E18](2026-12-08-patrones-transversales-pre-e18.md) ([0077](../decisions/0077-patrones-transversales-pre-e18.md), `KAN-455` a `KAN-459`: `ExternalHttpClientExtensions` para B4 e idempotencia durable común `IDurableIdempotencyWriter` + `IDurableIdempotencyContributor` para B11).

| Parte | Tareas | Estado |
| --- | --- | --- |
| Contrato | K0, K1 | Pendiente |
| Back | B1–B16 | Pendiente |
| Front | F1–F7 | Pendiente |

## Forma de trabajo

Modo rápido ([etapa en paralelo](../guides/etapa-en-paralelo.md) y [ADR 0071](../decisions/0071-conductor-en-carriles.md)): el contrato; back y front a la vez; la revisión, los arreglos, la última revisión y el cierre, del conductor; el E2E real, la galería y el recorrido, en la verificación (abajo). Se desarrolla con `LocalFileStore`; Meta y la nube quedan para la E10 (123). Sin `PeriodicWorker` nuevos ni columnas de turno o de reintento: lo nuevo de fondo va en mensajes de Wolverine y trabajos de Hangfire de la base (K0), y lo que existe sigue por donde va hoy. La tabla de estado la actualiza el cierre del conductor.

**Reglas de cada chat:** todo en main, sin ramas, worktrees, stash, reset ni push; commits propios con `git commit -- <rutas>`, en español y conventional, con la línea `Tarea: 18-fotos-y-documentos/<id>`; con la app levantada, nadie edita el `src` del front; TDD donde hay lógica. Cada tarea corre su test dirigido y el build (en el front, `tsc -b` y el lint de lo que tocó), con `node scripts/arneses/verificar.mjs` o `node scripts/verificar.mjs`; los tests enteros corren una vez, en la revisión. El contrato no cambia sin anotarlo en «Cambios al contrato»; ninguna clave real pasa por vos; al usuario, solo lo de producto, por la Guía. Las tareas **(R)** llevan un revisor adversarial por tema de riesgo en la revisión de la etapa.

## Qué se verificó al arrancar

| Fila | Qué se encontró | Qué cambia |
| --- | --- | --- |
| [E10] almacenamiento | solo `LocalFileStore`, con claves opacas y el diario por categoría de `IFileStoreMaintenance`; nada dice si hay almacenamiento | una sola categoría, con el dueño anotado (0075); nace `IFileStorageStatus`, verdadero en Development y Testing |
| [E11] entrada | `WhatsAppWebhookReader` guarda el tipo y el epígrafe y descarta el id, `mime_type`, `sha256` y `filename` (D7); la reserva de la cola dura 120 s | B10; alcanza para 90 s |
| [E14] la respuesta | los reintentos, en `WhatsAppFlowReplySchedule` (`WhatsAppFlowReplyClaimWriter.cs`); el tope, `WhatsAppMessage.MaxProtectedFlowResponseBytes`; el perfil r9, en `WhatsAppFlowLimits`, y `WhatsAppFlowReplyVerifier` (`:112` y `:540`) acepta uno solo | B3 y B5 suman ahí |
| Tipos | `StructuredQuestionType` repite los siete de `FormQuestionType`; `WhatsAppFormMessageStateBuilder` y `DeriveLastForm` mandan todo estado desconocido a `Saved` y `NotSaved` | B2 suma a los dos; B5, `Receiving` |
| [E17] envíos abiertos | `ListOpenSessionsAsync` es la única lectura, sin índice (backlog de la E17) | B5 suma `Receiving` y el índice |
| La 300 | `WhatsAppWebhookWriter` guarda cada estado como recibo por wamid, aunque no haya envío, sin el destinatario; el envío de la E14 pide una persona en la petición (`WhatsAppFormSendPolicy:36`), toma el chat y busca por `DefinitionId`; el BSUID no existe | B16, rediseñado |
| Guardas | `ValidationMessageTests`, `ModuleControllersTests`, `AssistantActionDeclarationTests` y `ModuleIsolationTests` frenaban lo que pedía el plan | B2, B5, B15 y la ruta de Plataforma |
| Descargas | una `*FileResults.cs` por módulo, y pasar el nombre de descarga fuerza el adjunto | B7: `StoredFileResults`, común, con «en línea», también para los archivos generados (KAN-451) |
| Ciclo de vida | `hasFiles` sale de `FormDetailBuilder.BuildLifecycleAsync`, y `publications` corre `CheckDraftAsync` | B8 y B2 |
| Piezas | `FileSignaturePolicy` reconoce PNG, JPEG, WebP y PDF; faltan `SkiaSharp` y `OpenMcdf` | B1 |
| Subida (revisión 2026-12-08, `KAN-460`) | `AssistantUploadSlotAttribute` lee `ReadFormAsync(body.Token)` sin `EnableBuffering()`, `DeadlineBody`, `MinDataRate` ni traducción de 413 (arreglados solo en `FormCatalogFileSlotAttribute`) | B11 los unifica al extraer la pieza común a `P/Uploads/`, que después reusan E20, E21 y E25 sin otra copia |

## Contrato

### K0 · Lo que dejó la etapa anterior

El chat del contrato confirma esta lista cerrada contra el código; lo que difiera va a «Cambios al contrato» antes de programar.

- **Base de la 12:** `InfoTip`, `RowAction.disabledReason`, `ConfirmDialog`, `PageLoading`, `Picker` (262), el orden por columnas (264), las reglas en Configuración (270); `OutboxStatus.Uncertain` (0066); `WhatsAppChatContentConverter` (0065); `IKeyRingReadiness`; `AssistantUploadSlotAttribute`, `IExclusiveSlots` y `AssistantUploadLimiter`.
- **Costuras (0069):** `IModuleLimitContributor`, `ModuleLimitResolver.ResolveAsync`, `ModuleLimitCeiling.Effective`, `ModuleLimitArchitectureTests` y `WhatsAppModuleLimitContributor`.
- **Acciones (0068):** `AssistantActionScreen` y `AssistantRouteKey` con su `RouteOf`, `AssistantActionDeclarationTests`, `TestFeatures/AssistantActions/` y `FormDefinitionActionSource` [E17]; en el front, `useAssistantProposal`, `assistant/api/stream.ts` y `lib/assistantLinks.ts`.
- **Base (310 y 0077):** cómo se declaran un mensaje de Wolverine, su consumidor y su política de reintentos, el outbox en la UoW y un trabajo recurrente de Hangfire; `ExternalHttpClientExtensions` (`KAN-458`) y `IDurableIdempotencyWriter` + `IDurableIdempotencyContributor` (`KAN-457`); sus nombres van a «Cambios al contrato».
- **Asistente:** `AssistantOrganizationSettings`, `AssistantPlatformSettings`, `AssistantSettingsService` y sus dos controllers; `AssistantAttachmentBase`, `AssistantAttachmentPolicy`, `AssistantAttachmentService`, `AssistantFileResults`, `AssistantRetentionWorker`, `AssistantDurableAdapter`, `AssistantControllerBase` y `AssistantCapabilityContributor`.
- **E11:** `WhatsAppWebhookReader`, `WhatsAppWebhookWriter`, `WhatsAppDeliveryStatusWriter`, `WhatsAppMessage`, `WhatsAppChatMessageBase`, `WhatsAppReplyIssuer.IssueAsync`, `WhatsAppOutboundMessage`, `WhatsAppCloudClient`, `WhatsAppAttentionContractContributor`, `WhatsAppAttendancePolicy`, `WhatsAppGraphClient`, `WhatsAppMessageRetentionService`, `TenantJobRunner`, `WhatsAppBrowserControl` y `RecorridoWhatsAppModule`.
- **E14:** `FormDraftEditor`, `FormVersionCreator`, `WhatsAppFlowBuilder`, `WhatsAppFlowLimits`, `WhatsAppFlowReplyVerifier`, `WhatsAppFlowReplySchedule`, `WhatsAppFlowSession` (`SentByUserId`), `WhatsAppFormIssuer`, `WhatsAppFormSendPolicy`, `Flow.DefaultMessage`, `IStructuredFormSource`, `StructuredAnswerRules`, `StructuredRecordCard`, `FormRecordWriter`, `FormRecordSource` y `FormRecordCardBuilder`; en el front, `QuestionEditor.tsx`, `FormPreviewPhone.tsx`, `PublishDialog.tsx` y `FormMessageCard.tsx`.
- **E15 y E17:** `FormRecordColumnsBuilder`, `FormRecordReader`, `FormRecordSheetBuilder`, `FormRecordCondition`, `BusinessFormRecordsController`, `FormFileResults`, el mapa `{kind, …}`, `GET /{id}/lifecycle` y `ListOpenSessionsAsync`; en el front, `lib/values.ts`, `FormRecordsPage.tsx`, `RecordFullPage.tsx`, `RecordValues.tsx`, `RecordForm.tsx` y `LifecycleDialogs.tsx`.

### Rutas

**Formularios,** en `/api/organization/forms`, con `[Access(Access.Business)]`, `[FeatureGate("forms")]` y las cuotas generales, en `BusinessFormRecordsController`: la miniatura y el original de un archivo, con `formrecords.read`, como en la parte, y 404 `Forms.Record.FileNotFound`.

**Chat:** las tres de la parte, en `WhatsAppConversationsControllerBase`, para `customers`, `internal` y Plataforma, con el permiso de cada bandeja y sin la feature de formularios. Adjuntar recibe `text` hasta 1024 y responde los `WhatsApp.Chat.*` de la tabla de errores de la parte (los del archivo, en `file`), los 409 del envío de la E11 y 404; el original de una foto, un audio o un video va en línea, y un documento, como adjunto.

**Las rutas, los cuerpos y los errores no cambian con la 0075:** por dentro, delegan en la pieza de archivos.

**La Configuración de Formularios** (270): `/api/organization/forms/settings`, el GET con `forms.read` y el PUT con `forms.manage` (286), y `/api/platform/forms/settings`, con `[Access(Access.Platform)]`, `platform.settings.manage` y `[InstalledModuleRoute(FormsApiModule.ManagementRoute, InstalledModuleRouteCategory.PlatformManagement)]`, como `PlatformWhatsAppNumberController:22`, y `FormsApiModule` registra su `IInstalledModuleRouteAvailability` (`ModuleControllersTests`): con la feature respondería siempre 404, porque Plataforma no tiene organización. Los cuerpos, el 400 y el 409, en la parte de la spec; el GET devuelve en `maxFileMiB` lo guardado, para el aviso de la 286.

**Rutas que cambian:** las de la tabla de la parte (`photoSource?` es `CameraOrGallery` o `CameraOnly`), más:

| Ruta | Qué suma |
| --- | --- |
| POST `/{id}/publications` | el 503 `Forms.Publication.FilesUnavailable`, como `publication-checks`: las dos corren `CheckDraftAsync` |
| POST `…/records/export` | la celda: `2: frente-local.jpg; gondola.jpg` |
| GET `/{id}/lifecycle` [E17] | `hasFiles`, solo con `formrecords.read`, como `lastRecordNumber` |

La capacidad `form-files`, los mensajes del chat y la tarjeta `form`, como dice la parte. El reenvío de la 300 es un envío de formulario de la E14, sin autor en el chat («Respuesta automática») y sin tomarlo, con `Flow.ResendMessage` en `WhatsAppTexts{,.en}.resx`: «No me llegó tu respuesta al formulario «{0}». Completalo de nuevo, por favor.» («I didn't get your response to the form "{0}". Please fill it in again.»); no cambia ninguna ruta.

**Puertos y errores:** los de la parte, con sus textos es/en. **Permisos:** ninguno nuevo.

### K1 · Publicar el contrato

El Back publica con 501 lo de esta sección y genera `docs/contracts/openapi.json`; el Front corre `npm run contracts` y no escribe tipos a mano. Los ejemplos reales salen en B13.

**Texto para el chat del Contrato**

```text
Leé AGENTS.md, este plan, la spec docs/plans/formularios/18-fotos-y-documentos.md con su parte y las decisiones 270, 286 y 300 de la hoja de ruta. Primero K0: confirmá contra el código cada nombre de la lista; lo que difiera anotalo en «Cambios al contrato» y avisá a la Guía antes de seguir. Después K1: publicá con 501 las rutas, los DTO, los errores con sus textos es/en, Flow.ResendMessage y la capacidad form-files; generá openapi.json y avisá para que el front corra npm run contracts. No programes la lógica ni toques el front. Reglas: las de «Forma de trabajo» de este plan.
```

## Back

Cada tarea toma de la tabla de pasos de la parte sus archivos, su molde y sus tests, más lo que dice acá. Todo archivo entra por `IFileIntake`, fuera de la UoW, y se registra con `StoredFileWriter` en la del dueño; se confirma después del commit ([archivos](../rules/archivos.md)). Nombres y contenidos, nunca en logs ni en la lista de chats. Cada migración anota la excepción de la 0060 que dice la spec.

1. **B1 · La pieza de archivos (R: archivos y aislamiento).** El tipo sale del contenido: Office viejo con `OpenMcdf` y OOXML con `ZipArchive`; una foto se mide con `SKCodec` antes de decodificar, y la miniatura es JPEG de 320 de lado. Los paquetes de la parte, con versión exacta de al menos dos semanas. `WhatsAppChatContentConverter` pasa al núcleo para cifrar el `FileName` (0065); `IFileIntake` sigue la 0075 §3. Test, además: `StoredFileArchitectureTests`.
2. **B2 · Preguntas, configuración y sellado (R: datos, migración).** `FormDraftEditor` valida `0 ≤ mínimo ≤ máximo`, con máximo de al menos 1, y `required` sale del mínimo; `FormVersionCreator` sella `FormVersions.MaxFileBytes` con `ModuleLimitCeiling.Effective`. La configuración (270): `FormsModuleLimitContributor` declara `forms.maxFileMiB` y se registra en `FormsModule.cs`. Como en `WhatsAppSettingsService.UpdateAsync`, el validador del PUT mira solo el rango fijo, de 1 a 25, y el servicio lee el tope por `ModuleLimitResolver.ResolveAsync` dentro de la UoW y responde `Forms.Settings.Invalid` con `FieldErrors.On`; `GET /{id}` y el sellado usan el tope efectivo. La migración `<fecha>_FormSettings.cs` suma las dos tablas y `MaxFileBytes`. `TooManyFiles` y `FilesUnavailable`, en `FormPublicationPolicy.CheckDraftAsync`, con `I/Files/FileStorageStatus.cs`; el borrador se guarda igual. Tests, además: el `SecurityEvent` de la plataforma (0050); una versión sin `MaxFileBytes` lee 25 (0060); copiar copia las preguntas de archivo [E17]; `publications` sin almacenamiento, 503; la ruta de Plataforma con `forms` apagada responde.
3. **B3 · El Flow con pantallas (R: Meta).** El perfil `flow-static-7.3-r10`, en `WhatsAppFlowLimits`: cada pregunta de archivo abre su pantalla y las siguientes la comparten; los IDs de pantalla, solo letras y guiones bajos (lección 1); las intermedias navegan sin payload, y el `complete` de la última toma cada pregunta con `${screen.<ID>.form.field_<N>}` y los `data` de la primera con `${screen.<primera>.data.<x>}`. Cada selector lleva `max-file-size-kb` del tope sellado, y `DocumentPicker`, los tipos de la 133. `WhatsAppFlowReplyVerifier` acepta r9 y r10 a la vez, para no devolver a la cola las sesiones abiertas antes del cambio. Tests, además: lo sellado con r9 no cambia; una sesión r9 abierta se guarda con r10 vigente.
4. **B4 · Bajar de Meta (R: Meta).** Registrado con `ExternalHttpClientExtensions` (`KAN-458`): `GET /{media-id}` con el token de la WABA del número, y la descarga solo por HTTPS desde `WhatsApp:MediaHosts` (`lookaside.fbsbx.com`, `*.fbcdn.net` y `mmg.whatsapp.net`, el sufijo con su punto delante), sin redirecciones, con el token solo hacia esos hosts y hasta el tope; también `UploadAsync`, para B11.
5. **B5 · La captura con archivos (R: Meta y archivos).** `ClaimAsync` deja la sesión en `Receiving`, y entre el reclamo y la captura, fuera de toda UoW y en 90 s, cada archivo pasa por `IFileIntake` (`forms:record`, con el tope sellado); si algo falla, se descarta lo subido. Rechaza con los códigos de archivo de `StructuredAnswerRules`, porque WhatsApp no ve `Domain.Forms` (`ModuleIsolationTests`), y `WhatsAppFormMessageStateBuilder` y `DeriveLastForm` dicen `Receiving` en vez de caer en `Saved` y `NotSaved`. `WhatsAppFlowReplySchedule` suma la espera de los archivos (H11): es la cola de entrada de hoy, extendida, sin trabajo nuevo. La migración `<fecha>_WhatsAppFlowSessionFiles.cs` suma `Receiving`, `MaxProtectedFlowResponseBytes` de 96 KiB y el índice parcial `(TenantId, BindingId)` sobre `Pending` y `Receiving` del backlog de la E17; `ListOpenSessionsAsync` cuenta `Receiving` para el retiro, la reserva y `openSends`. Test, además: no se borra ni se depreca mientras baja.
6. **B6 · Guardar en Forms (R: datos y aislamiento).** `StoredFileWriter` agrega los archivos en la UoW de la respuesta, con su vínculo `FormRecordFile` (`FileId`), y se confirman después del commit; la repetición compara posición, hash, tamaño y nombre, nunca la clave. `FormsFileUseContributor` declara `forms:record` con los tipos de la 133 y las fotos, el tope sellado y `formrecords.read`. La migración `<fecha>_FormRecordFiles.cs`; la tabla entra en `FormsPersonalDataPurgeTests` sin la pista `FileName`. Test, además: repetir con otras claves da el mismo número y descarta lo subido de más.
7. **B7 · Ver y descargar (R: permisos y archivos).** `StoredFileService.OpenAsync` y `P/Files/StoredFileResults.cs` siguen la 0075 §5; «en línea» manda `Content-Disposition: inline` con el nombre en `filename*` y sin `fileDownloadName`, que fuerza el adjunto, como en los `*FileResults` de hoy. Las rutas de `BusinessFormRecordsController` delegan. La misma pieza responde también un archivo generado (un `Stream`, su tipo y su nombre, como adjunto, con `no-store`, `nosniff` y el nombre saneado): el Excel de respuestas, la exportación y la plantilla de un catálogo y el ejemplo de contactos salen por ella, y se borran `FormFileResults.cs` [E15] y `WhatsAppFileResults.cs` (KAN-451); `AssistantFileResults.cs` se va con los adjuntos del Asistente (KAN-453).
8. **B8 · Planilla, conteos, detalle y Excel.** Los archivos de una página, en una sola consulta; las condiciones, en `FormRecordCondition.cs`, `FormRecordFiltersPolicy.cs` y `FormRecordQueryFilters.cs`, la función única de la E15. `hasFiles` sale de `FormDetailBuilder.BuildLifecycleAsync`, con `FormReader`, `FormStoredDetailRow` y `FormLifecycleModels`, y la guarda de `formrecords.read`. Test, además: sin ese permiso, `hasFiles` no se ve.
9. **B9 · Borrar y la red de seguridad (R: archivos y aislamiento).** `StoredFileWriter` libera y encola `DeleteStoredFiles` por el outbox, y `StoredFileSafetyNetJob`, de Hangfire, es la red de seguridad, como dicen la 0075 §6 y §7: de a 100 por dueño, también en las organizaciones suspendidas. Test, además: dos copias corren el job una vez (lección 4).
10. **B10 · Lo que llega al chat (R: Meta, cifrado y aislamiento).** `WhatsAppChatFile` y `PlatformWhatsAppChatFile`, la fila chica, con `<fecha>_WhatsAppChatFiles.cs`, y `DeclaredFileName` cifrado con el conversor del chat (0065) hasta que se guarda. La entrada encola `DownloadChatMedia` en la misma transacción para una foto, un audio, un video o un documento admitido (`Pending`; otro documento, `Skipped`), y su consumidor baja con B4 y sigue la 0075 §8. La purga de los chats (272) libera el archivo en el lote del mensaje y toma también los mensajes con archivo sin texto. Test, además: el nombre no se ve en el SQL crudo.
11. **B11 · Mandar un archivo (R: Meta, archivos y cuotas por alcance).** Al extraer `AssistantUploadSlotAttribute` y `AssistantUploadLimiter` a `P/Uploads/` (`KAN-460`), incorpora la lectura segura de cuerpo de `FormCatalogFileSlotAttribute`: `EnableBuffering()` antes del primer byte (para que `IdempotencyFilter` hashee el cuerpo entero también en un multipart inválido), `DeadlineBody` con `ReadFormAsync(CancellationToken.None)` (para responder el ProblemDetails `UploadTimedOut` sin que Kestrel corte la conexión), `MinDataRate` en HTTP/1.1 y traducción de 413 (`BadHttpRequestException` / límite de multipart) al error de tamaño del uso; Asistente pasa a usar esa misma pieza. `IssueFileAsync` en `WhatsAppReplyIssuer.cs`, con las reglas del texto: el archivo entra por `IFileIntake` fuera de la UoW, y en la UoW van el mensaje, su `StoredFiles`, su vínculo `Stored`, el vínculo durable en el núcleo con `IDurableIdempotencyWriter` (`whatsapp:chat-file`, `KAN-457`, sin columnas `IdempotencyKey`/`OwnerUserId`/`BodyHash` en `WhatsAppChatFiles`, aportando solo el `IDurableIdempotencyContributor` del replay) y el mensaje de salida, con el `FileId`, el tipo y el epígrafe cifrados. La cola de salida de hoy, extendida, sube a `/media` y después manda, con la 0066 también al subir. Un audio no admite epígrafe: el texto sale después, en otro mensaje.
12. **B12 · Ver (R: permisos).** `WhatsAppChatFileUseContributor` declara `whatsapp:chat` (0075 §2): en línea foto, audio y video, estos dos con rangos; las rutas delegan en B7, y la copia a Personal va sin el archivo. `FormRecordSource` y `FormRecordCardBuilder` suman a la tarjeta `DefinitionId` y los archivos. Tests, además: de otra organización; la tarjeta sin `formrecords.read`, sin archivos.
13. **B13 · Capacidad, contratos y ejemplos (R: permisos y aislamiento).** `CapabilityCoverageTests`, como dice «IA, reportes y MCP»; `FormsContractContributor` y `FormsContractExamplesCoverageTests` suman `/api/platform/forms/settings`, y los ejemplos del chat van en `WhatsAppAttentionContractContributor*`. Tests, además: `ModuleIsolationTests`; los ejemplos, de una corrida real, con cada estado.
14. **B14 · Los medios de prueba.** Suma una orden más: que llegue el `failed` 131052 de una respuesta perdida, para B16.
15. **B15 · Acciones del asistente (R: permisos)** ([0068](../decisions/0068-acciones-del-asistente.md) y su [receta](../guides/agregar-una-accion-al-asistente.md)). `forms.settings.edit@1` es `Edit`, con `Page` y `forms.manage`; su `Target` es `GET api/organization/forms/settings`, la fila única de la organización (su id, «Configuración de Formularios» y `version`, 0 sin fila). `maxFileMiB` lleva el máximo fijo, 25: la fuente no lee el resolvedor, que `AssistantActionDeclarationTests` no deja recorrer, y el tope efectivo lo valida el servicio al guardar (B2). Suma `AssistantActionScreen.FormSettings` y `AssistantRouteKey.BusinessFormSettings` (`business.forms.settings`, al final) con su `RouteOf`. Copiá `FormDefinitionActionSource.cs`.
16. **B16 · La respuesta que Meta no entrega (R: Meta y aislamiento)** (300). `WhatsAppWebhookReader` suma a `WhatsAppWebhookStatus` el destinatario (`recipient_id`): sin BSUID en el código, la persona se busca por su número. En `WhatsAppWebhookWriter`, un `failed` 131052 de un número de organización sin envío con ese wamid encola por el outbox de Wolverine, en la transacción de su recibo, `ResendLostFlowReply` (organización, número, destinatario y wamid), con una espera mayor que el plazo de un envío a Meta, porque un `failed` puede llegar antes que la aceptación (`WhatsAppDeliveryObserver`); un reintento de Meta no deja otro, porque el recibo ya existe. Su consumidor llama a `IWhatsAppFlowReplyLossService` en la organización, en una sola UoW (`TransactionBoundaryTests`):
   - descarta el wamid de un envío propio (`accepted`) o de un mensaje saliente del chat;
   - toma cada sesión `Pending` vigente del chat de esa persona, mandada antes de la pérdida, sin reemplazo y cuya versión pide un archivo, si su `SentByUserId` todavía puede: nadie más tomó el chat, `WhatsAppAttendancePolicy.CanAttendAsync` le da la bandeja y la ventana sigue abierta;
   - la manda de nuevo en la misma versión, si sigue activa para esa persona, con `FindSendableByVersionAsync`, que suma `IStructuredFormSource`: la sesión no guarda `DefinitionId`.

   `WhatsAppFormSendPolicy` y `WhatsAppFormIssuer` reciben a quien mandó, sin `ICurrentUser`; el reenvío no toma el chat ni mira `ExistsPendingOutboundAsync`, así salen todos los del chat. La sesión nueva conserva `SentByUserId`; `WhatsAppChatMessage.OutboundForm` admite el autor nulo. La original guarda `ReplacedBySessionId` en la misma UoW y sale de `ListOpenSessionsAsync`; la migración `<fecha>_WhatsAppFlowSessionReplacement.cs`. Copiá `WhatsAppFormSendService.SendFormAsync` y el consumidor de B10. Tests: reenvía solo las que piden un archivo, también dos del mismo chat; no la mandada después ni la ya reemplazada; con el chat tomado por otro, sin el permiso o fuera de las 24 horas, nada; el `failed` de un envío propio no reenvía, aunque llegue antes que su aceptación; otra organización con el mismo número no se toca; el recibo repetido no reenvía; el mensaje no toma el chat ni tiene autor.

**Texto para el chat del Back**

```text
Leé AGENTS.md, este plan, la spec docs/plans/formularios/18-fotos-y-documentos.md con su parte, las decisiones 264, 270, 286 y 300 de la hoja de ruta y las fichas de su «Qué leer». Después de K1, hacé B1 a B16 en orden, contra ese contrato, con los archivos, moldes y tests de la tabla de pasos de la parte más lo que suma cada tarea del plan; Forms y WhatsApp, solo por los puertos; todo archivo por la pieza del núcleo (docs/rules/archivos.md), sin PeriodicWorker nuevos, y nada de Meta adentro de una UoW; la revisión adversarial de las (R) va en la revisión de la etapa. No toques el front ni edites la tabla de estado. Reglas: las de «Forma de trabajo» de este plan.
```

## Front

Las tareas siguen los tableros de la v187 y la tabla de pasos de la parte, con i18n en es y en, los tipos generados y axe donde cambia una pantalla; los tamaños, en MB, con el formato compartido.

1. **F1 · Tipos y llamadas.** Suma a `src/modules/forms/api/records.ts` y a `src/modules/whatsapp/chats/api/chats.ts`, y crea `src/modules/forms/api/settings.ts`.
2. **F2 · El editor, publicar y la configuración.** `QuestionEditor.tsx`: Foto y Documento, con el origen de la foto en la pieza (262) y la (i) de «Cuántas fotos» o «Cuántos documentos», con `maxFileMiB` y cuántos archivos pide el formulario; sin `form-files`, grisados con su motivo (43). `FormPreviewPhone.tsx`, por pantallas; `PublishDialog.tsx`, «Archivos: hasta 12 de 10». Las dos páginas de la configuración (la parte), en `/org/formularios/configuracion` y `/plataforma/formularios/configuracion`, bajo Administración, como las del Asistente: si la plataforma bajó su máximo, el campo sigue con lo guardado y el aviso «Hoy vale 15 MB…» (286); al bajarlo en Plataforma, el aviso de las organizaciones que pasan a usarlo; sin `forms.manage`, solo lectura. `M-WA-Menu` suma «Formularios → Configuración», y las dos rutas entran en el inventario `docs/contracts/frontend-routes.json` del back, que F2 regenera con `UPDATE_FRONTEND_ROUTES=1`: es el único archivo del back que toca el Front. Copiá `FRM-Editor-18` y `M-FRM-Editor-18`, `FRM-Publicar-18`, `FRM-Config-Org` y `M-FRM-Config-Org`, y `FRM-Config-Plat`, sin «Sin permiso» (311), solo en sus estados de la E18; los que no tienen teléfono siguen `responsive.md` a 390 y 320. Tests, además: los dos avisos y solo lectura.
3. **F3 · Las piezas comunes de archivos** (0075). En `src/shared/`, `ui/FileThumbnail.tsx`, `ui/FileDownloadLink.tsx` y `hooks/useFileUpload.ts`, con el progreso, el tope y el error, que usan F5 y F6 sin copias por módulo, y `ui/PhotoViewer.tsx`, con la fecha de cada foto al pie: la del mensaje, o la `submittedAtUtc` de la respuesta (194 y O21); un 403 lo cierra con «Ya no tenés permiso para ver estas respuestas.». Copiá `WA-Chats-Visor`.
4. **F4 · La tarjeta del chat.** `FormMessageCard.tsx`, con los estados y los textos de `WA-Chats-Respuesta-18`: bajando, reintentando, la guardada con todas las respuestas, miniaturas, «+N» y documentos (286), y los dos rechazos, que nombran la pregunta, con «Mandar de nuevo». Relee mientras está `Receiving`.
5. **F5 · Planilla, respuesta, Excel y dar de baja.** El valor `{kind: "files"}` en `lib/values.ts`; la columna, sin los tipos (206) ni orden (264); la zona «Fotos y documentos», al final (266); «Descargar ▾» en `RecordFullPage.tsx`; la (i) de `ExportDialog.tsx`, y «con sus fotos y documentos» en `LifecycleDialogs.tsx` [E17], con `hasFiles`. Copiá `FRM-Respuestas-18`, `FRM-Respuesta-18`, `FRM-Respuesta-Completa-18` y `FRM-Dar-De-Baja-18`.
6. **F6 · Los archivos del chat.** `ChatComposer.tsx`: el clip y «Mandar un archivo a …», con el tope de su tipo («Una foto puede pesar hasta 5 MB. Esta pesa 7,2 MB.»), grisado fuera de las 24 horas y una clave de idempotencia por diálogo. `MessageThread.tsx`, que corrige su comentario de la D7: los estados de `WA-Chats-Adjuntos`, cada tipo con su epígrafe y «Descargar»; un audio o un video, con su tipo y su tamaño (la duración la da el reproductor: 312), y «Sin confirmar» con «Marcar como revisado» (0066). La lista de chats dice «Vos: Documento», sin el nombre. Tests, además: organización y Plataforma.
7. **F7 · Las propuestas del asistente (B15).** `useAssistantProposal` en `OrganizationFormSettingsPage.tsx`; `business.forms.settings` en el `z.enum` de `src/modules/assistant/api/stream.ts` y en `lib/assistantLinks.ts` (`/org/formularios/configuracion`, `forms.read`, `module: true`). Copiá el adaptador de Roles. Tests: todo lo propuesto se ve, y se manda lo que se ve.

**Texto para el chat del Front**

```text
Leé AGENTS.md del front, este plan y la spec ../ArquitecturaBaseMutitenant/docs/plans/formularios/18-fotos-y-documentos.md con su parte, con las decisiones 262 a 264, 266, 269, 270 y 286 de la hoja de ruta. Esperá K1, corré npm run contracts y hacé F1 a F7 contra los tipos generados, copiando los tableros de cada tarea, los aprobados en la v187 (si a uno le falta un estado, seguí y avisale a la Guía); nombres de archivos nunca en la URL ni en el storage. No toques el lienzo, las specs ni el back (salvo el inventario de rutas de F2), ni edites la tabla de estado. Reglas: las de «Forma de trabajo» de este plan.
```

## IA, reportes y MCP de la etapa

([0068](../decisions/0068-acciones-del-asistente.md) y [0074](../decisions/0074-ia-integral-reportes-y-mcp.md).)

- **Acciones:** `forms.settings.edit@1` (B15 y F7). Mandar un archivo no es una acción, y las preguntas de archivo son parte del formulario (0057).
- **Lecturas y reportes:** ninguna herramienta ni dataset propios, porque un archivo es parte de una respuesta. Las lecturas del bloque `e14/ia` y `form_submissions@1` (bloque `e15/ia`, en el [backlog](../backlog.md#e15--bloque-ia-b13b14-espera-kan-335-y-kan-341)) toman las columnas `Photo` y `Document` con la cantidad y `answered`, nunca nombres ni contenidos.
- **MCP (KAN-341):** las descargas y el adjunto del chat van a las exclusiones de `CapabilityCoverageTests`, porque un archivo no entra en la lista cerrada de campos (0057); `PUT forms/settings` sale cuando su acción tenga `McpWriter`. Si el test todavía no existe, las encuentra KAN-341 al crearlo.

## Revisión y cierre

Sin tareas: los hace el conductor ([conducir una etapa](../guides/conducir-una-etapa.md)). La revisión suma el riesgo de la [prueba integral de ArquitecturaBase](../backlog.md#lo-que-vio-la-prueba-integral-de-arquitecturabase): el visor de fotos muestra la fecha de cada una (O21). Al cerrar, lo que dice la parte, con la 300 y la D7 cumplida; `docs/architecture/backend.md`, la pieza de archivos, `IFileContentInspector` e `IFileStorageStatus`, y las guías [quitar Formularios](../guides/quitar-formularios.md) y [quitar WhatsApp](../guides/quitar-whatsapp.md), sus tablas nuevas.

**Meta y la nube, para la E10:** los cinco pasos de «Cómo se cierra» de la spec, con el adaptador de la E10, y una respuesta con archivo desde WhatsApp Web que Meta pierde (300); el usuario hace lo de su cuenta, con los pasos clic por clic, y nadie pega secretos.

## Verificación de la etapa

El segundo hito, después del código listo ([conducir una etapa](../guides/conducir-una-etapa.md)). Cuando el cierre retira el plan, esta sección pasa a `docs/backlog.md`, a «Verificación de la etapa 18-fotos-y-documentos».

- **E2E real,** con el canal de prueba y B14: una respuesta con dos fotos, un PDF y una opcional vacía, vista en el chat, la planilla y el visor, y bajada íntegra; un rechazo y «Mandar de nuevo», sin saltos de número; una respuesta perdida (131052) vuelve a pedir el formulario una sola vez; la Configuración de Formularios, con el tope en la (i) del editor; en Clientes, recibir una foto y mandar un PDF.
- **Recorrido:** `fotos-y-documentos` y `archivos-en-el-chat`.
- **Galería** (`F/scripts/capturas/etapa-18.json`), a 1440, 390 y 320: los tableros de la tabla de la spec, con sus teléfonos; de `FRM-Config-Org` y `FRM-Config-Plat`, solo los estados de la E18.
- **El retiro de Formularios y el de WhatsApp,** una vez cada uno, con la base vacía (build, tests e ingreso): la etapa cambia su composición, porque `FormsApiModule` registra la ruta de Plataforma y los dos módulos declaran sus usos de archivos.

## Relación con otras etapas

**Usa de las anteriores:** `IFileStore`, `IFileStoreMaintenance`, `FileSignaturePolicy` e `IModuleCapabilityContributor` del núcleo; Wolverine, el outbox y Hangfire, de la base; y los nombres de K0.

**Deja para las siguientes:**
- La pieza de archivos ([0075](../decisions/0075-archivos-en-el-nucleo.md)), con `IFileContentInspector` e `IFileStorageStatus`: la E20 y la E25 suman su uso y su vínculo, sin tabla de limpieza ni categoría propia.
- `Photo`, `Document`, `{kind: "files"}`, la capacidad `form-files`, `FormVersions.MaxFileBytes` y el perfil r10; la Configuración de Formularios, donde cada etapa suma sus valores (270) y la E25 declara sus seis topes en `FormsModuleLimitContributor`.
- `IWhatsAppMediaClient` y su doble, `IssueFileAsync` y los archivos del chat; la barrera común de subida multipart en `P/Uploads/` (para que E20, E21 y E25 la reusen sin crear otro limitador); la tarjeta `form` con archivos y las piezas comunes del front.
- `WhatsAppFlowReplyLossService`, `ResendLostFlowReply` y `ReplacedBySessionId`: la E23 los usa cuando el asistente mande formularios, con su regla de quién puede (300).

## Cambios al contrato


## Para decidir

Nada.
