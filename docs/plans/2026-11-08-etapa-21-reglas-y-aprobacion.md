# E21 · Reglas, aprobación, PDF y avisos · plan ejecutable

**Estado:** pendiente · [Spec](formularios/21-reglas-y-aprobacion.md). Tableros aprobados en v189 y vigentes en v192 (287).

| Parte | Tareas | Estado |
| --- | --- | --- |
| Contrato | K0–K1 | Pendiente |
| Back | B1–B18 | Pendiente |
| Front | F1–F9 | Pendiente |

## Forma de trabajo

Modo rápido ([etapa en paralelo](../guides/etapa-en-paralelo.md) y [ADR 0071](../decisions/0071-conductor-en-carriles.md)): contrato primero; después los carriles del back y el front a la vez; la revisión en paralelo, con los tests enteros y los detectores; los arreglos; la última revisión de código y el cierre. No hay puerta por etapa: el E2E real, la galería y el recorrido van en la verificación de la etapa (abajo), sobre una copia de su corte, mientras se programa la siguiente. Un arreglo corre solo lo que toca. Las migraciones de la B2, la B9, la B10 y la B17 van en ese orden y en el mismo carril, cada una sobre el `HEAD` del momento y con `ModelSnapshotTests` en verde.

**Revisión adversarial** ([AGENTS.md](../../AGENTS.md)): una vez, en la revisión de la etapa, un revisor por cada tema de riesgo de las tareas **(R)**.

**Reglas de cada chat:** todo en main, sin ramas, worktrees, stash, reset ni push; commits propios con `git commit -- <rutas>`, en español y conventional, con la línea `Tarea: 21-reglas-y-aprobacion/<id>`; con la app levantada, nadie edita el `src` del front, y el lienzo no se toca; TDD donde hay lógica. Cada tarea corre su test dirigido y el build (en el front, `tsc -b` y el lint de lo que tocó), con `node scripts/arneses/verificar.mjs` en el back y `node scripts/verificar.mjs` en el front; los tests enteros, los de integración y los de seguridad corren una vez, en la revisión de la etapa. El contrato no cambia sin anotarlo en «Cambios al contrato»; ninguna clave real pasa por vos y nunca manejás la PC del usuario; al usuario, solo lo de producto, por la Guía; la tabla de estado no se edita: la actualiza el cierre del conductor ([conducir una etapa](../guides/conducir-una-etapa.md)).

## Qué se verificó al arrancar

| Fila de la spec | Qué se encontró | Qué cambia |
| --- | --- | --- |
| [Meta] | la documentación confirma el encabezado con documento y su alta, no los saltos de línea | «Meta»; la prueba, en K0 |
| [E14], [E15], [E19], [E20] y la base | están sus planes, no el código; `sameOperation` ya está en `useIdempotentMutation.ts` | K0 |
| Allá | `origin/main` en `be88b2c9`: renglones probados con Meta el 9/11 (T12) y el motor del 15 al 17/11 (T14) | B3, B4, B6 y B8 |
| Núcleo: la cola | lo de la ADR 0066 llega con la base 2 (214) | K0 y B9 |
| Núcleo: correos | `EmailMessage(To, Subject, HtmlBody, TextBody)` y `MimeMessageFactory`, sin adjuntos | B11 |
| Núcleo: roles | existe `IRoleReader.ListOrganizationRoleIdsAsync`; idioma y zona de la cuenta viven en `ApplicationUser`, que un módulo no lee | B3, B5 y B8 |
| Núcleo: «Mi cuenta» | `ModuleRegistration` no tiene lugar; `WhatsAppConversationLinkWriter` vincula solo chats de «Clientes», y nada dice si hay uno sin vincular | F8 y B17 |
| Página pública | `IPublicPageReader.FindCurrentAsync()` da nombre, logo (PNG, JPEG o WebP) y contacto; `ITenantSettingsReader`, idioma y zona | B8 |
| Plantillas | `WhatsAppTemplateClient` manda `BODY` y `BUTTONS`, posicional; `WA-Plantilla-Nueva` no tiene encabezado | B10 y F9 (201) |

## Meta

[Requisitos de Meta](formularios/21-parte-pasos-y-verificar.md#lo-que-dice-meta-2026-11-08).

**Así sale cerrado:** el PDF se sube a `/media` al despachar y viaja por `id`, sin `filename` en la plantilla; cada variable va en un renglón, sin más de tres espacios seguidos, y el texto armado no pasa de 1024; 132018 es una falla definitiva.

## Contrato

### K0 · Lo que dejó la etapa anterior y la prueba con Meta

**El chat del contrato confirma esta lista cerrada en el código.**
- **Base:** `INotificationSource`, `NotificationItem`, `notifications` (`{kind, describe}`) en `registration.ts`, `ConfirmDialog` con `pending` y el foco en «Cancelar», `PageLoading`.
- **Base 2:** `OutboxStatus.Uncertain`, la prioridad (`WhatsAppOutboundMessage.QueueOptions` con `OutboxPriority.Notice`, H31) y la revisión por el id del envío, con los códigos de falla de la ADR 0066 §3; el conversor del chat cifrado (0065); `DisplayFormatter` con las fechas de la 205; el tope diario de códigos por cuenta (`LoginCodeIssuer.IssueAccountCodeAsync` y `WhatsAppCodeQuotaIssuer`, en `identity.MessageQuotaBuckets`, H10); `IKeyRingReadiness`; `Permissions.Includes` con `PermissionInclusionsTests` (260); la pieza `Picker` (262) y el orden por columnas (264), con `SortIndexTests`.
- **Costuras y acciones:** `TenantFeatureRow.IsModuleEnabled` (0069); `IAssistantActionSource`, `AssistantActionScreen` con su traducción a `AssistantRouteKey` en `AssistantActionScreenRoutes.RouteOf`, `RoleActionSource` y `useAssistantProposal` (0068).
- **E12:** `AddFormsModule`, `FormsContractContributor`, `FormsTexts`, la feature `forms`, `IMemberDirectoryReader`, el catálogo «De los contactos», `FormsPersonalDataPurgeTests` y `FormsModuleOffKeepsDataTests`.
- **E14:** `FormDefinitionState` y su bloqueo (T7); `FormRecord` (`SourceKey`, `Channel`, `Respondent*`, `SubmittedAtUtc`); `IFormRecordService.CaptureAsync` con una UoW; `FormRecordWriter`; `IFormReader`; `FormDefinitionService`; `IStructuredRecordSource`, `StructuredRecordCard`, `StructuredRecipient`; `FormQuestionType`, `WhatsAppFlowBuilder` y `WhatsAppFlowReplyVerifier`; `FormsAccountDeletionParticipant`; `FormPublicationNotificationSource`; `platform.FormPublicationWorks`; en el front, `formTabs.ts`.
- **E15:** `FormRecordCondition`, `FormRecordQueryFilters`, `FormRecordColumnsBuilder`, `FormRecordReader`, `FormReader` (`recordCount`, `lastRecord`), `FormRecordSheetBuilder`, `FormDashboardBuilder`, `BusinessFormRecordsController`, `IStructuredRecordOriginSource`; `FormRecordsPage`, `QuickView`, `RecordFullPage`, `ExportDialog`, `FormDashboard`, la forma de solo lectura (`RecordForm.tsx` y `lib/recordForm.ts`, 266) y `RecordActivity.tsx` (267).
- **E16 a E18:** `FormRecipientFilterPolicy`; `FormDefinitionCopyCreator` y `LifecycleDialogs.tsx`; `FormRecordFile`, `files[{id, fieldId, name, kind, mediaType, size, hasThumbnail}]`, `IFileIntake`, `StoredFileWriter`, `IStoredFileService`, `StoredFileResults` y `IFileUseContributor` (ADR 0075). SkiaSharp, `WhatsAppReplyIssuer.IssueFileAsync` e `IWhatsAppMediaClient.UploadAsync`.
- **E19 y E20:** `FormConditionEvaluator`, `FormLogicPolicy`, `FormRecordRowValues` con `rowsOf`, `HiddenFieldIds`, `ConditionsEditor.tsx`, `lib/conditions.ts`, `RowsBlockEditor.tsx` y el perfil `flow-static-7.3-r11`; `FormEntrySubmitService`, `FormEntryIdempotencyContributor`, `FormsEntryUploadSlotAttribute`, `BusinessFormEntryController`, `own-records`, `GET /entry`, `Forms.Entry.*`, el modo para cargar de `RecordForm.tsx`, `RecordRowsTable.tsx` y `RecordRowsCards.tsx`, `EntryPanel` y `components/entry/*` (`EntryField.tsx`), el tipo `location` y «App · No se carga más» en `LifecycleDialogs.tsx`.

**La prueba con Meta** queda en la I1 de la 10 según el [procedimiento](formularios/21-parte-pasos-y-verificar.md#la-prueba-real-con-meta-en-la-i1-de-la-10). El desarrollo local y sus dos hitos usan la API simulada del proveedor para comprobar alta, despacho, normalización y `132018`. La recepción en el teléfono y el código que devuelva Meta quedan pendientes de su corrida real antes de habilitar el envío con documento en producción.

### K1 · Publicar el contrato

El chat del contrato publica las rutas con 501, los permisos, los errores con sus textos y los ejemplos exportados de cada respuesta, también los 400, los 409 y los vacíos.

**Rutas.** Son de `/api/organization/forms`, con `[Access(Access.Business)]` y `[FeatureGate("forms")]`, salvo las de `/api/me`, y cuentan en las cuotas generales. Lo que la spec ya trae se cita.

| Ruta | Permiso | Pide → devuelve | Errores |
| --- | --- | --- | --- |
| `GET /{id}/rules` | `formrules.manage` | como la spec | `Forms.Definition.NotFound` |
| `PUT /{id}/rules` | `formrules.manage`, y `formrecords.read` como dice la parte | `{revision, rules[]}` → `{revision}` | `Forms.Rules.Invalid`, `TooMany`, `PlaceholderInvalid`, `OptionUnavailable`; 403 `RecordsReadRequired`; 409 |
| `GET /{id}/rules/revisions` y `GET /{id}/rules/revisions/{revision}` | `formrules.manage` | `page`, `pageSize` → `PagedResult<{revision, savedAtUtc, savedBy}>`; una, con `rules[]` y `questions[]` | `Forms.Rules.RevisionNotFound` |
| `GET /{id}/rules/options/roles`, `GET /{id}/rules/options/members`, `GET /{id}/rules/options/templates` | `formrules.manage` | `page`, `pageSize`, `search` → `{id, name}` de los roles de organización; `{userId, name}` de los miembros activos; `{id, name, language, documentHeader, variables[{label}]}` de las aprobadas | — |
| `GET /{id}/pdf-design` y `PUT /{id}/pdf-design` | `formrules.manage` | → `{design, revision, organization{name, logoDataUri?, contact?}}`; `{design, revision}` → `{revision}` | `Forms.PdfDesign.Invalid`; 409 |
| `POST /{id}/pdf-design/preview` | `formrules.manage` | `{design}` → PDF de ejemplo en el idioma del pedido, `no-store`; no guarda | `Forms.PdfDesign.Invalid` |
| `GET /pending` | `formapprovals.decide` | como la spec | — |
| `GET /{id}/approvals`, `GET /{id}/approvals/{taskId}` y `GET /{id}/approvals/{taskId}/continuation` | `formapprovals.decide` | como la spec; `direction` es `next` o `previous`, y `limit`, hasta 10 | `Forms.Approval.NotFound` |
| `POST /{id}/records/{recordId}/decision` | `formapprovals.decide` | `{decision: Approve\|Reject, reason?, version}`, `[Idempotent]` → `{version, state}`, `[ResponseVersion("Version")]` | `Forms.Approval.NotFound`, `AlreadyDecided`, `OwnRecord`, `RoleRequired`, `ReasonRequired`, `Forms.Record.ReasonTooLong`; 409 |
| `GET /{id}/records/{recordId}/workflow` | `formrecords.read` | abajo | `Forms.Record.NotFound` |
| `POST /{id}/records/{recordId}/executions/{executionId}/recipients/{recipientId}/retry` y `POST /{id}/records/{recordId}/executions/{executionId}/retry` | `formrules.manage` | `{version}`, `[Idempotent]` → `{version}` | `Forms.Execution.NotRetryable`; 409 |
| `GET /{id}/records/{recordId}/pdf` y `GET /{id}/records/{recordId}/history` | `formrecords.read` | como la spec; el PDF en línea, con `nosniff`, y `documentId?` | `Forms.Record.PdfNotFound`, `NotFound` |
| `GET /{id}/records/{recordId}/correction` | `formrecords.correct` | la carga de la E20 con lo cargado, los ítems, `files[]` con la forma de la E18 y `version` | `Forms.Record.NotCorrectable`, `Superseded`, `AlreadyVoided` |
| `POST /{id}/records/{recordId}/corrections` | `formrecords.correct` | como la spec, con 101 MiB; `keepFileIds[]` son esos `id` | los de la carga, menos `Forms.Entry.Deactivated` y `NotForEmployees` (93); esos tres, `ReasonRequired`, `ReasonTooLong`; 409 |
| `POST /{id}/records/{recordId}/void` | `formrecords.correct` | `{reason, version}` → `{version}` | los mismos, sin los de la carga |
| `GET /{id}/own-records/{recordId}/pdf`, `GET /{id}/own-records/{recordId}/history`, `GET /{id}/own-records/{recordId}/correction`, `POST /{id}/own-records/{recordId}/corrections` y `POST /{id}/own-records/{recordId}/void` | `formrecords.create` | lo mismo, con lo propio | lo ajeno, `Forms.Record.NotFound` |
| `GET /api/me/whatsapp/chats` | `[Access(Consumer)]`, `[FeatureGate("whatsapp")]` | `page`, `pageSize` → la fila de la spec, más `linkId?` y `displayNumber?`. El `linkId` de una fila vinculada sirve para el `DELETE /api/me/whatsapp/conversations/{id}/link` existente | — |
| `POST /api/me/whatsapp/chats/{linkId}/code` y `POST /api/me/whatsapp/chats/{linkId}/link` | lo mismo | `[Idempotent]`; como `…/login-methods/{id}/code` (202 `{resendAfterSeconds}`) y `/verify` (`{code}`), y el segundo devuelve la fila; el código cuenta en el tope diario por cuenta (H10) | `WhatsApp.ChatLink.NotFound` y los de esas rutas, con el 429 y `retryAfter` del tope |

**Concurrencia:** el 409 es `General.ConcurrencyConflict`. Las reglas y el diseño no son `IVersioned`: cada guardado inserta una revisión, la que vio la pantalla se compara bajo el bloqueo de la fila de estado (T7), y guardar sin cambios devuelve la misma.

**`workflow`:** `approval?{taskId, state: Open|Approved|Rejected|Closed, roleName, requestedAtUtc, canDecide, reasonRequired, decidedBy?{name, atUtc}, reason?}`, con `reason` `null` en un rechazo sin motivo (276); cada «Armar el PDF» confirmado suma `documentId`, y un aviso a un rol, `roleName`, el de hoy (267); `activity[{moment: Received|Approval|Approved|Rejected|Corrected|Voided, atUtc, kind, actor?, state: NotApplicable|Pending|InProgress|Done|Failed|Uncertain, failureCode?, canRetry, version, lastRequest?{kind: Retry|RetryRecipient, by, atUtc}, recipients[{id, executionId, kind: Member|Contact|Address, name?, address?, state, failureCode?, review?{by, atUtc}, canRetry, version}]}]`; `pdf?{createdAtUtc}`. Un destinatario suma el estado `Unconfirmed` («Sin confirmar», 240). `canRetry` va con `formrules.manage`: en un destinatario, con `WindowClosed`, `TemplateUnavailable`, `NoConversation`, `SendFailed` o «Sin confirmar» ya revisado; en una acción, con `RoleWithoutMembers` y alguien en el rol, o `Uncertain`.

**Rutas que cambian:** las de la spec, también `unresolvedActions`, `hasUnresolvedActions` y `unresolvedActionCount` (228); en la lista, `status=pendingApproval` y `sort=pending` (264 y 275), y en la planilla, `sort` por `state`, `corrected` y `unresolvedActions` (264). Además, `recordCount`, `lastRecord`, `ownCount` y `lastOwn` toman solo las vigentes sin anular, y de un número corregido, la última corrección; la tarjeta `form` de los mensajes del chat suma `after?{kind: Corrected|Voided, displayNumber}`.

**Puertos:** `StructuredActionMessage(Key, Recipient, Text, Template?(TemplateId, Variables[]), Document?(FileId, FileName))`, `StructuredActionReach(HasChat, WindowOpenUntilUtc?)` y `StructuredActionState(Key, State: Pending|Sent|Failed|Unconfirmed, FailureCode?, ReviewedBy?, ReviewedAtUtc?)`. `Unconfirmed` es el `Uncertain` de la cola y de WhatsApp (base 2); el `Uncertain` de una acción es «En duda» (239), otra cosa.

**Campana**, como `formPublicationFailed` (E14): `formApprovals`, a quien puede decidir, con `{formName, count}`, `link` `/org/formularios/{id}/respuestas?vista=por-aprobar&respuesta={la más vieja}` e `id` `formApprovals:{definitionId}:{count}:{tarea más nueva}`; `ruleNoticeFailed`, a quien tiene `formrules.manage`, con `{displayNumber}`, `link` `…/respuestas/{recordId}/completa` e `id` `ruleNoticeFailed:{recipientId}:{intento}`. Sus textos los arma el front (F4).

**Permisos:** los tres de la spec, con los textos de la §2 de la hoja de ruta y sus áreas en los permisos de un rol (260): `Area.formrules`, «Reglas y PDF» (*Rules and PDF*), y `Area.formapprovals`, «Aprobaciones» (*Approvals*) (257); `formrecords.correct` incluye `formrecords.read`; `<fecha>_SystemRoleFormRulesPermissions.cs` se los da al Dueño (`TenantAdmin`).

**Textos de los errores** (`FormsTexts` y los del módulo WhatsApp, es / en): en la [parte de pasos](formularios/21-parte-pasos-y-verificar.md#textos-de-los-errores); el tipo de cada uno, en la [parte de datos](formularios/21-parte-datos-y-contrato.md#contrato).

**Texto para el chat del Contrato**

```text
Leé AGENTS.md de los dos repos, docs/plans/2026-11-08-etapa-21-reglas-y-aprobacion.md y la spec de la E21 con sus partes. Hacé K0 (confirmá la lista en el código) y K1: publicá exactamente la sección «Contrato» con 501, generá openapi.json y avisale a la Guía para el npm run contracts del front, que no tocás. La prueba real con Meta se registra en la I1 de la 10. Reglas: las de «Forma de trabajo» de este plan.
```

## Back

Aplicá el arnés de `AGENTS.md`. Forms y WhatsApp se hablan por puertos. Cada comportamiento y cada regla de reintento lleva la prueba indicada en la spec.

Los archivos completos de cada tarea están en su fila de la [parte de pasos](formularios/21-parte-pasos-y-verificar.md#pasos).

1. **B1 · Reglas (R: permisos).** `D/Forms/FormRuleSet.cs`, `A/Modules/Forms/Services/FormRuleService.cs`, `FormRulesPolicy.cs`; copiá `FormDefinitionService.cs` [E14]. Pedir aprobación va última y solo al recibir; con aprobación, «Armar el PDF» va solo al aprobar; adjuntar pide un «Armar el PDF» antes, y una plantilla con documento. Guardar toma el bloqueo de las definiciones antes que el de un catálogo y comprueba las opciones (F16 de allá). «Pedir aprobación» suma `submitterMayDecide` y `rejectReasonRequired`, omitidas con su valor por defecto (276). Más: guardar sin cambios.
2. **B2 · Permisos, tablas y migraciones (R: permisos y datos).** `Permissions.cs` y sus resx; las entidades nuevas de `D/Forms/`; `I/Modules/Forms/Persistence/Configurations/`, `<fecha>_FormRules.cs`, `<fecha>_FormRecordCorrections.cs` y la de roles; copiá `20261010203618_SystemRoleAssistantPermissions.cs`. `[FormRecords.Correct] = [FormRecords.Read]` va en `Permissions.Includes`, con el par en `PermissionInclusionsTests` y en la lista «Hoy:» de `docs/rules/permisos.md`, en el mismo commit (260). Las tablas que detecte `FormsPersonalDataPurgeTests` [E12] se inscriben ahí, con su purga o por qué se conservan, como dice su fila de la parte de pasos.
3. **B3 · El motor (R: efectos fuera y aislamiento).** `IFormActionService.cs`, `FormActionService.cs`, `FormActionPlanBuilder.cs`; suma a `FormRecordService.cs` [E14] y a `IMemberDirectoryReader` (E12) `ListRecipientsAsync`, por ids o por rol, con nombre, correo verificado, idioma y zona; copiá `AssistantTurnService.cs`. La captura y la decisión crean sus ejecuciones y encolan la señal en su UoW. El consumidor revalida y deduplica con bloqueo de fila. Los archivos se preparan fuera de la UoW y se enlazan al confirmar. Los envíos usan `IOutbox`. **A quién llega:** a quien la cargó, al chat del contacto o al vinculado del miembro, y sin chat, «No aplica» (89); a una persona o a un rol, al vinculado, y sin él, `NoConversation`. **De allá (T14):** el motor de la parte de la spec, con `FormActionExecution.Unresolved` como regla única de la 228 y el aviso a quien cargó, en `FormActionStallNotifier`, copiado de `FormActionStallService`, con `StallNoticedAtUtc`; `RoleWithoutMembers` cuenta a quien cargó o corrigió solo con «Puede decidir quien cargó» (276).
4. **B4 · El consumidor durable (R: aislamiento).** Registrá el mensaje de la ejecución en `FormsQueuedMessageContributor` y el consumidor tenant en Application, con el molde `FormPublicationExecutionService` y `FormPublicationRunner` (ADR 0076). B3 lo encola en la misma UoW que crea la ejecución. El consumidor valida anillo, módulo, tipo de acción y turno antes del efecto, y continúa `TraceParent` en una actividad sin valores. `FormsModuleActivationObserver` despierta las ejecuciones cuando se habilita el módulo y la red `BackgroundSafetyNetJob` recupera las que perdieron su señal. Las pruebas cubren anillo incorrecto, módulo apagado y reactivación, tipo nuevo para un consumidor anterior, trazas y dos copias.
5. **B5 · Aprobación (R: permisos).** `D/Forms/FormApprovalTask.cs`, `FormApprovalService.cs`; copiá `AssistantConversationService.cs`. El rol es de organización; los de quien decide salen de `IRoleReader.ListOrganizationRoleIdsAsync`. La tarea copia al abrirse las dos casillas de la revisión con que llegó la respuesta (276). Más: decidir con el formulario dado de baja.
6. **B6 · «Por aprobar» (R: permisos).** Suma a `IFormReader.cs` y `FormReader.cs` [E14]; `FormApprovalPendingItems.cs`, `FormApprovalsNotificationSource.cs` y `FormRuleNoticeNotificationSource.cs`; copiá `OrganizationUserPendingItems.cs` y `FormPublicationNotificationSource` [E14]. **«Por resolver»** (228): el filtro `unresolvedActions` va en la función única de filtros, como un `EXISTS`, y `unresolvedActionCount` parte de las ejecuciones por resolver del formulario, por su índice, unidas una vez a las de «Todas». `status=pendingApproval` y `sort=pending` en `FormReader` (264 y 275), con el 403 y el predicado único de la parte de datos; `pending` entra en `SortIndexTests` como proyección sin índice. Más: el 403 en el contrato; uno dado de baja con algo por aprobar.
7. **B7 · Estado y vigentes.** Suma a `FormRecordQueryFilters.cs`, `FormRecordColumnsBuilder.cs` (la columna «Estado»), `FormRecordReader.cs` (`state`, `corrected` y `hasPdf`), `FormRecordSheetBuilder.cs`, `FormDashboardBuilder.cs` y `FormReader.cs` [E15], y a `GET /entry` [E20]. «Estado» es columna fija del Excel. Más: un número corregido da una sola `lastRecord`.
8. **B8 · PDF (R: archivos).** Resuelve KAN-452. Extraé el motor común de PDF de `AssistantExportRenderer` al núcleo de Infrastructure y conservá sus casos de exportación. El adaptador de Formularios arma el contenido sin los valores ocultos (266). `FormPdfDesignService`, preview y `FormPdfRenderer` reutilizan esa pieza. La copia A4 por idioma se registra en `StoredFiles` con `StoredFileWriter`, se confirma tras el commit y `FormRecordDocuments` conserva `FileId` (ADR 0075). Las descargas usan `IStoredFileService` y `IFileUseContributor`. Incluí el logo y fotos WebP por SkiaSharp, horas con `DisplayFormatter` y retención más allá de la ventana de WhatsApp.
9. **B9 · Avisos y WhatsApp (R: Meta y migración).** `IStructuredRecordActionChannel.cs`, su apagado, `WhatsAppStructuredRecordActionChannel.cs`; suma a `WhatsAppOutboundMessage.cs` y `WhatsAppCloudClient.cs`; copiá `WhatsAppReplyIssuer.IssueFileAsync` [E18]. El PDF viaja por `FileId`. Se lee en el alcance de la organización y se sube con `UploadAsync` al despachar. Dentro de las 24 horas va como documento, con `filename` y el texto en `caption` si entra; si no, el texto va antes. Cada aviso de una regla, y el de quien cargó (`FormActionStallNotifier`), se encola con `QueueOptions(OutboxPriority.Notice)`, nunca con `Reply`, aunque copie `WhatsAppReplyIssuer` (H31). El origen «acción de formulario» del mensaje de chat es una columna, con su migración, `<fecha>_WhatsAppChatMessageOrigin.cs`. Lo de la base 2 (K0) no se vuelve a programar; `SendFailed` muestra en «Detalle» los códigos de la ADR 0066 §3. Más: una variable con un salto; 132018; un aviso de una regla sale después de la respuesta del operador en el mismo chat.
10. **B10 · Plantillas con documento (R: Meta y migración).** Suma a `WhatsAppTemplateBase.cs` (`HeaderFormat`), con `<fecha>_WhatsAppTemplateHeader.cs` y `HeaderFormat` nulo en las que ya existen, y a `WhatsAppTemplateClient.cs` (la subida del ejemplo con `WhatsApp:AppId` y el token de la organización). Más: lo que va a Meta; la sincronización trae `documentHeader`.
11. **B11 · Correo con adjunto (R: correo y archivos).** Suma a `EmailMessage.cs` (`Attachments[{FileId, FileName, MediaType}]`), `EmailChannelSender.cs` y `MimeMessageFactory.cs`; `FormEmailActionNotifier.cs`, con `IEmailTemplateRenderer.RenderNoticeAsync` y el asunto de la parte de datos (273); `EmailNotice.cs` suma el encabezado opcional de la organización, que va en lugar del de la aplicación (282), sin contar en los topes de correo (0063); el estado de cada destinatario de un correo, con «Sin confirmar» (0066 §7), se deriva de la cola por su `OutboxMessageId`, como `invitationDelivery`; copiá `IChannelSender.cs`. Más: un archivo que falta; sin página pública, solo el nombre.
12. **B12 · La pregunta «Correo» (R: Meta).** Suma a `FormQuestionType.cs`, `WhatsAppFlowBuilder.cs` (el perfil `flow-static-7.3-r12`, sobre `r11`; lo sellado no cambia), el verificador [E14], `FormRecordCondition.cs` y `FormRecordColumnsBuilder.cs` [E15], `FormConditionEvaluator.cs` y `FormLogicPolicy.cs` [E19] y `FormPdfRenderer.cs`. Más: no entra en el bloque (196).
13. **B13 · Corregir y anular (R: datos, permisos y archivos).** `FormRecordCorrectionService.cs` y `FormRecordVoidService.cs`. Reusa el writer de captura y `FormsEntryUploadSlotAttribute` dentro de una sola UoW, con autorización del corrector y filtros de quien cargó la original. Usa `IDurableIdempotencyContributor` de E20 con el tipo `forms:correction` y reautoriza al reconstruir el `200` con sus cálculos por ítem. El número se mantiene en la versión vigente y el archivo conservado puede vincularse con ambos registros. B2 prepara unicidad por vigente e índices de vínculo por registro y archivo. Pruebas de corte, revocación y conservación de archivos hasta el último vínculo.
14. **B14 · Lo propio y copiar (R: aislamiento).** Suma a las lecturas `own-records` [E20] y a `FormDefinitionCopyCreator.cs` [E17].
15. **B15 · Rutas y contratos (R: permisos).** `P/Modules/Forms/Controllers/BusinessFormRulesController.cs` (reglas, diseño y `retry`), `BusinessFormApprovalsController.cs` (`pending`, `approvals` y `decision`) y `BusinessFormCorrectionsController.cs` (`correction`, `corrections` y `void`); suma `workflow`, `pdf` y `history` a `BusinessFormRecordsController.cs` [E15], y lo propio, a `BusinessFormEntryController.cs` [E20]; `Contracts/*` y `FormsContractContributor.cs`. Más: `RouteIsolationMatrixTests`.
16. **B16 · Baja de cuenta (R: datos).** `FormsAccountDeletionParticipant.cs` conserva la respuesta y la ejecución. Borra dirección y texto de la cuenta y libera los PDF que copiaron su ubicación, incluidas revisiones históricas. El render y el despacho revalidan la procedencia bajo la guarda de baja de E20. Verificá purga, descargas y envíos pendientes.
17. **B17 · El chat en «Mi cuenta» (R: aislamiento, datos y Meta).** Suma a `PersonalWhatsAppService.cs`, `PersonalWhatsAppController.cs`, `WhatsAppConversationLinkWriter.cs` y `WhatsAppErrors.cs`; el código sale por `LoginCodeIssuer.IssueAccountCodeAsync` con `VerifyDestination`, como el de «Cómo entrás» (`LoginMethodIssuer`), y así cuenta en `identity.MessageQuotaBuckets` (`WhatsAppCodeAccount`), nunca en un contador aparte. El vínculo, su migración y lo que se prueba están en la [parte de pasos](formularios/21-parte-pasos-y-verificar.md#el-vínculo-del-chat-b17).
18. **B18 · Acciones del asistente (R: permisos)** ([0068](../decisions/0068-acciones-del-asistente.md) y su [receta](../guides/agregar-una-accion-al-asistente.md)). `A/Modules/Forms/Services/FormRecordActionSource.cs`, registrada en `FormsModule.cs` como `IAssistantActionSource`: `formrecords.void@1` (`RemoveConfirmation`, con `formrecords.correct`), con su pantalla en `AssistantActionScreen` (el detalle de una respuesta, con «Anular» en el ⋮) y su traducción a `AssistantRouteKey`, sus campos y lo que no se declara en la [parte de pasos](formularios/21-parte-pasos-y-verificar.md#acciones-del-asistente); sus textos `Action.*` en `FormsTexts{,.en}.resx` y su escenario en `TestFeatures/AssistantActions/`. Copiá `RoleActionSource.cs`. Tests: los de arquitectura de las acciones y la batería genérica.

**Texto para el chat del Back**

```text
Leé AGENTS.md, docs/plans/2026-11-08-etapa-21-reglas-y-aprobacion.md, la spec de la E21 con sus partes, las decisiones 261 a 264, 266, 267, 270, 275 y 276 de la hoja de ruta y las fichas que cita su «Qué leer». Después de K1, hacé B1 a B18 en orden contra ese contrato, copiando los moldes nombrados; para B18, la ADR 0068 y su receta. No toques el front. La revisión adversarial de las tareas (R) va después, en la revisión de la etapa. Reglas: las de «Forma de trabajo» de este plan.
```

## Front

Siguen los tableros aprobados en v189 (vigentes en v192) y las fichas del front, con i18n, los tipos generados, `shared/format`, las esperas (115) y axe donde cambia una pantalla. Los tests son los de la spec, más lo que se nombra.

1. **F1 · Tipos y llamadas.** `F/src/modules/forms/api/workflow.ts`; copiá la API de la E20.
2. **F2 · «Reglas».** `components/rules/RulesSection.tsx`, la sección, y sus piezas, `lib/rules.ts`; suma «Reglas» a `formTabs.ts` [E14], con `formrules.manage`, y `/org/formularios/:id/reglas` a `registration.ts`; copiá `FRM-Editor-Reglas`, `FRM-Editor-Reglas-Bloque` y sus teléfonos. Textos de «Pedir aprobación» (276): «Puede decidir quien cargó» / "The submitter can decide", con la (i) «Quien cargó o corrigió la respuesta también puede aprobarla o rechazarla.» / "Whoever submitted or corrected the response can also approve or reject it.", y «Exigir motivo al rechazar» / "Require a reason to reject", con «Sin marcar, se puede rechazar sin escribir un motivo.» / "Unchecked, it can be rejected without a reason."
3. **F3 · El diseño del PDF.** `pages/PdfDesignPage.tsx`, en `/org/formularios/:id/pdf` de `registration.ts`, con `formrules.manage`; `components/pdf/PdfPage.tsx`; copiá `FRM-Pdf`.
4. **F4 · «Por aprobar», la campana y los permisos.** Suma a la lista y a `FormRecordsPage.tsx`; a los permisos de `registration.ts`, `formrules.manage`, `formapprovals.decide` y `formrecords.correct`, con sus áreas (257) y `formrecords.correct` incluyendo `formrecords.read` (260), y a `notifications`: «{count} respuestas por aprobar en {formName}» («1 respuesta…») / "{count} responses to approve in {formName}", y «No se pudo mandar el aviso de {displayNumber}» / "The notice for {displayNumber} couldn't be sent". Con «Por resolver (N)», la columna «Reglas», el chip del Excel y «Es cliente» en la cola (228, 226 y 206); «Con algo por aprobar» / "With something to approve" (275), y «1 de 2 por aprobar» / "1 of 2 to approve". Copiá `FRM-Formularios-21`, `FRM-Respuestas-21`, `FRM-Respuestas-Propias-21` y `Campana-21`.
5. **F5 · La decisión y Actividad.** `components/records/Workflow.tsx`; suma a `QuickView.tsx` y `RecordFullPage.tsx`; copiá `FRM-Respuesta-Aprobacion`. Textos: «Sin confirmar» / "Unconfirmed", «En duda» / "Uncertain", «Lo revisó {name} el {at}.» / "{name} reviewed it on {at}.", «{name} pidió reintentar el {at}.» / "{name} asked to retry on {at}.", «Puede que ya le haya llegado. ¿Mandarlo otra vez?» / "It may have already arrived. Send it again?" (un correo «Sin confirmar»), «Sin motivo» / "No reason" (276), «Ver PDF» / "View PDF" y «Bajar PDF» / "Download PDF" (267). Suma a `RecordActivity.tsx` [E15] sus renglones.
6. **F6 · Corregir y anular.** Suma el modo «Corregir» a `RecordForm.tsx` y `lib/recordForm.ts` [E15 y E20], `QuickView.tsx` y `RecordFullPage.tsx`, sin página ni ruta propias (266), y `components/records/VoidDialog.tsx`, con el adaptador de `formrecords.void@1` (B18); «Ya cargado · 86 KB» sale de `size`. Copiá `FRM-Respuesta-Corregir` y `FRM-Respuesta-Anular`. Más: el espacio de traducciones del motivo (18).
7. **F7 · Lo propio, tablero, tarjeta, baja y «Correo».** Suma a `FormRecordsPage.tsx`, `FormDashboard.tsx`, la tarjeta del chat, `LifecycleDialogs.tsx` (conserva la línea de la E20), el editor, `ConditionsEditor.tsx`, `lib/conditions.ts`, `RowsBlockEditor.tsx` [E19] y la carga; copiá `FRM-Respuestas-Propias-21`, `FRM-Tablero-21`, `WA-Chats-Respuesta-21`, `WA-Chats-Avisos`, `FRM-Dar-De-Baja-21`, `FRM-Editor-Baja-21`, `FRM-Editor-21` y `FRM-Cargar-Respuesta-21`.
8. **F8 · «Mi cuenta».** `F/src/modules/whatsapp/personal/components/AccountChatsSection.tsx` y su llamada, en `personal/api/chats.ts`; `account` en `ModuleRegistration` (`F/src/shared/modules/types.ts`), su lectura en `ModuleRegistry.tsx` y su lugar en `AccountPage.tsx`, debajo de «Cómo entrás», con el acceso personal; copiá `Cuenta-21`, `MessagesPage.tsx` y `personal/api/messages.ts`. «Vincular», en el ⋮ de la organización (261), abre el diálogo del código de «Cómo entrás». Más: vincular, y la espera del 429.
9. **F9 · La plantilla con el PDF** (201). «Nueva plantilla» de WhatsApp suma «Encabezado», con «Sin encabezado» o «Documento (el PDF)», debajo de «Tipo», en `templates/components/TemplateDialog.tsx`, con `headerFormat` en `templates/api/templates.ts`; copiá `WA-Plantilla-Nueva-21` y `M-WA-Plantilla-Nueva-21`.

**Texto para el chat del Front**

```text
Leé AGENTS.md del front, ../ArquitecturaBaseMutitenant/docs/plans/2026-11-08-etapa-21-reglas-y-aprobacion.md y la spec de la E21 con sus partes, con las decisiones 261 a 264, 266, 267, 269, 275, 276 y 287 de la hoja de ruta. Esperá K1, corré npm run contracts y hacé F1 a F9 contra los tipos generados y los tableros aprobados de la v189 (vigentes en v192). No toques el lienzo, las specs ni el back. Al cerrar la parte, también npm run build. Reglas: las de «Forma de trabajo» de este plan.
```

## Revisión y cierre

Sin tareas: los hace el conductor ([conducir una etapa](../guides/conducir-una-etapa.md)). La lista de control de la revisión suma los riesgos de la [prueba integral de ArquitecturaBase](../backlog.md#lo-que-vio-la-prueba-integral-de-arquitecturabase): la vista rápida y la pantalla completa cuentan y recorren lo mismo, «1 de 2 por aprobar» (O22); si «Enviada» dice el estado, es el que quedó después de las reglas, también «Por resolver» (O23), y una regla con una opción borrada dice cuál y marca su condición (O41). Al cerrar, `docs/features/formularios.md` y `whatsapp.md` suman su sección, la guía de correos los adjuntos y cada carpeta nueva su `AGENTS.md`.

**Pendiente para la I1 de la E10** (123): «Cómo se cierra» con un número conectado y el almacenamiento, y crear por la API una plantilla con documento.

## Verificación de la etapa

Después de «Código listo», el cierre pasa esta sección a «Verificación de la etapa 21-reglas-y-aprobacion» en el [backlog](../backlog.md).

- **E2E real** (`F/scripts/test-e2e-real-forms.mjs` [E12]): armar las reglas, recibir, aprobar desde la lista y desde «Para resolver», rechazar, corregir en el lugar una aprobada, anular una por aprobar, el PDF, un correo con adjunto en la carpeta de correos y los pasos 10 y 11 de «Cómo se cierra».
- **Recorrido:** `armar-las-reglas` y `aprobar-o-rechazar`, sumados a `F/scripts/recorrido-usuario-forms.mjs` [E12].
- **Galería** (`scripts/capturas/etapa-21.json`): los tableros de la etapa.

## Relación con otras etapas

**Usa de las anteriores:** la lista de K0; de la E11, las plantillas, la ventana de 24 horas, el outbox, `WhatsAppConversationLink` y su escritor, `WhatsAppLinkedMessage`, `PersonalWhatsAppService` y `WA-Plantilla-Nueva`.

**Deja para las siguientes:**
- **tablas:** `FormRuleSets`, `FormPdfDesigns`, `FormApprovalTasks`, `FormActionExecutions`, `FormActionRecipients`, `FormRecordDocuments`; `ActiveRuleSetId` y `ActivePdfDesignId`; `FormRecords.State`, `Version` y lo de corregir y anular;
- **lo demás:** las piezas de B1 a B18 y F1 a F9, el perfil `r12`, la forma de `rules[]` y del diseño, los permisos y la campana del contrato, y el vínculo con `State` (quien lo lea, solo los `Linked`).

## Cambios al contrato


## Para decidir

Nada. La P2 la resolvió la 201 (B10 y F9), y el asunto y los topes del correo de una regla, ArquitecturaBase: lo arma la app (`FormIssueCopyService`) y no cuenta en los topes (su `docs/guides/despliegue.md` y la 0063).
