# E20 · Cargar una respuesta desde la web: armado, contrato, datos y pasos (spec, parte)

**Estado:** cerrado · código listo · parte de la [spec de la E20](20-cargar-desde-la-web.md), que dice qué leer y cómo se cierra.

## Cómo se arma cada pregunta (86, 87, 141, 262 y 266)

El autor decide el contenido, y la app, la forma (269). La carga usa la forma que arma la E15 para leer una respuesta y la vuelve editable (266): las zonas, la grilla de hasta tres por renglón, medida sobre la zona con `ResizeObserver`, y la tabla de los dos anchos están en su [«Cómo se lee una respuesta»](15-parte-datos-y-contrato.md#cómo-se-lee-una-respuesta-263-266-y-269), con lo que suman la E18 y la E19. Esta etapa suma la ubicación, en una columna, y lo que sigue:

- **Los controles se pueden tocar.** El Sí o No, que arranca sin nada marcado, elegir una y elegir varias van en la pieza `Picker` y ocupan una columna (262, que cambia la 141): se van las opciones en fila y las casillas en columnas. En la pieza cerrada, las varias elegidas que no entran dicen «y N más» y el campo no crece; con un tope, la lista dice «Hasta 5» y, al llegar, «Elegiste 5 de 5». El texto largo tiene de 2 a 6 renglones.
- **Zonas** (88): las fotos y los documentos van al final, en «Fotos y documentos». Plegada, la banda de los archivos dice lo que se adjuntó, «2 fotos · 1 archivo», o «0 de 1 respondidas» sin archivos (166). El bloque cuenta como una pregunta, respondida si algún ítem tiene una respuesta. Al enviar con errores, la zona plegada que los tiene se abre sola.
- **Debajo de un control** va solo el error de su pregunta (263).
- **La unidad** va en la etiqueta que escribe el autor (86).
- **Lo condicional:** una pregunta aparece en su lugar y los renglones se recalculan. Lo oculto no se manda, y una zona sin preguntas visibles no se ve. **Un cálculo** con un dato de una pregunta oculta, o uno que falta, queda «Sin respuesta», como en el servidor.

## El bloque en la carga (146, 177 y 183)

- en la página, ocupa el renglón entero de su zona, donde lo puso el autor, con su nombre como etiqueta: una tabla con una fila por ítem y una columna por pregunta, con su etiqueta arriba; un cálculo del ítem es una columna más, en gris (233 y 234). El número del ítem va en la primera columna, y ↑ ↓ y 🗑, en rojo, al final de cada fila; el tacho quita sin preguntar, como un archivo. Si no entra, la tabla se desplaza de costado en su caja, y el texto largo es una celda que crece;
- arranca con el mínimo de ítems. «Agregar ítem», al pie y sin contador, suma uno vacío y lleva el foco a su primera pregunta. Con el máximo se apaga, con «Hasta 20 ítems.» en su tooltip, y con el mínimo, el tacho, con el suyo. ↑ ↓ dejan el foco en el mismo botón del ítem movido, y quitar lo lleva al ítem que queda en su lugar o a «Agregar ítem»;
- al enviar, cada ítem se valida como preguntas sueltas: la celda con un error se marca, el mensaje va debajo de su fila con el nombre de la pregunta («Cantidad: completá esta respuesta.») y el foco va a la primera. Si faltan ítems, lo dice debajo de la tabla: «Agregá al menos 1 ítem.»;
- **en el panel y en el teléfono,** un recuadro por ítem, con «Ítem 2», ↑ ↓ y 🗑 en su banda (183 y 261, como en la tabla), y las preguntas una debajo de otra. El nombre del bloque va arriba, como etiqueta, así la banda entra en 320. En el teléfono, «Agregar ítem» va al pie de los recuadros, y Enviar sigue fijo abajo;
- «Mantener» conserva también los ítems; una versión nueva los conserva si el bloque sigue, con las preguntas que siguen con el mismo tipo, y «Enviada» muestra el bloque en su tabla (287);
- **en el editor,** la (i) del máximo suma la app, con el texto de [errores y celular](20-parte-errores-y-celular.md#los-textos).

## Contrato

Son rutas de `/api/organization/forms`, con `[Access(Access.Business)]`, `[FeatureGate("forms")]` y `formrecords.create`, aparte de las de `formrecords.read`. La organización y quien carga salen de la sesión.

| Ruta | Pide | Devuelve |
| --- | --- | --- |
| `GET /entry` | `page`, `pageSize`, `search`, `status` (`active`, `deactivated`), `sort` (`name`, `ownCount`, `lastOwnNumber`, `lastOwnAtUtc`, 264) | `PagedResult<{id, name, deactivatedAtUtc?, canLoad, ownCount, lastOwn?: {id, displayNumber, submittedAtUtc}}>`, con lo suyo y sin los totales de la organización (153): lo que puede cargar, con el filtro de disponibilidad; los activos solo para clientes, con `canLoad: false`, para mostrarlos apagados con su motivo (83), o los dados de baja en los que cargó algo (101) |
| `GET /{id}/entry` | — | `{versionId, versionNumber, name, submitLabel, maxFileBytes, questions[], titles[]}`. Las opciones fijas van en `choices?: [{choiceId, label}]`. Una pregunta de catálogo trae `options?: {total, single?, missingData?}`. `single` tiene la forma de una opción del listado paginado y `missingData` trae el nombre del dato. Una lista dependiente trae `dependsOnFieldId`. El bloque trae `rows{minRows, maxRows}` y sus preguntas, `rowsOf`, como en la E19. Un cálculo trae su `calculation`, con la forma de la E19, para la vista previa en gris (234), y una ubicación, el tipo `Location` |
| `GET /{id}/entry/questions/{fieldId}/options` | `page`, `pageSize` (50), `search`, `dependsOn?`. En una dependiente con origen elegido, `page=1&pageSize=1` sin búsqueda devuelve el total y permite aplicar una única opción | `PagedResult<{id, text, detail?, fields?}>`; `fields` trae el valor de cada campo numérico que usa una fórmula, para la vista previa |
| `POST /{id}/records` | Multipart con `versionId`, `answers` como texto JSON y partes de archivo repetibles `file.<fieldId>`. La barrera común de `P/Uploads/` (`forms-entry`, [E18 B11], KAN-460) limita los adjuntos a 100 MiB y el cuerpo a 101 MiB. Usa `[Idempotent(Mode = IdempotencyMode.DurableReference)]` sobre `DurableIdempotencyBindings` (`forms:entry`, [ADR 0077](../../decisions/0077-patrones-transversales-pre-e18.md) §3, KAN-457). `FormsContractContributor.Forms.cs` declara `x-idempotency-mode: "DurableReference"`. El bloque va en `answers` como `{fieldId, rows: [[{fieldId, value}, …], …]}` (`[]` si el ítem está vacío), una ubicación como `{latitude, longitude, accuracyMeters?}` y un cálculo no se manda | 201 `{recordId, displayNumber, submittedAtUtc, calculations[]}` + `Location` a `own-records/{recordId}` |
| `GET /{id}/own-records/columns`, `POST /{id}/own-records/search`, `POST /{id}/own-records/facets` y `POST /{id}/own-records/facet-options` | los de la E15 | lo mismo, solo con lo de esa persona |
| `GET /{id}/own-records/{recordId}` y `POST /{id}/own-records/{recordId}/navigation` | los de la E15 | la respuesta propia y su navegación dentro de ese mismo alcance |
| `GET /{id}/own-records/{recordId}/files/{fileId}/thumbnail` y `GET /{id}/own-records/{recordId}/files/{fileId}/content` | los de la E18 | la miniatura o el contenido de un archivo vinculado a una respuesta propia |

**Rutas que cambian:**

| Ruta | Qué suma |
| --- | --- |
| `GET /` y `GET /overview` | `canLoad` y `appOnly`, el de la versión activa o, sin versión, el del borrador. Ambos suman `whatsAppConnected`, que muestra las columnas de la 229. `sort` suma `appOnly` (264) |
| `GET /{id}` y `PUT /{id}/draft` | `appOnly` del borrador, al nivel de `questions` y `titles`, omitido si es `false`. El detalle suma `activeVersion.appOnly` y `whatsAppConnected`. Las definiciones de preguntas suman el tipo `Location` y `recipientFilters[].mode` admite `answer`, con `sourceFieldId` |
| `GET /{id}/lifecycle` | `appOnly` y `loadsInApp` (para empleados o para los dos), de la versión activa |
| `POST /{id}/publication-checks` | `appOnly`, dónde se publica: lo del borrador o, sin número, la app. Con «En la app y por WhatsApp», cada problema que WhatsApp no puede mostrar suma `whatsApp: true`, que el front ofrece pasar a «Solo en la app»: los del canal (`ChannelIssues`, `CatalogTooLarge`, `RowsMinimumOverLimit`, `ConditionNotSupported`) y los nuevos `DependentListNotSupported` y `TooManyLocations`. Con «Solo en la app», sin ellos. Sin número, sin ellos y con el aviso `NoConnectedNumber` en `warnings[]`, sin `fieldId`; uno solo para clientes frena con `ChannelUnavailable` (98) |
| `POST /{id}/publications` | `200 {publicationId, state: "Published"}` si se publica en la app. Termina en la misma UoW, sin encolar `ExecuteFormPublication` en la cola `forms` de Wolverine y respetando `request.Reactivate` de la E17. La publicación por WhatsApp conserva la respuesta `202` de `FormPublicationAcceptedResponse` |
| `GET …/conversations/{id}/forms` | los formularios de la app, con `appOnly: true` y sin versión, preguntas ni `optionCounts`, para mostrarlos apagados (184). Uno publicado sin número, con un número conectado, va con `NotPublishedForNumber` (103) |
| Los mensajes del chat [E11 y E14] | un mensaje saliente «Pedido de ubicación», `{formName, state}`, con `state` `Waiting`, `Received`, `Skipped` o `Expired`, y al vencer, la línea «El pedido de ubicación venció.»; uno entrante `location`, `{latitude, longitude}`, con «Ver en el mapa». Son contenido del chat y se guardan cifrados ([ADR 0065](../../decisions/0065-contenido-del-chat-cifrado.md)) |
| `POST …/records/facets` y `search` | La dimensión y el filtro `channel` (`whatsapp`, `web`). El filtro común también aplica a opciones de faceta, navegación, tablero y exportación. Una ubicación filtra solo con `answered`, `unanswered` y `notAsked`, y no ordena |
| `GET …/records/columns` y `GET …/own-records/columns` | `canLoad` y `deactivatedAtUtc?`. Con `activeVersionNumber`, indican si la persona con `formrecords.create` puede abrir «Agregar respuesta», si la opción se muestra apagada por audiencia o si no aparece por baja o falta de publicación |
| `GET …/records/{recordId}` | `enteredBy?: {name, atUtc}`, el valor de ubicación `{kind: "location", latitude, longitude, accuracyMeters?}` y los momentos `locationRequested`, `locationReceived` y `locationSkipped`, que la actividad muestra como renglones (267) |
| `POST …/records/export` | «App» en «Canal» y las tres columnas de una ubicación, vacías sin respuesta y «—» si la pregunta no existía |

**Puerto:** «sin número» sale de `HasConnectedNumberAsync`, de la E14. `ListSendableAsync` trae marcadas las versiones de la app. `StructuredFormVersion` suma `AppOnly` y la ubicación; `StructuredRecordCapture` suma el punto, que pone el envío y nunca el Flow.

La respuesta `201` del envío identifica cada cálculo con `fieldId` y su `value` sellado. Un cálculo de un ítem agrega `rowIndex` desde cero. El reintento devuelve el mismo recibo, incluidos los cálculos visibles con `value: null`.

**Errores:** los `Forms.Entry.*`, en `D/Forms/FormEntryErrors.cs`, nuevo; los demás, en sus archivos de la E14 y en `WhatsAppErrors.cs`.

| Código | Tipo | Cuándo |
| --- | --- | --- |
| `Forms.Entry.VersionChanged` | Conflict | se publicó otra versión |
| `Forms.Entry.Deactivated` | Conflict | el formulario se dio de baja |
| `Forms.Entry.NotForEmployees` | Conflict | el formulario es solo para clientes |
| `Forms.Entry.QuestionNotFound` | NotFound | una pregunta que no es de la versión |
| `Forms.Entry.TooLarge` | PayloadTooLarge (413) | el cuerpo pasa de 101 MiB o los adjuntos pasan de 100 MiB |
| `Forms.Entry.UploadBusy`, `UploadQueueFull` y `UploadTimedOut` | TooManyRequests (429, `Retry-After`), y Validation el tercero | otra subida suya en curso; la copia sin lugar; el cuerpo que no llegó a tiempo (0064 §4) |
| `Forms.Entry.AnswersInvalid` | Validation (`questions.<id>`) | cada error en su pregunta, con los códigos de la captura. El de un ítem va en `questions.<bloque>.<n>.<pregunta>`, con `n` desde 0 |
| `Forms.Draft.DependentListInvalid` | Validation (`questions[i].recipientFilters[j]`) | la pregunta de la que depende no va antes, no es de elegir una, elige de otro catálogo o es del bloque, o la lista está en el bloque |
| `Forms.Draft.DependentListForCustomers` | Validation (`questions[i]`) | una lista dependiente en un formulario solo para clientes |
| `Forms.Draft.AppOnlyForCustomers` | Validation (`appOnly`) | «Solo en la app» en uno solo para clientes |
| `WhatsApp.Flow.DependentListNotSupported` y `TooManyLocations` | Validation (`questions[i]`), en `issues[]` | con «En la app y por WhatsApp», una lista dependiente; una segunda ubicación |
| `Forms.Record.LocationInvalid` | Validation (`questions.<id>`) | una latitud fuera de -90 a 90, una longitud fuera de -180 a 180, una precisión fuera de 0 a 100.000 m u otras claves |

Valen `Forms.Record.OptionWithdrawn`, en su pregunta, y `Forms.Offer.RecipientDataMissing`, con el nombre del dato. `Forms.Draft.RowsInvalid`, `ConditionInvalid` y `FormulaInvalid` (E19) suman la ubicación en el bloque, en una condición y en una fórmula.

## Datos

Tres migraciones aditivas: `<fecha>_FormEntry.cs` (B5), con `AppOnly`, `<fecha>_WhatsAppFlowLocation.cs` (B9), con las columnas de la sesión, y `<fecha>_FormLocationAccountPrivacy.cs`, con la atribución privada de cada punto para la baja de la cuenta. Las dos primeras agregan y escriben en el mismo despliegue (`web`, `location` y los estados de la ubicación): es la excepción de la [0060](../../decisions/0060-dos-versiones-conviven.md), anotada en cada una, porque todavía no hay despliegue (123).

| Tabla | Columna | Tipo | Regla |
| --- | --- | --- | --- |
| `FormDefinitions` | `AppOnly` | bool, false | «Dónde se completa» del borrador, como `Audience`; `draft.appOnly` se omite si es false, así las huellas no cambian |
| `FormVersions` | `AppOnly` | bool, false | se sella al publicar: lo del borrador o, sin número, la app. La versión sella también lo elegido, así el chat distingue la publicada sin número (103) |
| `FormVersions` | `PublishedWithoutNumber` | bool, false | `true` cuando el borrador permitía WhatsApp y la versión se publicó en la app porque faltaba un número. Esa versión pide volver a publicar al conectar uno (103) |
| `FormRecords` | `Channel` | texto | admite `web` |
| `FormRecords` | `LocationAccountId?` | UUID | atribución privada para purgar la ubicación de la respuesta al dar de baja la cuenta. Se borra junto con el punto y se deja nula en el histórico |
| `WhatsAppFlowSessions` [E14] | `LocationState?`, `ProtectedLocation?` | texto, texto | `Requested`, `Received` o `Skipped`; el punto que llegó, cifrado con `IPayloadProtector`, que se vacía al cerrar la captura o al vencer el envío (`ClearOffer`, `ListExpiredOffersAsync`, su índice parcial y `tenant.list_whatsapp_organizations_with_expired_flow_offers` de [0077](../../decisions/0077-patrones-transversales-pre-e18.md) `KAN-456` miran `ProtectedOffer IS NOT NULL OR ProtectedLocation IS NOT NULL`) |
| `WhatsAppFlowSessions` y `WhatsAppChatMessages` | `LocationAccountId?` | UUID | cuenta vinculada verificada al recibir el punto. La atribución se elimina junto con el punto en la baja o la purga correspondiente. Un vínculo posterior no reasigna una ubicación histórica |

**Las coordenadas** ocupan tres filas de `FormRecordValues` con `NumberValue`, `Position` 0 la latitud, 1 la longitud y 2 la precisión, si vino, redondeadas a seis decimales con `AwayFromZero`; `Type` admite `location`.

Quien cargó es `RespondentUserId`. `SourceKey` usa `web:<miembro>:<clave>`, con ambos GUID en formato `N` y el mismo índice único por organización. Dos miembros pueden usar el mismo `Idempotency-Key` para sus propias operaciones.

## Pasos

Abreviaturas: `D/`, `A/`, `I/` y `P/` son las capas del back; `F/`, el front, y `[E14]` a `[E19]`, un archivo que deja esa etapa.

**Back:**

| # | Qué hace | Archivos | Copia de | Test |
| --- | --- | --- | --- | --- |
| B1 | Una sola captura: separar lo común de WhatsApp | suma a `FormRecordService.cs`, `FormRecordValuesBuilder.cs` y `FormRecordWriter.cs` (8/8 deps; pasa `Channel` en el modelo interno) [E14] | esos mismos | WhatsApp sigue igual; numeración correlativa entre los dos canales; las opciones elegidas se revisan por lote, en una consulta por pregunta |
| B2 | Leer para cargar: versión, opciones y filtros en SQL | `A/Modules/Forms/Services/FormEntryService.cs`, `FormEntryOptionsResolver.cs`; suma a `FormOfferBuilder.cs` [E16] | `FormStructuredSource.cs` [E14] | una sola opción; sin el dato; 10.000 opciones con búsqueda; miembros y contactos; un catálogo del bloque, con sus filtros; otra organización; la fórmula y los `fields` de la vista previa |
| B3 | Listas dependientes | suma a `FormRecipientFilterPolicy.cs` [E16], `FormDraftEditor.cs` (8/8 deps) y `FormLogicPolicy.cs` [E19] | esos mismos | cada motivo, también una pregunta del bloque; opción que no corresponde; oculta; copiar |
| B4 | Enviar: barrera común `P/Uploads/`, archivos por `IFileIntake` fuera de la UoW, captura con `StoredFileWriter` y `IDurableIdempotencyWriter`, confirmar o descartar | `FormEntrySubmitService.cs`, `FormEntryIdempotencyContributor.cs` (`IDurableIdempotencyContributor`, `forms:entry`, [0077](../../decisions/0077-patrones-transversales-pre-e18.md) `KAN-457`); `P/Modules/Forms/Controllers/BusinessFormEntryController.cs`; configura `forms-entry` en `P/Uploads/` [E18 B11, `KAN-460`] | flujo `IFileIntake` e `IDurableIdempotencyContributor` de E18 B6/B11 ([0075](../../decisions/0075-archivos-en-el-nucleo.md) y [0077](../../decisions/0077-patrones-transversales-pre-e18.md)) | sin lugar no se lee el archivo; versión nueva; dado de baja; opción dada de baja; reintento con otra versión; otra respuesta = 422; 101 MiB; archivo falso; sin permiso dentro de la UoW, sin vínculo durable, y repetir con el permiso de vuelta; los ítems, con mínimo, máximo y error por ítem |
| B5 | «Dónde se completa»: el ajuste, publicar y el chat | suma a `FormDefinition.cs`, `FormVersion.cs` y sus configuraciones (`AppOnly`), `FormDraftEditor.cs`, `FormPublicationPolicy.cs`, `FormPublicationService.cs` (sin `ExecuteFormPublication` en Wolverine al publicar en la app; respeta `Reactivate` [E17]) y `FormVersionCreator.cs` [E14], y `WhatsAppStructuredFormChannel.cs` | esos mismos | ajuste guardado y sellado; `AppOnlyForCustomers`; con WhatsApp, cada freno lleva `whatsApp: true`; con «Solo en la app», sin Meta ni `Check`; sin número, en la app con `NoConnectedNumber`, y uno solo para clientes frena; reactivar sin número; pasar de un lado al otro; `ListSendableAsync` y `NotPublishedForNumber` |
| B6 | Lo propio | suma a `FormRecordQueryService.cs`, `FormRecordReader.cs`, `IStoredFileService` / `FormsFileUseContributor` / `StoredFileResults` [E15 y E18, `KAN-451`]; las rutas `own-records` | `BusinessFormRecordsController.cs` [E15] | lo ajeno = 404 en cada ruta y archivo; también lo de WhatsApp; sin `formrecords.read`; dado de baja: se ve lo suyo y no se carga; uno solo para clientes, en `/entry` con `canLoad: false`; `/entry` ordena por sus columnas (264) |
| B7 | El canal en lo que ya existe | suma a `FormRecordQueryFilters.cs`, `FormRecordColumnsBuilder.cs` y `FormRecordSheetBuilder.cs` [E15], `FormReader.cs` y `FormDetailBuilder.cs` | esos mismos | filtro, conteos, navegación y Excel; la lista ordena por «Dónde se completa» (264) |
| B8 | Contratos, permisos, cabeceras y ejemplos | `FormEntryHttpContracts.cs`, retiro de los `501` en `BusinessFormEntryController.cs` y de las excepciones de E20 en `ClosedStageNo501ContractTests` (KAN-459), `docs/contracts/examples/forms.json`, `Permissions.resx`/`.en.resx` y `geolocation=(self)` en `P/Hosting/SecurityHeadersExtensions.cs` | esos mismos | cada ruta con 401, 403, feature apagada = 404, `RouteIsolationMatrixTests`, `ClosedStageNo501ContractTests`, `SecurityHeadersTests` y ejemplos exportados con ítems. `NotReachableYet` conserva los códigos que implementa B9 |
| B9 | La ubicación | suma a `FormQuestionType.cs`, la captura, las lecturas y el Excel [E14 y E15], al participante de la baja, a `WhatsAppFlowSessions` (`ClearOffer`, `ListExpiredOffersAsync` y `tenant.list_whatsapp_organizations_with_expired_flow_offers` de KAN-456 con `ProtectedLocation`), `WhatsAppWebhookWriter.cs`, `WhatsAppFlowLocationWriter.cs` (helper de `WhatsAppOrganizationInboundWriter.cs`, 8/8 deps), `WhatsAppFormSendService.cs` y los ejemplos de ubicación | `FormRecordFile` [E18] | rangos y redondeo; obligatoria; fuera del bloque, condiciones y fórmulas; pedido antes del Flow, «Seguir sin ubicación» y una sola captura; coordenadas cifradas solo en números de organización; vence, es descubierta por el job y se purga aunque no haya oferta de catálogos; baja de la cuenta. Los ejemplos de ubicación completan `NotReachableYet` |

**Front:**

| # | Qué hace | Archivos | Copia de | Test |
| --- | --- | --- | --- | --- |
| F1 | Tipos, llamadas y subida multipart con avance | `F/src/modules/forms/api/entry.ts`, con la carga y lo propio; suma a `api/forms.ts` [E14], `api/records.ts` [E15], `F/src/modules/whatsapp/chats/api/chats.ts` [E14] y extiende `F/src/shared/hooks/useFileUpload.ts` [E18 F3] para varios archivos en un `FormData` con `Idempotency-Key` y `AbortSignal` | `useFileUpload.ts` [E18] | zod estricto; avance y corte; `sameOperation`; otra clave después de un envío exitoso o de un 400 sin errores por pregunta |
| F2 | Entradas y lista | suma a `FormsPage.tsx` [E14 y E17], `FormRecordsPage.tsx`, `QuickView.tsx`, `RecordFullPage.tsx` [E15], `PhotoViewer.tsx` [E18] y `registration.ts` | esos mismos | «Cargar», primero en el ⋮ (261); quien solo carga, con uno solo para clientes apagado y su motivo, y sus tres columnas, que ordenan (263 y 264); dados de baja |
| F3 | La forma editable | suma a `F/src/modules/forms/components/records/RecordForm.tsx` y `lib/recordForm.ts` [E15] el modo para cargar, sin otra grilla ni otras zonas (266) | `RecordForm.tsx` [E15] | la misma forma que la lectura en cada ancho, con controles editables; Sí/No, elegir una y elegir varias en la pieza, en una columna, con «y N más» y el tope (262); «2 fotos · 1 archivo» y «0 de 1 respondidas» en la zona plegada (166); zona plegada con errores se abre sola; lecciones 1 a 3 |
| F4 | Los controles y la lista de catálogo | `components/entry/EntryField.tsx`, con la pieza `Picker` y sus opciones del servidor, sin otra lista (262) | `QuestionEditor.tsx` [E14] | búsqueda adentro, «Mostrar 50 más», «Listo (N)» y la lista dependiente que espera con «Elegí primero «Zona»»; el número con `parseDecimalText` de `src/shared/format/parsers.ts`: «1.500» marca `numberAmbiguous` y «1,5» llega con punto (207 y T9); axe |
| F5 | Lo condicional y los cálculos | suma a `RecordForm.tsx`, con `lib/conditions.ts` y `lib/formula.ts` [E19] | los mismos | lo oculto no se manda; una zona sin preguntas visibles; el cálculo en gris da lo mismo que el servidor con los ejemplos del redondeo al par |
| F6 | Los archivos | `components/entry/EntryFiles.tsx`, reusando `useFileUpload.ts`, `FileThumbnail.tsx` y `PhotoViewer.tsx` [E18 F3] | el tablero y piezas de E18 | límites antes de enviar; cámara; barra sin palabras |
| F7 | El bloque | suma a `components/records/RecordRowsTable.tsx` y `RecordRowsCards.tsx` [E19] el modo para cargar (↑ ↓, 🗑, «Agregar ítem» y los errores), sin otra tabla (266), en una caja que se desplaza de costado si no entra | el tablero | tabla en la página y recuadros en panel y teléfono, con ↑ ↓ y 🗑 en la banda (261); cálculo del ítem en gris; agregar, mover y quitar con su foco; máximo y mínimo; error por ítem; «Mantener» y versión nueva conservan ítems; axe |
| F8 | La página, el panel y «Enviada» | `pages/LoadResponsePage.tsx`, `components/entry/EntryPanel.tsx`, `EntrySent.tsx`; `registration.ts` y sincronización de `/org/formularios/:id/cargar` en `docs/contracts/frontend-routes.json` | `useEditForm` y `useUnsavedChangesGuard` | salir; versión nueva sin perder nada; mantener en la página y en el panel, con otra clave en cada envío; el panel con zonas; «Volver a Formularios»; lo cargado fuera del storage; `frontend-routes-contract.test.ts` |
| F9 | «Dónde se completa», publicar, editor, lo propio y el chat | suma al editor y a `PublishDialog.tsx` [E14 y E16], `CatalogQuestionFields.tsx` [E16], `ConditionsEditor.tsx` [E19], `FormsPage.tsx`, `FormRecordsPage.tsx`, `lib/recordFilters.ts`, `lib/recordFilterChips.ts` y `F/src/modules/whatsapp/chats/components/SendFormDialog.tsx` [E14] | esos mismos | ajuste apagado en solo clientes; «Pasar a «Solo en la app»» en «Problemas» y bajo una condición; «Estado» y «Dónde se completa» ordenan (264); «Según otra respuesta» frenado sin su pregunta (269); la (i) del máximo con la app; dirección ajena; «Se completa solo en la app.» apagado en la pieza; aviso sin número y freno de solo clientes; pedido y ubicación en el chat |
| F10 | La ubicación | `components/entry/EntryLocation.tsx`; suma al editor, a `RecordValues.tsx`, `RecordActivity.tsx`, `lib/recordFilters.ts`, `lib/recordFilterChips.ts` (`answered`/`unanswered`/`notAsked` sin `values`) y a la planilla [E15] | `EntryFiles.tsx` | estados de «Usar mi ubicación»; más de 100 m; sin permiso, sin señal y sin función; la ✕; filtro de presencia con `values: []`; enlace al mapa en la planilla; detalle con precisión y «Ver en el mapa» (266) y renglones en la actividad (267); apagado en el bloque; axe |

**Al cerrar:** `docs/features/formularios.md` suma la sección, y nace `docs/guides/probar-en-el-celular.md` con lo que dio la prueba del teléfono.
