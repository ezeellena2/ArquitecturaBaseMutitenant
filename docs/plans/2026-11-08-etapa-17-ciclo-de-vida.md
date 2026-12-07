# E17 · Ciclo de vida y copiar · plan ejecutable

**Estado:** pendiente · Spec: `docs/plans/formularios/17-ciclo-de-vida.md`, en un solo archivo. Tableros: los siete, redibujados con el traspaso 18 (262 a 264, 275 y 211) y aprobados el 2026-11-26 (lienzo v187, decisión 286); ninguna tarea espera un tablero. Las decisiones 290 a 292 valen por las piezas compartidas. Contrastado con el código el 2026-12-06 (E14 y E15 verificadas, E16 con el código listo): ver «Qué se verificó al arrancar».

| Parte | Tareas | Estado |
| --- | --- | --- |
| Contrato | K0, K1 | Hecha |
| Back | B1–B13 | Hecha |
| Front | F1–F6 | Hecha |

## Forma de trabajo

Modo rápido ([etapa en paralelo](../guides/etapa-en-paralelo.md) y [ADR 0071](../decisions/0071-conductor-en-carriles.md)): contrato primero; después los carriles del back y el front a la vez; la revisión en paralelo, con los tests enteros y los detectores; los arreglos; la última revisión de código y el cierre. No hay puerta por etapa: el E2E real, la galería y el recorrido van en la verificación de la etapa (abajo), sobre una copia de su corte, mientras se programa la siguiente. Un arreglo corre solo lo que toca. La prueba con Meta queda para la I1 de la 10 (123). La tabla de estado la actualiza el cierre del conductor.

**Reglas de cada chat:** todo en main, sin ramas, worktrees, stash, reset ni push; commits propios con `git commit -- <rutas>`, en español y conventional, con la línea `Tarea: 17-ciclo-de-vida/<id>`; con la app levantada, nadie edita el `src` del front; TDD donde hay lógica. Cada tarea corre su test dirigido y el build (en el front, `tsc -b` y el lint de lo que tocó), con `node scripts/arneses/verificar.mjs` en el back y `node scripts/verificar.mjs` en el front; los tests enteros, los de integración y los de seguridad corren una vez, en la revisión de la etapa. El contrato no cambia sin anotarlo en «Cambios al contrato»; ninguna clave real pasa por vos; al usuario, solo lo de producto, por la Guía.

**Revisión adversarial:** una vez, en la revisión de la etapa, un revisor por cada tema de riesgo de las tareas **(R)**, como dice [AGENTS.md](../../AGENTS.md).

## Qué se verificó al arrancar

| Fila | Qué se encontró | Qué cambia |
| --- | --- | --- |
| [E14], [E15] y [E16] | existen en `main` (2026-12-06): los nombres de K0 están, salvo `FormDefinitionActionSource`, que es nuevo de B13 | K0 los vuelve a confirmar |
| Activar una versión | los dos caminos de `FormPublicationService` (completar, línea 367, y «Salió», línea 422) pasan por `FormPublication.CompleteActivation`, que llama a `FormDefinitionState.Activate`; la publicación pasa por `ActivationPending` (ocho estados) | `Activate` limpia la baja (B1) y B4 registra la reactivación en esas dos UoW |
| `FormStatusFilter` | `All`, `Published` y `Drafts`, en `FormQueryOptions.cs`; el filtro vive en `FormReader.ListRows` | B3 suma `Deactivated`, y `All` pasa a ser los activos; ninguna tarea nombraba la lista |
| [Meta] deprecar | la API de Flows vigente: `POST /{flow-id}/deprecate` → `{success: true}`; un Flow `DEPRECATED` no se manda, no se abre ni vuelve | confirma la spec: sin sesiones vigentes; «ya deprecado» se confirma con `GET /{flow-id}`. La prueba real va a la I1 de la 10 |
| `WhatsAppFlowClient.VerifyAsync` [E14] | ya lee el Flow por id con su estado (`DEPRECATED` o `BLOCKED` dan `DefinitiveFailure`) | B10 no suma una segunda lectura: saca la consulta del estado a una pieza que usan `VerifyAsync` y la deprecación (`DuplicateCodeTests`) |
| #51 | `TenantContext.Enter` deja `TenantKind` en nulo y falla con una transacción abierta | el worker escribe solo filas `ITenantOwned`: alcanza `TenantJobRunner`; el módulo lo pregunta `WhatsAppModulePolicy` |
| `TenantJobRunner.RunAsync` | ya aísla fallas: cada organización va en su `try/catch` con `ExceptionLog.Write` | B11 no suma el suyo; el test de una organización con falla queda |
| Catálogo de capacidades (KAN-335, [0074](../decisions/0074-ia-integral-reportes-y-mcp.md)) | existen `IReadCapabilitySource` e `IReportDatasetSource`; Formularios todavía no declara lecturas (las suma el bloque ia de la E14, sin escribir) y el MCP (KAN-341) no está | B13 queda con las dos acciones; las lecturas de formularios van en el bloque `e14/ia`, que aprobó el usuario el 2026-12-03, y nacen con «Dados de baja» y el ciclo de vida |
| `IWhatsAppChannelReader.ListOrganizationIdsAsync` | lista solo números vigentes; desconectar conserva `EncryptedToken` | B11 suma una lista que incluye los desconectados |
| Borrado lógico | `ISoftDeletable`, el filtro `SoftDelete` y `SoftDeleteInterceptor`; `QueryFilterBypassTests` deja omitir solo ese filtro | `FormDefinition` se borra con `Remove`; lo borrado se lee con `IgnoreQueryFilters(["SoftDelete"])` |
| Auditoría | `IAuditLog.Record` y `AuditAction` (`Created`, `Updated`, `Deleted`, `Restored`, `Custom`) | la baja y la reactivación van con `Updated` y su `AuditSummary` |
| Worker de modelo | `WhatsAppBroadcastWorker`: `PeriodicWorker` de un minuto, apagado sin `ProcessInboundInBackground` | B11 lo copia |

## Contrato

### K0 · Lo que dejó la etapa anterior

El chat del contrato confirma esta lista cerrada contra el código. Lo que difiera va a «Cambios al contrato» antes de programar.

- **Base de la 12:** `ConfirmDialog` con el foco en «Cancelar» (F13), `RowAction.disabledReason` (F10), los botones que trabajan (F1) y `PageLoading` (F12). De su segunda parte (214), el motivo de `RowAction.disabledReason` y de `Button.disabledReason` se abre con un clic o un toque, también en la hoja del teléfono (211), y una confirmación dice en una frase lo que se afecta (213); la pieza `Picker` (262) y el orden por columnas (264).
- **Base de la 12, segunda parte:** el control del anillo de claves (B15, `IKeyRingReadiness`).
- **Costuras** (0069): `WhatsAppModulePolicy`, con la regla de `TenantFeatureRow.IsModuleEnabled`, y `WhatsAppModuleOffKeepsDataTests`.
- **Acciones del asistente** (0068): `IAssistantActionSource`, `AssistantActionScreen` con su traducción a `AssistantRouteKey` en `AssistantActionScreenRoutes.RouteOf`, `AssistantActionDeclarationTests`, `AssistantActionContractTests` con `TestFeatures/AssistantActions/`, `RoleActionSource` y, en el front, `useAssistantProposal` en `src/shared/assistant-actions/`.
- **E12 y E13:** `FormCatalogFiltersPolicy.cs` y `FormCatalogService`, con `Forms.Catalog.ItemInUse`; `FormsPersonalDataPurgeTests`.
- **E14, back:** `FormDefinition` (`IAuditable`, `IVersioned`, `UniqueKeys.FormPrefix`); `FormDefinitionState` (`ActiveVersionId`, `PrefixLockedAtUtc`, `LastRecordNumber`, `Activate`); `FormVersion`; `FormPublication`, con sus ocho estados y `UniqueKeys.FormPublicationOpen`; `FormDefinitionErrors` (`NotFound`, `PrefixTaken`, `PrefixInvalid`), `Forms.Publication.InProgress` y `NothingToPublish`; `FormDefinitionService`; `FormPublicationService` (`CheckAsync`, `CompleteAsync`, `ResolveAsync` y `DiscardAsync`, con `POST …/publications/{publicationId}/discard`, 225); `FormVersionCreator`, `FormPrefixResolver`, `FormStructuredSource` y `FormReader`; los puertos `IStructuredFormSource` e `IStructuredFormChannel`, con sus apagados en `I/StructuredData/`; `WhatsAppFlowBinding` (`State`, `WabaId`, `MetaFlowId`, `VersionId`); `WhatsAppFlowSession` (`State`, `ExpiresAtUtc`, `VersionId` y `ResponseMessageId`, que se fija al recibir); `IWhatsAppFlowPublicationService`, `WhatsAppFlowClient` y `WhatsAppStructuredFormChannel`; `BusinessFormsController`, `FormsContractContributor` y `FormsTexts{,.en}.resx`; los permisos `forms.read`, `forms.manage` y `forms.publish`; en los catálogos, `FieldInUse` (con `forms[]`), `usedByCount`, `usedIn` y la advertencia al dar de baja.
- **E14, front:** en `src/modules/forms/`, `api/`, `FormsPage.tsx`, `FormPage.tsx` con `formTabs.ts`, `FormEditorPage.tsx`, `PublicationBand.tsx` y `PublishDialog.tsx`; en `src/modules/whatsapp/chats/`, `SendFormDialog.tsx`.
- **E15:** `GET /` con `recordCount?` y `lastRecord?`, `GET /overview`, una sola función de filtros de la lista en `FormReader` y las pestañas del formulario.
- **E16:** `questions[].recipientFilters` en el borrador; `FormPersonDataReader`, que lee el uso de un dato y su «Lo usan»; `Forms.PersonData.InUse`; `FieldInUse` con `uses`, e `ItemInUse` con `uses: forms` y `uses: people`.
- **Las consultas de valores** de la E14 a la E16 van siempre con la definición de su respuesta, nunca solo por `FieldId`: copiar repite los `FieldId`.

### Rutas

Todas en `/api/organization/forms`, con `[Access(Access.Business)]`, `[FeatureGate("forms")]` y las cuotas generales, en `BusinessFormsController` y `FormsContractContributor.cs`.

| Método y ruta | Permiso | Pide → devuelve | Errores |
| --- | --- | --- | --- |
| GET `/{id}/lifecycle` | `forms.read` | → 200 `{openSends, lastExpiresAtUtc?, recordCount?, retirement?{state, deprecatedAtUtc?}}` | 404 `Forms.Definition.NotFound` |
| POST `/{id}/deactivation` | `forms.publish` | sin cuerpo, sin `version` ni `[Idempotent]`: lo protege el estado → 200 `{deactivatedAtUtc}` | 409 `Forms.Definition.AlreadyDeactivated`, `NotPublished` y `Forms.Publication.InProgress`; 404 |
| DELETE `/{id}?version=` | `forms.manage` | → 204 | 400 sin `version`; 409 `Forms.Definition.HasRecords`, `HasOpenSends`, `Forms.Publication.InProgress` y `General.ConcurrencyConflict`; 404 |
| GET `/{id}/copy-proposal` | `forms.manage` | → 200 `{name, prefix}` | 404 |
| POST `/{id}/copies` | `forms.manage` | `{name, prefix}`, con `[Idempotent]` → 201 `FormDetailResponse` + Location | 400 `Forms.Definition.PrefixInvalid` (`prefix`) y el nombre (`name`); 409 `PrefixTaken`; 404 |

**Rutas que cambian:**

| Ruta | Qué suma |
| --- | --- |
| GET `/` y `/filter-counts` | `status` suma `deactivated`, y `all` son los activos; `filter-counts` suma `deactivated`, para el resumen (262); `sort=status` pone los dados de baja al final (264). Cada fila suma `deactivatedAtUtc?` y `hasRecords`; una publicada o dada de baja, `openSends`, y una dada de baja, `retirement?` |
| GET `/overview` | `status` (`active` por omisión o `deactivated`); cada fila suma `deactivatedAtUtc?` |
| GET `/{id}` | `deactivated?{byName, atUtc}`, `hasRecords` y `retirement?` |
| POST `/{id}/publication-checks` | sobre un dado de baja, sin `NothingToPublish`; suma `nextRecordNumber`, armado como `displayNumber` (`REL-000013`) |
| POST `/{id}/publications` | sobre un dado de baja, reactiva: sella una versión nueva aunque el borrador no cambie |
| GET `/{id}/publications/{publicationId}` | sin cambios: reactivar se sigue igual |

- `openSends` cuenta las sesiones `Pending` vigentes y las que recibieron su respuesta a tiempo sin capturarla; `lastExpiresAtUtc` es el vencimiento más lejano.
- `recordCount` es `null` sin `formrecords.read`, y `hasRecords` es `LastRecordNumber > 0`.
- `retirement` viene solo con un dado de baja, sobre todas sus versiones con Flow: `Pending`, `Uncertain`, `Deprecated` o `NeedsAttention`, y prima `NeedsAttention`, después `Uncertain` y después `Pending`. Es `null` si nunca tuvo un Flow.
- `byName` sale del lector de miembros; sin dato, «Persona sin información».

**Puertos:** `FilterRetiredAsync` y `GetRetirementAsync`, con `StructuredRetirementState`, tal como en la sección «Contrato» de la spec. Se leen fuera de toda transacción. Sin WhatsApp, la lista vacía; sin Forms, ninguna versión retirada.

**Errores**, en `Domain/Forms/FormDefinitionErrors.cs`, con sus textos en `FormsTexts{,.en}.resx`:

| Código | Tipo | es | en |
| --- | --- | --- | --- |
| `Forms.Definition.AlreadyDeactivated` | Conflict | Este formulario ya está dado de baja. | This form is already deactivated. |
| `Forms.Definition.NotPublished` | Conflict | Este formulario no tiene una versión publicada. | This form has no published version. |
| `Forms.Definition.HasRecords` | Conflict | Tiene respuestas y no se puede borrar. | It has responses and can't be deleted. |
| `Forms.Definition.HasOpenSends` | Conflict | Tiene envíos abiertos y no se puede borrar. | It has open sends and can't be deleted. |

Un formulario borrado responde `Forms.Definition.NotFound`. Copiar usa `PrefixTaken` y `PrefixInvalid` de la E14.

**Permisos:** ninguno nuevo. `forms.manage` dice «Crear y editar formularios en la pestaña «Diseño», copiarlos y borrarlos.» («Create and edit forms in the Design tab, copy them and delete them.»), y `forms.publish`, «Publicar un formulario en WhatsApp, darlo de baja y reactivarlo.» («Publish a form on WhatsApp, deactivate it and reactivate it.»).

### K1 · Publicar el contrato

El Back publica con 501 lo de esta sección y genera `docs/contracts/openapi.json`; declara también los dos puertos, `FilterRetiredAsync` y `GetRetirementAsync`, con `StructuredRetirementState` y sus apagados en vacío, así B5 y B9 no esperan a B12 ni a B7 (B5 prueba «con envíos» con un doble hasta B12); el Front corre `npm run contracts` y no escribe tipos a mano. Los ejemplos reales salen en B12.

**Texto para el chat del Contrato**

```text
Leé AGENTS.md, este plan y la spec docs/plans/formularios/17-ciclo-de-vida.md. Primero K0: confirmá contra el código cada nombre de la lista; lo que difiera anotalo en «Cambios al contrato» y avisá a la Guía antes de seguir. Después K1: publicá con 501 las rutas, los DTO, los errores con sus textos es/en y los textos de los permisos de «Contrato»; generá openapi.json y avisá para que el front corra npm run contracts. No programes la lógica ni toques el front. Reglas: las de «Forma de trabajo» de este plan.
```

## Back

Todas aplican Result y ProblemDetails, `OperationLog.RunAsync`, `[LoggerMessage]`, `TimeProvider`, resources es/en, una UoW por escritura, RLS y «Dar de baja», «Reactivar» y «Borrar», nunca «Eliminar». Ningún módulo llama al otro adentro de su transacción.

1. **B1 · Dominio, columnas y textos (R: datos, migración).** Suma a `D/Forms/FormDefinition.cs` (`ISoftDeletable`), a `FormDefinitionState.cs` (`Deactivate(usuario, ahora)`; `Activate` limpia la baja) y a `FormDefinitionErrors.cs`; suma a `D/WhatsApp/WhatsAppFlowBinding.cs` las columnas de la spec. Suma a `FormDefinitionConfiguration.cs` y `FormDefinitionStateConfiguration.cs` [E14], en `I/Modules/Forms/Persistence/Configurations/`, y a la de los bindings; la migración `<fecha>_FormLifecycle.cs`, aditiva, con la excepción de la 0060 de la spec anotada y el índice parcial `(TenantId, DeprecationNextCheckAtUtc)` sobre lo publicado sin deprecar; `Permissions{,.en}.resx`; `AuditSummary.FormDefinition.Deactivated` y `.Reactivated` en `Audit{,.en}.resx`. Copiá `D/Assistant/AssistantOrganizationSettings.cs` y `20261010011328_AssistantModule.cs`. Tests: las transiciones; el prefijo de un borrado sigue ocupado; la migración hacia atrás; `PermissionTextsTests` y `ResourceParityTests`; `FormDefinitionStates` entra en `FormsPersonalDataPurgeTests` [E12] por `DeactivatedByUserId`: se conserva como la autoría, como los `*ByUserId` de la E14, y `byName` dice «Persona sin información» si la cuenta ya no tiene nombre.
2. **B2 · Un solo filtro de disponibilidad (R: lo que sale a WhatsApp).** `A/Modules/Forms/Services/FormAvailabilityPolicy.cs` decide en memoria: versión activa y sin baja. El mismo filtro en SQL es privado del reader, en `I/Modules/Forms/Persistence/Readers/FormAvailabilityQueryFilters.cs`, como `FormRecordQueryFilters` [E15], porque Application no expone expresiones ([capas-y-flujo](../rules/capas-y-flujo.md)); lo usan `ListSendableAsync` y `FindSendableAsync` de `FormStructuredSource.cs`, por `IFormReader.cs`. Lo borrado lo saca el filtro `SoftDelete`. Copiá `FormCatalogFiltersPolicy.cs`. Tests: la política y el filtro dan lo mismo; uno dado de baja y uno borrado no se ofrecen ni se encuentran; la respuesta a un envío abierto de un dado de baja se guarda con su número; la de uno borrado queda `Rejected` con `Forms.Definition.NotFound`.
3. **B3 · Dar de baja.** `DeactivateAsync` en `IFormDefinitionService` y `FormDefinitionService.cs`, en una UoW: bloqueo de la fila de estado, publicación abierta (`InProgress`), versión activa (`NotPublished`), ya dada de baja (`AlreadyDeactivated`), `Deactivate` e `IAuditLog.Record`. No escribe la fila del borrador. Suma también lo de Forms en las lecturas: en `FormQueryOptions.cs`, `FormStatusFilter.Deactivated` (y `All` son los activos); en `FormReader.cs` (`ListRows`, la única función de filtros de la E15), el filtro, `filter-counts` con `deactivated`, `sort=status` con los dados de baja al final (264), y en cada fila y en `GET /{id}`, `deactivatedAtUtc`, `deactivated{byName, atUtc}` y `hasRecords`; `GET /overview` suma `status`. Copiá `FormPublicationService.cs` y, para la lista, lo que dejó la E15 en `FormReader.cs`. Tests: con una publicación abierta; dos a la vez, y la segunda da `AlreadyDeactivated`; quien edita el borrador guarda sin 409; la entrada de auditoría; los filtros, los conteos y el orden de la lista y de `overview`.
4. **B4 · Reactivar.** Suma a `FormPublicationService.cs` y a `FormVersionCreator.cs`. Sobre un dado de baja, `publication-checks` no da `NothingToPublish` y suma `nextRecordNumber`, y `publications` sella una versión nueva aunque el borrador no cambie. La UoW que activa la versión, en `CompleteAsync` con `Published` y en «Salió» de `ResolveAsync`, limpia la baja y registra la reactivación; `Failed`, «No salió» y «Descartar esta publicación» (225) la dejan dada de baja. Copiá esos mismos. Tests: sin cambios publica igual; sigue de baja hasta confirmar; «Salió» también la confirma; si falla o se descarta, sigue de baja; la respuesta siguiente es `LastRecordNumber + 1`.
5. **B5 · Borrar (R: datos).** `DeleteAsync` en `FormDefinitionService.cs`. Fuera de la UoW, `GetRetirementAsync` con todas sus versiones: con `OpenSends`, `HasOpenSends`. En la UoW: bloqueo de la fila de estado, `version` (`General.ConcurrencyConflict`), `HasRecords`, publicación abierta (`InProgress`) y `Remove`, que el interceptor vuelve lógico. Los lectores de usos (`usedByCount`, `usedIn` y `FieldInUse`, `ItemInUse` con `uses: forms`, `Forms.PersonData.InUse`, «Lo usan» del catálogo y del dato, y la advertencia al dar de baja un catálogo) unen la definición, así el filtro saca lo borrado; un dado de baja sigue contando. Copiá `FormPublicationService.cs`. Tests: con respuestas, con envíos y con publicación; un borrador y un publicado; un test por lector; un envío que se cruza con el borrado queda `Rejected`, a la vista.
6. **B6 · Copiar (R: datos).** `A/Modules/Forms/Services/FormDefinitionCopyCreator.cs`; suma a `FormPrefixResolver.cs` y a `FormDefinitionService.cs` (`ProposeCopyAsync` y `CopyAsync`). La propuesta es «<nombre> (copia)» en la cultura del pedido, cortado con «…» para entrar en 80, y el primer prefijo libre desde el original (`VIS2`, `VIS3`…), contando los borrados. Copiar valida afuera; en la UoW crea la definición con el borrador idéntico (identidades, catálogos, presentación, filtros por destinatario, títulos, para quién es y botón), sin versiones, publicaciones ni respuestas, y su fila de estado en cero; el choque del índice es `PrefixTaken`. Copiá `FormVersionCreator.cs`. Tests: identidades, catálogos, presentación y filtros iguales; prefijo ocupado; idempotencia; de un dado de baja; sin versiones ni respuestas; dos formularios con los mismos `FieldId` no se mezclan en la planilla, los conteos, el tablero ni `ItemInUse`.
7. **B7 · Las versiones que ya no se usan (R: Meta).** `FilterRetiredAsync` en `FormStructuredSource.cs`, con su lectura en `IFormReader.cs`: las reemplazadas, la de una publicación `Failed` y todas las de un dado de baja o un borrado, nunca la activa y nada de un formulario con una publicación abierta. Copiá `FormStructuredSource.cs`. Tests: reemplazada, `Failed`, de baja y borrada; la activa no; una publicación abierta suspende la respuesta.
8. **B8 · El binding.** Suma a `D/WhatsApp/WhatsAppFlowBinding.cs` `MarkRetired` (`Pending`), `ReserveDeprecation` (`InFlight`, con el turno siguiente y su reserva), `CompleteDeprecation(turno, resultado)` y `ExpireDeprecationLease` (un `InFlight` vencido pasa a `Uncertain`). Cada rechazo suma `DeprecationFailureCount` y espera 5, 15 y 30 minutos; el cuarto deja `NeedsAttention`. `D/WhatsApp/WhatsAppErrors.cs` suma `WhatsApp.FlowBinding.StaleFence`. Copiá las transiciones de publicación del binding [E14]. Tests: un turno viejo no escribe; el `InFlight` vencido; los cuatro intentos y sus tres esperas.
9. **B9 · La deprecación, en fases (R: Meta).** `A/Modules/WhatsApp/Interfaces/Services/IWhatsAppFlowDeprecationService.cs` y `Services/WhatsAppFlowDeprecationService.cs`, cada fase con su UoW:
   1. `MarkRetiredAsync`: los bindings publicados, sin deprecar y con la mirada vencida se le preguntan a Forms fuera de la UoW; los retirados pasan a `Pending` y los demás se vuelven a mirar a los 15 minutos;
   2. `ReserveAsync`: bajo el bloqueo del binding, con sesiones vigentes o respuestas a tiempo sin capturar, la mirada siguiente es el último vencimiento; si no, `InFlight`;
   3. fuera de la UoW, el cliente llama a Meta con el token de un número de esa WABA. Lo incierto se consulta por id, nombre y WABA antes de repetir;
   4. `CompleteAsync` guarda el resultado con su turno.

   Sin un número de esa WABA con token, es un rechazo. Copiá `IWhatsAppFlowPublicationService.cs`. Tests: sesión vigente; respuesta a tiempo sin capturar; otra WABA; sin token; rotar el token no cambia la identidad; los Flows de una publicación descartada (225) se retiran.
10. **B10 · Meta (R: Meta).** Suma a `I/Modules/WhatsApp/WhatsAppFlowClient.cs` `DeprecateAsync` (`POST /{flow-id}/deprecate`) y la consulta por id, nombre y WABA (`GET /{flow-id}?fields=id,name,status,whatsapp_business_account`) sacando a una pieza propia la lectura del estado que ya hace `VerifyAsync` [E14], que la usa también: no se escribe una segunda. Un 2xx con `success` es definitivo; todo 4xx se consulta, y `DEPRECATED` es éxito y otro estado, un rechazo; 5xx, 429, timeout y cuerpo ilegible son inciertos. Copiá el mismo cliente. Tests: 2xx, 4xx, 5xx, 429, timeout, cuerpo ilegible y «ya deprecado»; un 4xx nunca se repite sin consultar (lección 1).
11. **B11 · El worker (R: aislamiento, trabajo de fondo por organización).** `I/Modules/WhatsApp/WhatsAppFlowDeprecationWorker.cs`, cada minuto: lista las organizaciones con un número, también desconectado (`ListOrganizationIdsWithNumbersAsync`, en `IWhatsAppChannelReader`), y en cada una corre las fases con `TenantJobRunner.RunAsync`, que ya aísla la falla de cada organización, sin `ExecutionActor`; el servicio salta la organización con `whatsapp` apagado (`WhatsAppModulePolicy`, 0069). Recibe `IEnumerable<IKeyRingReadiness>` y, como `WhatsAppBroadcastWorker`, no toma nada en la vuelta si uno dice que no (0064 §11), porque abre el token. Copiá `WhatsAppBroadcastWorker.cs` y `TenantJobRunner.cs`. Tests: una organización con falla no frena a las demás; con el reloj de prueba, al vencer el último envío se depreca; dos workers a la vez llaman una sola vez; con `whatsapp` apagado no llama a Meta, y al prenderlo depreca (un binding pendiente en `WhatsAppModuleOffKeepsDataTests`); una copia con otro anillo no toma nada (copia `AiKeyRingWhatsAppInboundTests`).
12. **B12 · Rutas, puertos y ejemplos (R: permisos).** Suma a `P/Modules/Forms/Controllers/BusinessFormsController.cs`, `Contracts/CopyFormHttpRequest.cs`, `FormsContractContributor.cs`, `I/StructuredData/DisabledStructuredFormSource.cs` y `DisabledStructuredFormChannel.cs` y `GetRetirementAsync` en `WhatsAppStructuredFormChannel.cs`; con ese puerto, leído fuera de toda transacción, `FormDefinitionService` suma `openSends` y `retirement` a las filas de la lista y a `GET /{id}`, y arma `GET /{id}/lifecycle`. Copiá esos mismos [E14]. Tests: cada ruta con 401, 403, feature apagada = 404, 400 y 409; los dos permisos; `sort=status` con los dados de baja al final (264); aislamiento en `Modules/Forms/RouteIsolationMatrixTests.cs`; `ExplicitRouteInventoryTests` y `VersionedContractTests`; un formulario borrado no rompe ninguna lectura (lección 2); los ejemplos exportados de una corrida real, con cada estado de `retirement`.
13. **B13 · Acciones del asistente (R: permisos)** ([0068](../decisions/0068-acciones-del-asistente.md) y su [receta](../guides/agregar-una-accion-al-asistente.md)). `A/Modules/Forms/Services/FormDefinitionActionSource.cs`, nueva (la E14 no declara acciones), registrada en `FormsModule.cs`, con `forms.deactivate@1` (`Dialog`, `FRM-Dar-De-Baja`, con `forms.publish`) y `forms.remove@1` (`RemoveConfirmation`, con `forms.manage`), con su efecto en WhatsApp declarado y sus pantallas en `AssistantActionScreen` y su traducción en `AssistantActionScreenRoutes.RouteOf`; sus textos `Action.*` en `FormsTexts{,.en}.resx` y su escenario en `TestFeatures/AssistantActions/`. Copiar no es una acción (nace en borrador, 0057), y reactivar es publicar, que no se declara: la IA nunca publica (0057). Copiá `RoleActionSource.cs`. Tests: los de arquitectura de las acciones y la batería genérica.

**Texto para el chat del Back**

```text
Leé AGENTS.md, este plan, la spec docs/plans/formularios/17-ciclo-de-vida.md, las decisiones 264 y 270 de la hoja de ruta y las fichas de su «Qué leer». Después de K1, hacé B1 a B13 en orden, contra ese contrato, copiando los moldes de cada tarea; Forms y WhatsApp, solo por los puertos, y nada de Meta adentro de una UoW; la revisión adversarial de las tareas (R) va después, en la revisión de la etapa. No toques el front ni edites la tabla de estado. Reglas: las de «Forma de trabajo» de este plan.
```

## Front

Las tareas siguen los tableros aprobados en la v187 y las fichas de UI, formatos, formularios, listados y accesibilidad, con i18n en es y en, los tipos generados y axe donde cambia una pantalla.

1. **F1 · Tipos y llamadas.** Suma a `src/modules/forms/api/forms.ts` [E14] las rutas nuevas y las que cambian. Copiá la API de la E16. Tests: zod estricto con los ejemplos de B12.
2. **F2 · La lista.** Suma a `FormsPage.tsx` [E14 y E15]: «Dados de baja» en «Estado», la pieza con su botón y sin cantidades (262), y al ordenar por el estado, los dados de baja al final (264); «De baja · versión 2» en «En WhatsApp» con su ⓘ, y el ⋮ por estado y permiso (Editar o Ver, Copiar, Dar de baja, Reactivar y Borrar). Lo que no se puede usar queda grisado con su motivo (43): Borrar con respuestas, «Tiene respuestas y no se puede borrar.» (132), o con envíos abiertos, «Tiene envíos abiertos y no se puede borrar.» (lo decidió la Guía, por la 43 y la 132); Dar de baja mientras se publica, «Se está publicando la versión 4.». «Reactivar» lleva al formulario y abre ahí su diálogo (131). Quien solo ve respuestas filtra Activos y Dados de baja. Copiá `FRM-Formularios-17` y `M-FRM-Formularios-17`. Tests: las acciones por estado y permiso; sus motivos, que en la hoja del teléfono se abren con un toque sobre la opción, sin texto debajo (211); adónde lleva «Reactivar»; quien solo ve respuestas; axe.
3. **F3 · Los diálogos.** `components/LifecycleDialogs.tsx`: «Dar de baja «…»», que lee `lifecycle` al abrir, en dos columnas, «Deja de pasar» y «Se conserva», cada una una lista de líneas, con los envíos abiertos en «Se conserva» y debajo lo que pasa en WhatsApp, con y sin envíos abiertos (213); «¿Borrar «…»?», en una frase, con la línea de WhatsApp si llegó a publicarse y la franja si cambió la situación. Reactivar es `PublishDialog.tsx` [E14] con «Próxima respuesta» y «Reactivar con la versión N» (131). Si no se sabe si salió, relee sin pisar nada (43); el error queda en el diálogo, y el foco, en «Cancelar» (161). Copiá `FRM-Dar-De-Baja` y `FRM-Reactivar-Eliminar`. Tests: los estados de los tableros; releer después de un corte; el error en el diálogo; el foco; axe.
4. **F4 · Copiar.** `components/CopyFormDialog.tsx`: lee `copy-proposal` al abrir; nombre y prefijo con sus ⓘ; `PrefixTaken` en su campo; «Copiando…»; al terminar abre el editor de la copia. Una clave de idempotencia por diálogo, que se conserva al reintentar, y la mutación no deja el nombre en la caché de mutaciones (lección 4). Copiá `FRM-Copiar`. Tests: sin nombre; prefijo ocupado; reintento con la misma clave; abre el editor; la caché de mutaciones, vacía.
5. **F5 · El formulario dado de baja.** Suma a `FormEditorPage.tsx` y `PublicationBand.tsx` [E14]: «De baja · versión 2» con su ⓘ, que dice la baja en una frase y lo que pasa en WhatsApp (175); «Sin confirmar en WhatsApp» y «No se pudo deprecar en WhatsApp» al lado; «Reactivar» en lugar de «Publicar», con el motivo cuando está apagado, y al reactivar, la etiqueta y las acciones de la publicación de la E14 (175 y 186), con «Descartar esta publicación», que confirma con su texto propio, «¿Descartar la publicación de la versión N?» y «El formulario sigue de baja y se retiran sus Flows de WhatsApp.» (225); el ⋮ con Copiar y Borrar. Con `Pending` y sin envíos abiertos, la ⓘ dice «No hay envíos abiertos: se deprecan ahora sus Flows.», el texto de `FRM-Dar-De-Baja`. Se edita y se guarda como siempre. Dar de baja, borrar, copiar y reactivar invalidan la lista, el formulario y los formularios de `SendFormDialog.tsx` (lección 3). Copiá `FRM-Editor-Baja` y `M-FRM-Editor-Baja`. Tests: los cuatro estados de WhatsApp; cada estado de la publicación al reactivar y el motivo de «Reactivar» apagado (175); descartar al reactivar, con su texto; el motivo de «Borrar» apagado, con un toque en el teléfono (211); editar y guardar; la invalidación.
6. **F6 · Las propuestas del asistente (B13).** `useAssistantProposal` en `LifecycleDialogs.tsx`, para dar de baja y borrar. Copiá el adaptador de Roles. Tests: todo lo propuesto se ve, y se manda lo que se ve.

**Texto para el chat del Front**

```text
Leé AGENTS.md del front, este plan y la spec ../ArquitecturaBaseMutitenant/docs/plans/formularios/17-ciclo-de-vida.md, con las decisiones 261 a 264, 269 y 275 de la hoja de ruta. Esperá K1, corré npm run contracts y hacé F1 a F6 contra los tipos generados, copiando los tableros de cada tarea, los aprobados en la v187 (si a uno le falta un estado, seguí y avisale a la Guía), con i18n, shared/ui y TanStack Query, y «Dar de baja», «Reactivar» y «Borrar», nunca «Eliminar». No toques el lienzo, las specs ni el back, ni edites la tabla de estado. Reglas: las de «Forma de trabajo» de este plan.
```

## Revisión y cierre

Sin tareas: los hace el conductor ([conducir una etapa](../guides/conducir-una-etapa.md)). Al cerrar, `docs/features/formularios.md` suma la sección, `docs/features/whatsapp.md` la deprecación, y el `AGENTS.md` de `Infrastructure/Modules/WhatsApp` nombra el worker.

**Meta, pendiente para la I1 de la 10.** Con el número de una organización de prueba y el tiempo para contestar en 1 hora, en su Configuración de WhatsApp (270), los cuatro pasos de «Cómo se cierra» de la spec. El usuario hace lo que pide su cuenta, con los pasos clic por clic; nadie maneja su PC ni pega secretos.

## Verificación de la etapa

Lo que recorre la verificación de esta etapa, el segundo hito, después del código listo ([conducir una etapa](../guides/conducir-una-etapa.md)). Cuando el cierre retira el plan, esta sección pasa a `docs/backlog.md`, a «Verificación de la etapa 17-ciclo-de-vida».

- **E2E real,** con el canal de prueba de la E14: dar de baja con un envío abierto y responderlo; reactivar, con versión nueva y el número siguiente; borrar un borrador y un publicado sin respuestas; copiar uno con un catálogo y un filtro, y publicar la copia.
- **Recorrido:** `dar-de-baja-y-reactivar`, y copiar un formulario con un catálogo y un filtro.
- **Galería** (`F/scripts/capturas/etapa-17.json`), a 1440, 390 y 320: solo `FRM-Formularios-17`, `M-FRM-Formularios-17`, `FRM-Editor-Baja`, `M-FRM-Editor-Baja`, `FRM-Dar-De-Baja`, `FRM-Reactivar-Eliminar` y `FRM-Copiar`.
- El retiro del módulo no corresponde: va con la E14, y esta etapa no cambia la composición.

## Relación con otras etapas

**Usa de las anteriores:**
- **E11:** `WhatsAppChannels` (`WabaId`, `EncryptedToken`), `IWhatsAppChannelReader`, `TenantJobRunner`, `PeriodicWorker` y `WhatsAppBroadcastWorker`.
- **E12 a E16:** los nombres de K0.

**Deja para las siguientes:**
- `FormAvailabilityPolicy`, el único filtro de disponibilidad, con su par privado del reader, `FormAvailabilityQueryFilters`, y `FormDefinitionCopyCreator`.
- `FilterRetiredAsync`, `GetRetirementAsync` y `StructuredRetirementState`; `IWhatsAppFlowDeprecationService` y `WhatsAppFlowDeprecationWorker`.
- `FormDefinitionStates.DeactivatedAtUtc` y `DeactivatedByUserId`, `FormDefinitions.IsDeleted` y las columnas `Deprecation*` de `WhatsAppFlowBindings`.
- Las rutas `lifecycle`, `deactivation`, `copy-proposal` y `copies`, el `DELETE`, el estado `deactivated` y los campos `hasRecords`, `openSends`, `retirement`, `deactivated` y `nextRecordNumber`.
- Al bloque `e14/ia` ([0074](../decisions/0074-ia-integral-reportes-y-mcp.md)): las lecturas de formularios en el catálogo de KAN-335, con `status` `deactivated` y `lifecycle`; y al MCP (KAN-341), el ejecutor de `forms.deactivate@1` y `forms.remove@1`.
- `LifecycleDialogs.tsx`, con el diálogo de dar de baja en dos columnas, «Deja de pasar» y «Se conserva», cada una una lista de líneas a la que las etapas siguientes suman las suyas. Y `CopyFormDialog.tsx`.

## Cambios al contrato

**K0 (2026-12-06):** los nombres de la lista están todos en el código. Lo que no dice la lista, para K1 y los carriles:

- **Dónde viven:** `UniqueKeys.FormPrefix` y `FormPublicationOpen`, en `A/Modules/Forms/Interfaces/Persistence/UniqueKeys.cs` (alias `FormsUniqueKeys`); `Forms.Publication.InProgress` y `NothingToPublish`, en `FormPublicationErrors`. `FormsContractContributor` está partido en tres: las rutas del formulario y sus errores van en `FormsContractContributor.Forms.cs`. Los textos de `forms.manage` y `forms.publish` son `PermissionDescription.*` en `A/Resources/Permissions{,.en}.resx`, no en `FormsTexts`.
- **Activar:** la línea 367 (`PublishAndActivate`) y la 422 (`Resolve`, que llama a `PublishAndActivate` en `FormPublication.cs:172`) pasan las dos por `CompleteActivation` y `FormDefinitionState.Activate`.
- **Front:** `src/modules/forms/pages/` (`FormsPage`, `FormPage`, `FormEditorPage`), `lib/formTabs.ts` y `components/` (`PublicationBand`, `PublishDialog`); `SendFormDialog.tsx`, en `src/modules/whatsapp/chats/components/`.
- **Falta para B13 y F6:** `AssistantActionScreen` no tiene la pantalla del formulario ni `AssistantRouteKey` la ruta `business.forms`. B13 suma la pantalla (el formulario, donde se abren la baja y el borrado), `AssistantRouteKey.BusinessForms` (`business.forms`) y su traducción en `RouteOf`; F6, después de `npm run contracts`, suma `business.forms` al `z.enum` de `src/modules/assistant/api/stream.ts` y a `src/modules/assistant/lib/assistantLinks.ts` (`/org/formularios`, `forms.read`, `module: true`).
- **Consultas de valores:** las de la E14 a la E16 (`FormRecordQueryFilters`, `FormRecordReader.Facets` y `.Dashboard`) cruzan cada valor con su respuesta (`RecordId`), que ya es del formulario: copiar no las mezcla.

**K1 (2026-12-06):** el contrato quedó publicado con 501 en las cinco rutas nuevas. Lo que suma a la lista:

- **Nombres:** `FormLifecycleResponse`, `FormRetirementResponse` con `FormRetirementState` (el enum HTTP, aparte del del puerto), `FormDeactivationResponse` (`{deactivatedAtUtc}`), `FormDeactivatedResponse` (`{byName, atUtc}`, en el detalle), `FormCopyProposalResponse` y `CopyFormHttpRequest`, en `A/Modules/Forms/Models/FormLifecycleModels.cs`; el filtro de `overview` es `FormOverviewStatusFilter` (`Active` o `Deactivated`), con su `IsInEnum` en el validador.
- **Puerto:** `StructuredRetirementState.State` es `StructuredDeprecationState?`: `null` mientras la versión no se marcó retirada (la activa con envíos abiertos, que B5 también pide). Una versión sin Flow no aparece. `FormStructuredSource.FilterRetiredAsync` y `WhatsAppStructuredFormChannel.GetRetirementAsync` devuelven vacío hasta B7 y B12.
- **Lo que llenan los carriles:** `hasRecords`, `deactivatedAtUtc`, `deactivated` y `filter-counts.deactivated` salen en `false`, `null` y `0` hasta B3, `nextRecordNumber` en `""` hasta B4, y `openSends` y `retirement` en `null` hasta B12; los ejemplos de `examples/forms.json` llevan esos valores hasta que B12 los vuelva a grabar.

**B1 y B8:** `FormDefinitionState.Deactivate(userId, nowUtc)` → `Result` (`NotPublished`, `AlreadyDeactivated`); la auditoría de baja y reactivación lleva una sola clave (`Deactivated` o `Reactivated`). `WhatsAppFlowBinding` suma `WhatsAppFlowDeprecationState?` (null hasta marcarse), `DeprecationFence` sin concurrency token y `MarkRetired`, `DeferDeprecationCheck`, `ReserveDeprecation` → `Result<long>`, `CompleteDeprecation(fence, WhatsAppFlowDeprecationOutcome, nowUtc)` y `ExpireDeprecationLease`; todo conflicto es `WhatsApp.FlowBinding.StaleFence`. El índice parcial `IX_WhatsAppFlowBindings_DeprecationDue` cubre `State = 'Published' AND DeprecatedAtUtc IS NULL`; confirmar fija `DeprecatedAtUtc` junto con `Deprecated`. Las consultas en SQL crudo excluyen a mano `IsDeleted`.

**B3 a B6 (sin cambios de forma en openapi.json):** la baja, el borrado y copiar responden de verdad con los códigos de «Rutas»; `hasRecords`, `deactivatedAtUtc`, `deactivated`, `filter-counts.deactivated` (`all` son los activos) y `nextRecordNumber` (`displayNumber` de `LastRecordNumber + 1`) salen con su valor. Sobre un dado de baja, `publication-checks` no frena por `NothingToPublish` y publicar sella una versión nueva; al activarse, `deactivated` vuelve a null y se audita `Reactivated`; con Failed, «No salió» o «Descartar» sigue dado de baja. Interno: `FormLifecycleWriter` (baja y borrado), `FormDefinitionCopyCreator`, `FormVersionCreator.Activate`, `FormDraftEditor.CreateAsync`, `IFormReader.ListVersionIdsAsync`, `IFormDefinitionRepository.Remove`, `FormDefinition.CreateCopy` y `SuggestCopyPrefix`; `FormDefinitionService` sigue en ocho dependencias.

**B7, B9 a B11 (puertos internos):** `FilterRetiredAsync` responde de verdad con `IFormReader.ListVersionUsagesAsync` (retiradas las reemplazadas, las de un Failed y todas las de un dado de baja o borrado; nada con una publicación abierta; no depende de la funcionalidad). `IWhatsAppFlowClient` suma `DeprecateAsync` y `CheckDeprecationAsync` (`WhatsAppFlowDeprecationCheck`); `IWhatsAppFlowDeprecationService` con `MarkRetiredAsync`, `ReserveAsync`, `DeprecateAsync` y `CompleteAsync`, y `WhatsAppFlowDeprecationWork`; `FindPublishedAsync` lee FOR SHARE y solo bindings sin marcar; `IWhatsAppFlowSessionReader.ListOpenSessionsAsync`; `IWhatsAppChannelReader.ListOrganizationIdsWithNumbersAsync`. Con `whatsapp` apagado el servicio no marca ni reserva. Constantes: 15 min en uso, 5 min de captura y de reserva, lotes de 200 y 20 candidatos.

**B12:** `GET /{id}/lifecycle` → 200 `{openSends, lastExpiresAtUtc, recordCount, retirement}` (`recordCount` null sin `formrecords.read`; `retirement` solo en un dado de baja, también en la lista y el detalle; `openSends` null en un borrador). Las cinco rutas ya no documentan 501, y `examples/forms.json` trae los ejemplos de una corrida real.

**F1 a F6 (front, no HTTP):** `useIdempotentMutation` acepta `gcTime`; `CopyFormDialog` recibe `{form, onClose, returnFocusTo?}`; la clave de los formularios ofrecidos usa `offeredFormsQueryPart` e `invalidateOfferedForms`; `formLifecycleQuery(id)` y `formPublishDisabledReason` son compartidos; `PublicationStatusHeader` acepta `onOpenDeactivation` y `PublicationBand.tsx` exporta `DeactivationDetailsDialog`; `generate-contracts.mjs` acepta la clase `other`; el enlace `business.forms` usa `links.business.forms.list`; `LifecycleDialogs.tsx` exporta `DeactivateFormProposalDialog` y `RemoveFormProposalDialog`.

**B13 (2026-12-07):** `Forms.Definition.Ambiguous` (Validation), cuando el asistente nombra un formulario que se parece a más de uno; vuelve al modelo, como `Forms.Catalog.Ambiguous`, y la spec lo nombra en sus acciones.

**B13, además:** `AssistantActionScreen.Forms`, `AssistantRouteKey.BusinessForms` (`business.forms`, al final del enum) y `AssistantActionEffect.ChangesWhatsApp`; `forms.deactivate@1` (clase `other`, `forms.publish`) y `forms.remove@1` (`forms.manage`) en `assistant-actions.json`. Una propuesta `other` queda aplicada sin versión cuando su destino ya no resuelve; `target` trae `{id, label, version}`.

**Revisión:** sin cambios HTTP; una respuesta capturada mientras se borra el formulario vuelve con `Forms.Definition.NotFound`. Internos: `IWhatsAppChannelReader.ListAccountNumbersAsync(wabaId)`, `WhatsAppFlowDeprecationCheck.Draft`, `WhatsAppFlowDeprecationWork.ConfirmedPublished`, `StructuredRetirementRules.Combine`, `StoredInstant.Truncate` y `WhatsAppFlowBinding.MayBePublishedInMeta`; `MaxDeprecationAttempts` pasa a propiedad estática. `Forms.Definition.Ambiguous` está en «Acciones del asistente» de la spec 17.

**Revisión (decisión del usuario del 2026-12-07):** `publication-checks` suma `reactivates` y `publications` suma `reactivate`; si no coincide con la baja, 409 `General.ConcurrencyConflict`.

## Para decidir

Nada.
