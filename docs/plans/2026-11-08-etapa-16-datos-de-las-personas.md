# E16 · Datos de las personas y filtros por destinatario · plan ejecutable

**Estado:** pendiente · Spec: `docs/plans/formularios/16-datos-de-las-personas.md` y su parte `16-parte-datos-y-contrato.md`. Guía por tarea: la del [back](formularios/16-parte-guia-por-tarea.md) y la del [front](formularios/16-parte-guia-front.md), con lo que espera cada tarea de la E14 y la E15. Tableros: los trece, aprobados (v187, decisión 286); donde uno contradiga la 261 a la 264 o la 269, manda la decisión. Jira: KAN-194. Decisiones pendientes: ninguna.

| Parte | Tareas | Estado |
| --- | --- | --- |
| Contrato | K0–K1 | Hecha |
| Back | B1–B13 | Hecha |
| Front | F1–F7 | Hecha |

## Forma de trabajo

Modo rápido ([etapa en paralelo](../guides/etapa-en-paralelo.md) y [ADR 0071](../decisions/0071-conductor-en-carriles.md)): contrato primero; después los carriles del back y el front a la vez; la revisión en paralelo, con los tests enteros y los detectores; los arreglos; la última revisión de código y el cierre. No hay puerta por etapa: el E2E real, la galería y el recorrido van en la verificación de la etapa (abajo), sobre una copia de su corte, mientras se programa la siguiente. Un arreglo corre solo lo que toca. La prueba con Meta queda para la I1 de la 10 (123). Cada bloqueo lleva un test con dos actores. La tabla de estado la actualiza el cierre del conductor.

**Reglas de cada chat:** todo en main, sin ramas, worktrees, stash, reset ni push; commits propios con `git commit -- <rutas>`, en español y conventional, con la línea `Tarea: 16-datos-de-las-personas/<id>`. Seis PR, uno por bloque (contrato K0–K1, back-1 B1–B4, back-2 B5–B8, back-3 B9–B13, front-1 F1–F4 y front-2 F5–F7), en ramas `e16/<bloque>` armadas en una copia con `cherry-pick` por la línea `Tarea:`; los mergea el usuario (2026-12-03). Cada tarea se evalúa antes en su ticket; con la app levantada, nadie edita el `src` del front; TDD donde hay lógica. Cada tarea corre su test dirigido y el build (en el front, `tsc -b` y el lint de lo que tocó), con `node scripts/arneses/verificar.mjs` en el back y `node scripts/verificar.mjs` en el front; los tests enteros, los de integración y los de seguridad corren una vez, en la revisión de la etapa. El contrato no cambia sin anotarlo en «Cambios al contrato»; ninguna clave real pasa por vos; al usuario, solo lo de producto, por la Guía.

**Revisión adversarial:** una vez, en la revisión de la etapa, un revisor por cada tema de riesgo de las tareas **(R)**, como dice [AGENTS.md](../../AGENTS.md).

## Qué se verificó al arrancar

| Fila de la spec | Qué se encontró | Qué cambia |
| --- | --- | --- |
| [E14] Las preguntas del borrador, `FormOfferBuilder`, `offerProblems` y `publication-checks`. [E13] `FieldsJson`, el índice GIN y el modal. [E12] `IMemberDirectoryReader` | no existen | K0 |
| Núcleo: la ficha del usuario | `src/areas/business/users/pages/UserDetailPage.tsx`, sin pestañas; `Page` ya las trae (`tabs`), y ningún módulo aporta a la ficha | F3 suma el registro neutral |
| Núcleo: `OrganizationUserRemover` | corre en la UoW de `RemoveAsync`, sin punto de extensión | B5 |
| Revocar a quien ya tenía cuenta | no llama a `Remove`: el miembro queda `Invited`, sin invitaciones pendientes | precisión 9 |
| Miembros con un permiso | los roles guardan sus permisos en `text[]` | B10 cuenta en SQL |
| Evaluación del 2026-12-03 (back `b48568d3`) | la E14 y la E15 sin programar; `RouteOf` en `AssistantRouteKey`; sin `IAssistantActionScenarioSource` | la guía por tarea |

## Contrato

Las rutas son de `/api/organization/forms`, con `[Access(Access.Business)]` y `[FeatureGate("forms")]`, y cuentan en las cuotas generales. Toda ruta responde además 401, 403, 404 con la feature apagada y 400 `Validation.Failed`; los listados paginan con `PagedRequest`. Cuerpos y tipos: los de la spec, con estas precisiones.

| Método y ruta | Permiso | Idempotencia y versión | Errores propios |
| --- | --- | --- | --- |
| `GET /person-data` | `formpersondata.manage` | — | — |
| `POST /person-data` → 201 | `formpersondata.manage` | `[Idempotent]` | `TooMany`, `NameDuplicate`, `KeyInvalid`, `KeyDuplicate`, `SourceInvalid` |
| `PUT /person-data/{id}` → `{version}` | `formpersondata.manage` | `version` | `NotFound`, `TooMany`, `NameDuplicate`, `SourceInvalid`, `InUse`, `ValueRemovalNotConfirmed` |
| `GET /person-data/catalogs` | `formpersondata.manage` | — | — |
| `GET /person-data/values` | `formpersondata.manage` y `users.read` | — | 400 en `sortAttributeId` |
| `GET /person-data/options` | `forms.manage` | — | — |
| `GET /person-data/{id}/options` | `users.manage` | — | `NotFound` |
| `GET /person-data/members/{memberId}` | `users.manage` | — | `MemberNotFound` |
| `PUT /person-data/members/{memberId}` → `{version}` | `users.manage` | `version`, nula sin fila | `MemberNotFound`, `ValueInvalid` |
| `POST /catalogs/{id}/offer-previews` | `formcatalogs.read`; la persona de ejemplo cuenta solo con `users.manage`, o `formpersondata.manage` y `users.read` (309) | no escribe | `Forms.Catalog.NotFound` y `SampleMemberNotFound` [E12], `Forms.Draft.RecipientFilterInvalid` |
| `POST /catalogs/{id}/offer-maximums` | `formcatalogs.read` | no escribe | `Forms.Catalog.NotFound`, `Forms.Draft.RecipientFilterInvalid` |

`/person-data` va en `BusinessFormPersonDataController`, y las dos de catálogos, en `BusinessFormCatalogsController` [E12]. Los errores sin prefijo son `Forms.PersonData.*`. Un 409 de versión es `General.ConcurrencyConflict`. Las rutas que cambian son las de la spec: `fields[].role`, `questions[].recipientFilters`, `warnings[]` en `publication-checks`, los motivos nuevos de `offerProblems` y `role` en las columnas y el detalle.

**Precisiones del contrato** (técnicas, decididas acá):
1. **Valores:** `values` es `{<id del dato>: <texto o id de la opción>}`; al leer, cada uno es `{value, label, inactive?}`, con `inactive` para una opción dada de baja. `status`: `all`, `active` o `inactive` en `/person-data`, y el de la persona, como en Usuarios, en `/values`.
2. **`GET /person-data/catalogs`** suma `optionsCount`, como el combo de la E13 (111).
3. **Sin `forms.read`,** `usedBy` llega nulo y `InUse.uses` no nombra formularios ni preguntas (lista de control, punto 6).
4. **El papel «Filtro»** vale para cualquier tipo de campo, como en `FRM-Catalogo-16`. Un valor fijo se valida con `FormCatalogFieldValuePolicy` [E13]: en un campo «De un catálogo», una opción activa de su fuente. «Según quien lo recibe» pide un campo «De un catálogo» y un dato con la misma fuente.
5. **Publicar:** cada aviso `PeopleWithoutData` suma `dataName` («2 personas sin Zona»). Con filtros fijos y sin filtros según quien lo recibe, `CatalogTooLarge` cuenta las opciones que deja el filtro y trae `count` y `limit`.
6. **Bloqueos, siempre en este orden:** al definir, las definiciones de la organización (con `AdvisoryLockExtensions`), el dato y su fuente; al cargar valores, los datos por id, la fila de la persona y las fuentes.
7. **El máximo por persona** se cuenta en SQL: las opciones que dejan los filtros fijos, agrupadas por los valores de los campos según quien lo recibe, entre las combinaciones que tienen las personas activas con `formrecords.create`. `maxLabel` une los textos de esa combinación con «, ».
8. **El resumen** «6 personas · 2 sin Zona» sale de `totalCount` de `values` sin búsqueda y de `valueCount` de cada dato activo de un catálogo.
9. **Fin de una membresía:** `IMembershipEndParticipant` corre en la UoW y el alcance del llamador. Al revocar, avisa cuando el miembro queda `Invited` sin invitaciones pendientes, tenga cuenta o no.
10. **Columnas:** la planilla oculta por defecto las subcolumnas de un campo con `role: Filter`.
11. **Orden (264):** `GET /person-data` ordena por sus columnas salvo «Lo usan», y sin `sort` sigue en su posición; `GET /person-data/values` ordena por la persona o por un dato (`sort=attribute` y `sortAttributeId`), en SQL sobre `Values`, con lo vacío al final y el desempate por la persona.

**Errores** (en `Domain/Forms/`, textos en `FormsTexts.resx` y `.en.resx`):

| Código | Tipo y campo | es | en |
| --- | --- | --- | --- |
| `Forms.PersonData.NotFound` | NotFound | No encontramos ese dato. | We couldn't find that data item. |
| `Forms.PersonData.MemberNotFound` | NotFound | Esa persona no es de la organización. | That person isn't in the organization. |
| `Forms.PersonData.TooMany` | Conflict | Llegó a 20 datos, el máximo de una organización. | You reached 20 data items, the limit for an organization. |
| `Forms.PersonData.NameDuplicate` | Validation (`name`) | Ya hay un dato con ese nombre. | There's already a data item with that name. |
| `Forms.PersonData.KeyInvalid` | Validation (`key`) | Usá minúsculas, números o «_», empezando con una letra, hasta 40. | Use lowercase letters, numbers or "_", starting with a letter, up to 40. |
| `Forms.PersonData.KeyDuplicate` | Validation (`key`) | Otro dato ya usa esa clave. | Another data item already uses that key. |
| `Forms.PersonData.SourceInvalid` | Validation (`catalogId`) | Elegí un catálogo activo escrito a mano. | Choose an active manual catalog. |
| `Forms.PersonData.InUse` | Conflict (`uses`) | Se usa en un formulario: no se puede cambiar su tipo o catálogo ni darlo de baja. | A form uses it: you can't change its type or catalog or deactivate it. |
| `Forms.PersonData.ValueRemovalNotConfirmed` | Validation (`type`, con `count`) | Confirmá que se borran los valores. | Confirm that the values will be deleted. |
| `Forms.PersonData.ValueInvalid` | Validation (`values.<id>`) | Este valor no es válido. | This value isn't valid. |
| `Forms.Draft.RecipientFilterInvalid` | Validation (`…recipientFilters[j]` o `filters[j]`) | Revisá este filtro: el campo, el valor o el dato ya no sirven. | Check this filter: its field, value or data item no longer works. |
| `Forms.Draft.RecipientFilterForCustomers` | Validation (`questions[i]`) | Un formulario solo para clientes no puede filtrar según quien lo recibe. | A customers-only form can't filter by recipient. |
| `Forms.Offer.RecipientDataMissing` | Conflict (`dataName`) | A quien lo recibe le falta un dato. | The recipient is missing a data item. |
| `Forms.Offer.FilterUnavailable` | Conflict | El filtro dejó de funcionar. Avisale a quien administra los formularios. | The filter stopped working. Tell whoever manages the forms. |
| `Forms.Offer.NotForCustomers` | Conflict | No se le puede mandar a un cliente: una pregunta depende de un dato de la persona. | It can't be sent to a customer: a question depends on a person's data. |

`SourceInUse` suma los datos activos; `FieldInUse` suma `filters` al final de su lista `uses`, e `ItemInUse`, `forms` y `people`, en ese orden, al final de la suya. Debajo de la opción, `forms` dice «No se puede borrar: la usa un formulario. Podés darla de baja.» ("It can't be deleted: a form uses it. You can deactivate it.") y `people`, «No se puede borrar: la tiene una persona en sus datos. Podés darla de baja.» ("It can't be deleted: a person has it in their data. You can deactivate it.").

**Permiso nuevo:** `formpersondata.manage`, «Administrar los datos de las personas» / "Manage people data": «Definir los datos de las personas, como «Zona».» / "Define people data, such as Zone.". Va en el seed de `TenantAdmin` y en la migración de los roles de sistema.

### K0 · Lo que dejó la etapa anterior

El chat del contrato la confirma al arrancar y anota cada diferencia en «Cambios al contrato».
- **Base de la 12:** `UserDetailPage.tsx` con «Agregar empresa» y sin «Estado» (190); los botones con aro y gerundio; `ConfirmDialog`.
- **Base de la 12, segunda parte (214):** `disabledReason` con un toque (211), para «Agregar dato» con 20 y «Agregar filtro ▾»; su área en los permisos de un rol (260); la pieza `Picker` (262) y el orden por columnas de `DataTable` (264), sin el texto secundario de la 206, que se fue (263).
- **Acciones del asistente** (0068): `IAssistantActionSource`, lo armado como dato (`FieldsFromTarget` y `ReadTargetFieldsAsync`), `AssistantActionScreen` con su traducción en `AssistantActionScreenRoutes.RouteOf`, `AssistantActionDeclarationTests`, `AssistantActionContractTests` con su `IAssistantActionScenarioSource` en `TestFeatures/AssistantActions/`, `RoleActionSource` y, en el front, `useAssistantProposal` en `src/shared/assistant-actions/` y los adaptadores en `src/app/assistantActionComposition.ts`.
- **E12:** `FormsPersonalDataPurgeTests`, que copia `PersonalDataPurgeTests` (0062); la exportación de ejemplos a `docs/contracts/examples/forms.json` y su guarda; `FormCatalog.cs`, `FormCatalogConfiguration.cs`, `FormCatalogService.cs`, `IFormCatalogRepository.LockAsync(ids)`, `FormCatalogReader.cs`, `FormCatalogFiltersPolicy.cs`, `UniqueKeys.cs` del módulo, `BusinessFormCatalogsController.cs`, `POST /catalogs/previews` en `FormCatalogSourceService` y `FormCatalogPreviewBuilder`, y `Forms.Catalog.SampleMemberNotFound`; `IMemberDirectoryReader` y `MemberDirectoryReader`; `test-e2e-real-forms.mjs` y `recorrido-usuario-forms.mjs`.
- **E13:** `FormCatalogField.cs`, `FormCatalogFieldEditor.cs` y `FormCatalogFieldValuePolicy.cs`; `FieldsJson` y `FieldValuesJson`, un mapa de clave a valor canónico con GIN `jsonb_path_ops`; `Forms.Catalog.SourceInUse`; en el front, `components/catalog/CatalogFieldsDialog.tsx`, `CatalogCombo.tsx` y `F/src/shared/ui/ColumnsMenu.tsx`.
- **E14:** las preguntas del borrador (`fieldId`, `type`, `catalogId?`, `presentation?`) en `FormDraft.cs`, `FormDraftEditor.cs`, `FormPublicationPolicy.cs` (lo comprueba) y `FormStructuredVersionBuilder.cs` (lo traduce al canal); `FormRecordValuesBuilder.cs`, que sella los campos y que escribe `FormRecordWriter.cs`; `FormOfferBuilder.cs`, que lee una fila más que el tope; `offerProblems` y `StructuredFormChoice.OfferProblems`; `publication-checks` con `issues[]` y `changes[]`, sin `warnings`; `FormPublicationService.cs`; `IFormReader.cs`; `FormOfferErrors.cs`; `Forms.Catalog.FieldInUse` con su lista `uses` (`presentation`) y `forms[]`, nulo sin `forms.read`, e `ItemInUse` con `records` en su lista `uses`; `CatalogCombo.tsx` con el origen, el estado y la consulta como parámetros; `docs/guides/quitar-formularios.md`; el Meta simulado de B12; en el front, `PublishDialog.tsx`, `CatalogQuestionFields.tsx`, con la zona plegada (145), y `SendFormDialog.tsx`, en `src/modules/whatsapp/chats/components/`.
- **E15:** `FormRecordColumnsBuilder` con las claves `field:<fieldId>:<clave>`, `FormRecordSheetBuilder` con todas o las visibles, la ruta de columnas con `catalogField?{key, name}`, `FormRecordsPage.tsx` y `RecordValues.tsx`, y «Columnas» en la URL con su valor por defecto por columna.

### K1 · Publicar

El Back publica el contrato y regenera `docs/contracts/openapi.json`; el Front corre `npm run contracts`, sin tipos a mano. Cada tarea del Back graba con la exportación de la E12 los ejemplos reales de sus respuestas nuevas o cambiadas, con errores y vacíos, en `docs/contracts/examples/forms.json`.

**Texto para el chat de Contrato**

```text
Leé AGENTS.md, docs/plans/2026-11-08-etapa-16-datos-de-las-personas.md y la spec 16 con su parte. Hacé K0: confirmá la lista contra el código y anotá cada diferencia en «Cambios al contrato». Después K1: publicá rutas, permiso, errores con sus textos es/en y precisiones, generá openapi.json y avisá a la Guía para el npm run contracts del front. No programes la lógica. Reglas: las de «Forma de trabajo» de este plan.
```

## Back

Cada servicio público va en `OperationLog.RunAsync`, sin valores ni opciones en los logs; cada método que escribe abre una sola UoW (bloqueos, lecturas, reglas y escrituras). El aviso de fin de membresía es un puerto neutral, y cada ruta nueva lleva su test de aislamiento.

1. **B1 · Dominio, errores y permiso (R: permisos).** `D/Forms/FormPersonDataDefinition.cs`, `FormPersonDataValues.cs`, `FormRecipientFilter.cs` y `FormPersonDataErrors.cs`; suma los errores del borrador y de la oferta a los de la E14 (`FormDraftErrors.cs` y `FormOfferErrors.cs`); el permiso en `Permissions.cs`, `Permissions{,.en}.resx`, con `Area.formpersondata`, «Datos de las personas» (*People data*), para su área en los permisos de un rol (260 y 257), sin nada incluido porque depende de otra área, y el seed. Copia `D/Forms/FormCatalog.cs` [E12]. Tests: 20 contando solo los activos (105); la clave, su formato, repetida y fija al guardar (130); `PermissionTextsTests`.
2. **B2 · Tablas y migraciones (R: datos y aislamiento).** `I/Modules/Forms/Persistence/Configurations/FormPersonDataDefinitionConfiguration.cs` y `FormPersonDataValuesConfiguration.cs`, con `UniqueKeys.FormPersonDataName` y `FormPersonDataKey`; migraciones `<fecha>_FormPersonData.cs` y `<fecha>_SystemRoleFormPersonDataPermissions.cs`, con el SQL en una línea y un `Down` que se niega si hay datos; la excepción de la 0060 de la parte va anotada en la migración. Copia `FormCatalogConfiguration.cs` [E12] y `20261010203618_SystemRoleAssistantPermissions.cs`. Tests: RLS de las dos tablas; la migración, también hacia atrás; los roles existentes reciben el permiso.
3. **B3 · Definir (R: datos, por los bloqueos).** `A/Modules/Forms/Interfaces/Services/IFormPersonDataService.cs`, `A/Modules/Forms/Services/FormPersonDataService.cs` y `FormPersonDataEditor.cs`, con `IFormPersonDataRepository` y `FormPersonDataRepository` y los bloqueos de la precisión 6. El uso de un dato y «Lo usan» los lee `FormPersonDataReader`, en el borrador y la versión activa. Copia `FormCatalogService.cs` [E12]. Tests: dos personas crean el dato 20 a la vez; en uso por el borrador y por la versión activa; reactivar el 21; `count` exacto al cambiar el tipo; sin `forms.read`, `InUse` sin nombres; la fuente de un dato activo no se da de baja (`SourceInUse`).
4. **B4 · Valores por delta (R: datos).** `FormPersonDataValueEditor.cs`, `IFormPersonDataReader.cs` e `I/Modules/Forms/Persistence/Readers/FormPersonDataReader.cs`: ausente conserva, `null` limpia, un texto hasta 300 y una opción activa de la fuente. Copia `FormCatalogFieldValuePolicy.cs` [E13]. Tests: delta y `null`; la tabla ordena por un dato de texto y por uno de catálogo, con lo vacío al final (264); guardar sin cambios compara la versión y no toca ni audita valores ([concurrencia](../rules/concurrencia.md)); una opción dada de baja se conserva; dos guardados a la vez = 409; un miembro de dos organizaciones; la tabla paginada, sin correos ni miembros quitados.
5. **B5 · Fin de una membresía (R: datos).** `A/Interfaces/Integrations/Legal/IMembershipEndParticipant.cs` y `A/Models/Legal/MembershipEndContext.cs`; suma el aviso a `OrganizationUserRemover.cs`, `OrganizationUserAccessRemover.cs` y `MembershipDeletionParticipant.cs` (precisión 9); `A/Modules/Forms/Services/FormsMembershipEndParticipant.cs`, que borra la fila de valores; se registra en `FormsModule`. Suma `MemberId` a las pistas de `FormsPersonalDataPurgeTests` [E12], porque los valores son datos de una persona y ninguna columna lo dice, e inscribe `FormPersonDataValues`, purgada por `AccountDeletionWorker`: la borra el fin de la membresía (sacar a alguien, revocar la invitación de quien no entró y la baja de la cuenta). Copia `IAccountDeletionParticipant.cs`. Tests: sacar a alguien, revocar la invitación de quien no entró (con cuenta y sin ella) y la baja de la cuenta borran los valores en la misma UoW; sin el módulo, nada; `ModuleIsolationTests`.
6. **B6 · El papel de un campo.** Suma `role` a `FormCatalogField.cs` y `FormCatalogFieldEditor.cs` [E13], a lo que sella `FormRecordValuesBuilder.cs` [E14] y a `FormRecordColumnsBuilder.cs` [E15]. Copia esos. Tests: un campo que usa un filtro no se quita ni cambia de papel, tipo o fuente (lección 1); una respuesta vieja se lee como `Data`; «Todas las preguntas» trae los campos de filtro.
7. **B7 · Filtros en el borrador.** `A/Modules/Forms/Services/FormRecipientFilterPolicy.cs`; suma `recipientFilters` a `FormDraft.cs`, `FormDraftEditor.cs`, `FormPublicationPolicy.cs` y `FormStructuredVersionBuilder.cs` [E14], con los nombres en la lectura. Copia `FormCatalogFiltersPolicy.cs` [E12]. Tests: cada motivo de `RecipientFilterInvalid`; el valor fijo contra su fuente (lección 3); editar conserva el `FieldId`; cambiar un filtro es una pregunta cambiada en `changes[]` (lección 6).
8. **B8 · La oferta filtrada, en SQL (R: lo que sale a WhatsApp).** Suma a `FormOfferBuilder.cs` [E14] y `FormCatalogReader.cs` [E12]: resuelve al miembro real, filtra con `FieldValuesJson @>` antes del tope y lee una fila más; un cliente con un filtro según quien lo recibe da `NotForCustomers`. Copia esos. Tests: dos zonas; sin el dato; un valor que no es de la fuente actual; un filtro roto; un cliente con filtros fijos y con uno según quien lo recibe; el operador ve el motivo y la cantidad, nunca las opciones; nunca la lista entera; 201 opciones; 10.000 opciones con EXPLAIN; la vista oficial con los fijos y sin los según quien lo recibe (176).
9. **B9 · La vista previa y el máximo (R: permisos y aislamiento).** Las dos rutas de catálogos, en `FormCatalogSourceService` y `FormCatalogPreviewBuilder` [E12] y en `FormPersonDataReader.cs`, con la cuenta de la precisión 7. Copia `POST …/previews` [E12]. Tests: `Ready`, `RecipientDataMissing` y `FilterUnavailable`; no escribe ni toma bloqueos; sin `formcatalogs.read`, 403 (lección 4); una persona de otra organización; el máximo y las personas sin el dato, con los filtros sin guardar, iguales a los avisos de publicar.
10. **B10 · Publicar: problemas y avisos.** Suma a `FormPublicationService.cs` [E14] los `warnings` y los problemas nuevos, y a `IMemberDirectoryReader.cs` y `MemberDirectoryReader.cs` [E12] los miembros activos con un permiso, con la cuenta de B9. Copia esos. Tests: un filtro fijo que deja más de 20 en «elegir varias» frena (lección 2); con un filtro según quien lo recibe, un catálogo de más de 200 se publica; el máximo, solo si pasa el límite o da cero (157); personas sin el dato; para clientes frena y para los dos avisa.
11. **B11 · Una opción en uso no se borra.** Suma `forms` y `people` a la lista `uses` de `ItemInUse`, en el guardado de `FormCatalogService.cs` [E12], leídos con `IFormReader` [E14] y `FormPersonDataReader`. Copia `uses: records` de la E14. Tests: un filtro fijo del borrador y uno de la versión activa; una persona que la tiene; las dos se dan de baja.
12. **B12 · Rutas y contratos (R: permisos).** `P/Modules/Forms/Controllers/BusinessFormPersonDataController.cs`, los contratos de la parte, las dos rutas en `BusinessFormCatalogsController.cs` [E12] y los ejemplos en `FormsContractContributor.cs`; `AuditSummary` de las dos tablas en `Audit{,.en}.resx`, con su línea en `quitar-formularios.md`; las relaciones en `GrowingCollectionContractTests`. Copia `BusinessFormCatalogsController.cs` [E12]. Tests: cada ruta con 401, 403, feature apagada, validación, 409 y paginado; `values` sin uno de los dos permisos da 403; ejemplos exportados.
13. **B13 · Acciones del asistente (R: permisos)** ([0068](../decisions/0068-acciones-del-asistente.md) y su [receta](../guides/agregar-una-accion-al-asistente.md)). `A/Modules/Forms/Services/FormPersonDataActionSource.cs`, registrada en `FormsModule.cs`: `formpersondata.create@1` y `formpersondata.edit@1` (`Dialog`, el diálogo del dato, con `formpersondata.manage`) y `formpersondata.values.edit@1` (`Page`, la pestaña «Datos», con `users.manage`). Sus campos: en crear, nombre (`Text`, 80), clave (`Text`, 40; su campo no se llama `key`, que `AssistantActionDeclarationTests` frena), tipo (`Choice`: Texto o De un catálogo) y catálogo (`Choice` de los catálogos a mano activos, que depende del tipo); en editar, su destino y los mismos sin la clave, que no cambia, más «Dato activo» (`Boolean`): con valores, el diálogo pide confirmar el borrado como siempre, y la propuesta nunca lo confirma. El destino de `values.edit` es la persona, y la acción es lo armado como dato (`FieldsFromTarget`): `ReadTargetFieldsAsync` da sus campos, que salen de los datos activos de la organización, uno de texto como `Text` (300) y uno de catálogo como `Record` (una opción activa de su fuente). Con sus pantallas en `AssistantActionScreen` y su traducción en `AssistantActionScreenRoutes.RouteOf`; sus textos `Action.*` en `FormsTexts{,.en}.resx` y su escenario en `TestFeatures/AssistantActions/`. Copia `RoleActionSource.cs`. Tests: los de arquitectura de las acciones y la batería genérica.

**Texto para el chat del Back**

```text
Leé AGENTS.md, docs/plans/2026-11-08-etapa-16-datos-de-las-personas.md, la spec 16 con su parte, la decisión 264 de la hoja de ruta y las fichas de su «Qué leer». Después de K1, hacé B1 a B13 en orden con sus moldes, un test con dos actores por bloqueo y los ejemplos de tus respuestas; la revisión adversarial de las tareas (R) va después, en la revisión de la etapa; no toques el front ni la tabla de estado del plan. Reglas: las de «Forma de trabajo» de este plan.
```

## Front

Todo va en `src/modules/forms`, con i18n es/en, los tipos generados, TanStack Query y axe; el núcleo suma solo las pestañas de la ficha. Lo que se elige de un catálogo usa `CatalogCombo.tsx` [E13], sin otro selector (lección 5).

1. **F1 · Tipos y llamadas.** `api/personData.ts`, y las dos rutas de catálogos en `api/catalogs.ts` [E12]. Copia la API de la E15. Tests: zod estricto con los ejemplos exportados.
2. **F2 · «Datos de las personas».** `pages/PersonDataPage.tsx`; suma a `registration.ts` `formpersondata.manage` en sus permisos, la ruta `/org/datos-de-las-personas`, en Administración, con ese permiso y la feature, y sus recursos; pasa a `CatalogCombo.tsx` [E13 y E14] la fuente, `GET /person-data/catalogs`. Tableros `FRM-Datos-Personas` y `M-FRM-Datos-Personas`. Tests: el combo sin `formcatalogs.read`; el tipo en la pieza (262); Tipo y Catálogo en sus columnas, y en el teléfono ningún dato junto a otro con «·» (263); las dos tablas ordenan, y «Personas» por un dato, con `sortAttributeId` (264); sin `users.read`, la línea que lo dice; el ⋮ de cada fila, sin ✎ (261), y sin `users.manage`, el de una persona no ofrece editar; «De baja» en la columna «Estado», nunca debajo del nombre (206); el tope de 20 con su motivo, que en el teléfono se abre con un toque (211); en uso, grisado; confirmar el borrado de valores; buscar y ninguna coincide; axe.
3. **F3 · La pestaña «Datos».** `tabs/MemberDataTab.tsx` y `useMemberData.ts`; suma `userDetailTabs` a `src/shared/modules/types.ts`, su lectura a `useModules.ts` y las pestañas a `UserDetailPage.tsx`, con `Page`. Tableros `FRM-Usuario-Datos` y `M-FRM-Usuario-Datos`. Tests: sin un módulo que aporte, no hay pestañas; se ve con `users.manage`; guarda aparte, solo si cambió; salir con cambios pregunta; un error queda en la pestaña; «De baja» en una opción dada de baja; `composition`.
4. **F4 · «Papel» y los motivos de borrar.** Suma a `CatalogFieldsDialog.tsx` [E13], y a `OptionsSection.tsx` y `OptionsDialog.tsx` [E12] los motivos `forms` y `people` debajo de la opción, como el de la E14. Tableros `FRM-Catalogo-16` y `M-FRM-Catalogo-16`. Tests: en uso, el motivo debajo; «Papel» en la pieza (262); el tipo y el papel en sus columnas de la lista (263); los dos motivos nuevos.
5. **F5 · «Qué opciones ve cada persona».** Suma a `CatalogQuestionFields.tsx` [E14]. Tableros `FRM-Editor-16` y `M-FRM-Editor-16`. Tests: un solo «Agregar filtro ▾», con sus dos opciones y sus motivos; fijo y según quien lo recibe, cada uno en la pieza (262); guardar uno sin completar marca solo lo que falta (O16); la zona plegada, con su línea, que se abre sola con un error o un aviso (145); la vista previa en dos columnas (138), el máximo y las personas sin el dato se actualizan solos; sin `formcatalogs.read`, sin vista previa; «Cargar los datos» solo con `formpersondata.manage` y `users.manage` (269).
6. **F6 · Publicar, enviar y «Columnas».** Suma a `PublishDialog.tsx` y `SendFormDialog.tsx` [E14] y a `FormRecordsPage.tsx` [E15]. Tableros `FRM-Publicar-16`, `WA-Chats-Formulario-16`, `M-WA-Chats-Formulario-16`, `FRM-Respuestas-16` y `M-FRM-Respuestas-16`. Tests: la zona «Avisos» no frena; el máximo, solo si no entra o da cero (157); el motivo al mandar, con el dato; las subcolumnas de un filtro, apagadas; el teléfono sin «Columnas».
7. **F7 · Las propuestas del asistente (B13).** `useAssistantProposal` en `PersonDataPage.tsx`, para el diálogo del dato, y en `MemberDataTab.tsx`. Copia el adaptador de Roles. Tests: todo lo propuesto se ve, y se manda lo que se ve.

**Texto para el chat del Front**

```text
Leé AGENTS.md del front, ../ArquitecturaBaseMutitenant/docs/plans/2026-11-08-etapa-16-datos-de-las-personas.md y la spec 16, con las decisiones 261 a 264 y 269 de la hoja de ruta. Esperá K1, corré npm run contracts y hacé F1 a F7 con los tipos generados, copiando los tableros aprobados de cada tarea; si a uno le falta un estado, seguí y avisale a la Guía. No toques el lienzo, las specs, el back ni la tabla de estado del plan; fuera de src/modules/forms, solo las pestañas de F3 y SendFormDialog.tsx. Reglas: las de «Forma de trabajo» de este plan.
```

## Revisión y cierre

Sin tareas: los hace el conductor ([conducir una etapa](../guides/conducir-una-etapa.md)). La lista de control de la revisión lleva un test por punto que aplica (2 a 10), más el riesgo de la [prueba integral de ArquitecturaBase](../backlog.md#lo-que-vio-la-prueba-integral-de-arquitecturabase): guardar un filtro sin completar se frena en la pantalla y marca solo lo que falta (O16). Al cerrar, `docs/features/formularios.md` suma la sección, y `docs/features/organizaciones.md`, el aviso de fin de membresía; cada carpeta nueva trae su `AGENTS.md` y `CLAUDE.md` desde que nace.

**Pendiente para la I1 de la 10:** la prueba con Meta de la spec (dos zonas, una persona sin el dato y una persona de dos organizaciones).

## Verificación de la etapa

Lo que recorre la verificación de esta etapa, el segundo hito, después del código listo ([conducir una etapa](../guides/conducir-una-etapa.md)). Cuando el cierre retira el plan, esta sección pasa a `docs/backlog.md`, a «Verificación de la etapa 16-datos-de-las-personas».

- **E2E real** (`F/scripts/test-e2e-real-forms.mjs` [E12]): con el Meta simulado de la E14, definir «Zona», cargarla, armar el filtro, publicar con avisos y mandar a quien tiene el dato y a quien no.
- **Recorrido** (`F/scripts/recorrido-usuario-forms.mjs` [E12]): `una-zona-para-cada-persona`, más sacar a una persona y revocar la invitación de otra con «Zona» cargada, con sus valores borrados.
- **Galería** (`F/scripts/capturas/etapa-16.json`), a 1440, 390 y 320: solo `FRM-Datos-Personas`, `FRM-Usuario-Datos`, `FRM-Catalogo-16`, `FRM-Editor-16`, `FRM-Publicar-16`, `WA-Chats-Formulario-16`, `FRM-Respuestas-16` y sus teléfonos.
- El retiro del módulo no corresponde.

## Relación con otras etapas

**Usa de las anteriores:** la lista de K0, con sus permisos y las acciones, y del núcleo, lo que nombran B5 y F3, y `AdvisoryLockExtensions`.

**Deja para las siguientes:**
- **Back:** lo de B1 a B13, en especial `FormRecipientFilterPolicy`, `recipientFilters` en el borrador y la versión, `FormOfferBuilder` con los filtros en SQL, `IFormPersonDataReader` con «Lo usan» de un dato, `IMembershipEndParticipant` y el papel `Filter` de un campo.
- **Front:** lo de F1 a F7, en especial `userDetailTabs`, la zona «Avisos» de `PublishDialog.tsx` y «Qué opciones ve cada persona» en `CatalogQuestionFields.tsx`.

## Cambios al contrato

**K0 (2026-12-06, back `136f7805`, front `a1eec47c`):** la lista de K0 está en el código con los nombres del plan, con la E14 y la E15 mergeadas. Estas son las diferencias:
- **Lo que la guía daba por faltante el 2026-12-03 ya existe.** La E14 y la E15 están programadas, y la fila de E12 a E14 de «Qué se verificó al arrancar» ya no vale. `AssistantActionScreenRoutes.RouteOf` es una clase dentro de `A/Modules/Assistant/Models/AssistantRouteKey.cs`. `IAssistantActionScenarioSource` está en `T/Api.IntegrationTests/TestFeatures/AssistantActions/AssistantActionScenario.cs`, y el escenario del módulo es `FormCatalogActionScenarios.cs`. B13 los usa con esos nombres.
- **La columna de la E15 trae `catalogField?{id, key, name}`** (`FormRecordCatalogFieldResponse`), no solo `{key, name}`. B6 suma `role` a esa forma, sin quitar `id`.
- **`CatalogTooLarge` en `issues[]` de `publication-checks`** ya trae el tope en `limit` y la cantidad en `length` (`FormPublicationIssueResponse`, E14). En la precisión 5, `count` es ese `length`: B10 y K1 no suman un campo nuevo.
- **`test-e2e-real-forms.mjs` y `recorrido-usuario-forms.mjs`** están en el front (`F/scripts/`), no en el back.

**K1 (2026-12-06):** las once rutas responden 501 hasta su tarea, y estas son las precisiones técnicas que tomó el contrato:
- **`InUse` trae sus preguntas en `forms`**, con la forma de `FieldInUse` (`FormCatalogFieldUsage`: `{formId, formName, fieldId, questionLabel, version}`, hasta 3, nulo sin `forms.read`), y no en `uses`, que en el problema ya es una lista de textos (`ItemInUse` y `FieldInUse`). El problema suma `count` (`ValueRemovalNotConfirmed`) y `dataName` (`RecipientDataMissing`).
- **`POST /person-data` devuelve 201 con la fila** (`FormPersonDataRow`); como no hay `GET /person-data/{id}`, B12 decide a dónde apunta `Location`. Los dos `PUT` devuelven `VersionResponse`.
- **Al leer, un valor es `{value, label, inactive}`**, con `inactive` siempre presente (falso en un texto). `roles[]` de `/values` son nombres.
- **`role` y `recipientFilters` son opcionales en las respuestas** (ausente es `Data` y sin filtros); `warnings[]` es obligatorio en `publication-checks`, y `dataName` de `offerProblems`, opcional. El filtro que se manda es `{fieldId, mode, personDataId?, value?}`, con `value` de hasta 300, y el que se lee suma `fieldName`, `personDataName` y `valueLabel`.
- **`RecipientFilterInvalid` y `RecipientFilterForCustomers`** se declaran también en `POST /forms` y en `POST /{id}/publications`; en las dos rutas de la oferta, `RecipientFilterInvalid` va en `filters.{j}`.
- **`SourceInUse` dice también los datos:** «Lo usan campos de otros catálogos o datos de las personas. Quitalos antes de darlo de baja.»

**Back (B1–B13), lo que cambió para quien sigue:**
- **Ninguna forma nueva en `openapi.json`** salvo el enum `AssistantRouteKey`, que suma `business.forms.persondata` (B13). B9 y B12 sacaron el 501 de las once rutas.
- **`POST /person-data` responde 201 con `Location` en `/person-data/{id}`**, la ruta del `PUT` (B12). `GET /person-data/options` lista los datos activos de catálogo (B12).
- **Con filtros, `TooManyOptions` informa las filas leídas (tope + 1)**, no el total; el 409 `RecipientDataMissing` al mandar trae `dataName` (B8).
- **`offer-previews`:** un filtro roto da 200 `FilterUnavailable`; uno sin forma, 400 `RecipientFilterInvalid` en `filters.{j}`; más de 20 filtros, 400 `Validation.Failed` en `filters`; la presentación rota, 400 en `presentation` con el texto del módulo. En `offer-maximums`, todo filtro que no sirve es 400 (B9).
- **Publicar:** `CatalogTooLarge` con fijos trae en `length` la cantidad exacta; `NoOptionsForRecipients` sale también con solo fijos (B10). `ItemInUse` suma `forms` y `people` (B11).
- **Acciones del asistente:** `formpersondata.create@1` (`name`, `code`, `type`, `catalog`), `formpersondata.edit@1` (`name`, `type`, `catalog`, `isActive`; `target.label` es el nombre) y `formpersondata.values.edit@1` (un campo por dato; `target.id` es el miembro y `version` 0 sin fila). La clave se llama `code` porque `AssistantActionDeclarationTests` prohíbe `key`. Código interno `Forms.PersonData.Ambiguous` (B13).
- **Núcleo:** `IMembershipEndParticipant.OnEndedAsync(MembershipEndContext)`, que avisan `OrganizationUserAccessRemover.NotifyEndedAsync` y `MembershipDeletionParticipant` (B5).

**Front (F1–F7):** `userDetailTabs` con `assistantActions` y `PageTab.keepMounted` en el núcleo; el front manda `role` en cada campo y `recipientFilters` en el borrador, con el valor fijo como lo escribe la persona (F3–F5, F7).
- **Los tipos generados se pusieron al día** con el `openapi.json` y el `assistant-actions.json` de B13 (`npm run contracts`). El back no cambió (F7).

**Revisión:** la forma del contrato no cambia, pero sí una conducta: `PUT /person-data/members/{memberId}` sobre una persona sin fila y sin ningún valor que guardar (en blanco, `null` o `values` vacío) responde 200 `{version: 0}` y no crea la fila ni la audita.

## Para decidir

Nada.
