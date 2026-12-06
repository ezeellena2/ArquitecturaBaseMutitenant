# E16 · Datos de las personas: guía por tarea (spec, parte)

**Estado:** cerrado · se cerró el 2026-12-06, con el código listo, con la [spec de la E16](16-datos-de-las-personas.md), de la que es parte; ella dice cómo se cerró y qué falta verificar. Tiene lo común y las tareas del contrato y del back del plan, que se retiró al cerrar y queda en la historia de git: sus archivos, su molde, su test, lo que no se hace y la tarea de la E14 o la E15 que espera cada una. Las del front están en la [guía del front](16-parte-guia-front.md). Cada tarea es una subtarea de KAN-194 en Jira, con el mismo texto.

## Guía por tarea

### Lo que vale para todas

**Qué se comprobó el 2026-12-03** (back `b48568d3`, front `6e229c55`):
- **La E14 y la E15 no están programadas.** No existen `FormDraft`, `FormDraftEditor`, `FormVersionCreator`, `FormOfferBuilder`, `FormPublicationService`, `FormRecordWriter`, `IFormReader`, `FormDraftErrors`, `FormOfferErrors` ni la guía para quitar Formularios. Tampoco `FormRecordColumnsBuilder` ni `FormRecordSheetBuilder`, y en el front, `PublishDialog.tsx`, `CatalogQuestionFields.tsx`, `SendFormDialog.tsx`, `FormRecordsPage.tsx` ni `RecordValues.tsx`. Lo marcado [E14] o [E15] espera a la tarea que lo crea, con el nombre de su guía ([E14](14-parte-guia-por-tarea.md), [E15](15-parte-guia-por-tarea.md)). La tabla de orden dice cuál.
- **Lo de la E12, la E13 y el núcleo existe,** con los nombres del plan y estas diferencias:
  - `RouteOf` está en `A/Modules/Assistant/Models/AssistantRouteKey.cs`, no en una clase `AssistantActionScreenRoutes`;
  - no hay `IAssistantActionScenarioSource`: los escenarios son `T/Api.IntegrationTests/TestFeatures/AssistantActions/*ActionScenarios.cs`, y el del módulo es `FormCatalogActionScenarios.cs`;
  - `FormCatalogActionSource.cs` ya existe en el módulo: es un molde más cercano que `RoleActionSource.cs` para B13;
  - las claves únicas del módulo están en `A/Modules/Forms/Interfaces/Persistence/UniqueKeys.cs`, e `IFormCatalogRepository.LockAsync(ids)` existe;
  - `IAccountDeletionParticipant.cs` está en `A/Interfaces/Integrations/Legal/`, junto a donde va `IMembershipEndParticipant.cs`.
- **Núcleo:** `UserDetailPage.tsx` no tiene pestañas, `F/src/shared/modules/types.ts` no tiene `userDetailTabs`, y `OrganizationUserRemover.RemoveAsync` corre dentro de la UoW de `OrganizationUserService`, sin punto de extensión (B5).
- **ADR 0074 (2026-12-03):** B13 sigue las reglas de su pilar 1: preparar en solo lectura, el permiso vivo de la ruta y la confirmación en la pantalla real. El plan no trae reportes ni MCP: esa infraestructura todavía no existe (KAN-335 y KAN-341).
- **Tableros:** los trece de la E16 están en el lienzo y aprobados (v187, decisión 286), redibujados el 2026-11-29. Ninguna tarea espera al lienzo.

**Abreviaturas:**
- `D/`, `A/`, `I/` y `P/` son `src/ArquitecturaBaseMultitenant.{Domain,Application,Infrastructure,Api}/`;
- `T/` es `tests/ArquitecturaBaseMultitenant.`;
- `F/` es `../ArquitecturaBaseMutitenantFront/`;
- [E12] a [E15] marcan lo que deja esa etapa.

**Cómo se trabaja cada tarea:**
1. Mirá `git log --grep "Tarea: 16-datos-de-las-personas/<id>"`: si tiene commit, no se repite. Mirá también que la tarea de la E14 o la E15 que espera tenga el suyo. Pasá el ticket a «In Progress».
2. Evaluala contra el código, la spec y el tablero, y dejá la evaluación como primer comentario del ticket. Frená solo por lo de producto, un plan o un tablero equivocados, un riesgo serio o una forma claramente mejor; lo técnico menor lo decidís vos.
3. Test dirigido en rojo, código y verde: `node scripts/arneses/verificar.mjs --sin-build --proyecto <P> --clase <C>`, con `--integracion` si es de integración. Después, `dotnet build ArquitecturaBaseMultitenant.slnx` sin advertencias. Las suites enteras no se corren.
4. Antes del commit, repasá lo tuyo con las listas de los tres cazadores (`CAZADORES`, en `.agents/workflows/etapa.js`).
5. Commit en `main`, solo con tus rutas, con las líneas `Tarea: 16-datos-de-las-personas/<id>` y `Jira: KAN-<n>`. Cerrá el ticket con un comentario: el commit, los tests que pasaron y los avisos.

**Bloques y PR:** salen seis PR, uno por bloque: contrato (K0–K1), back-1 (B1–B4), back-2 (B5–B8), back-3 (B9–B13), front-1 (F1–F4) y front-2 (F5–F7). Se arman como los de la E15, con la rama `e16/<bloque>` en una copia y `cherry-pick` por la línea `Tarea:`, y los mergea el usuario.
- El PR del contrato espera a que esté mergeado `e15/back-3` (y con él, todo el back de la E14 y la E15).
- El front-1 espera a `e14/front-2`, y el front-2, a `e15/front-1`.

**Premisas comunes:** las de la [§18.1 de la E14](14-parte-guia-por-tarea.md#181-lo-que-vale-para-todas) valen igual (capas y helpers, guardado, errores, accesos, concurrencia e idempotencia, tiempo y números, textos, logs, datos y dos versiones, carpetas nuevas y front). Estas son las propias de la E16:
- **Bloqueos, siempre en el orden de la precisión 6.** Cada bloqueo lleva un test con dos actores. Te frena `TransactionBoundaryTests`.
- **El `POST` que crea lleva `[Idempotent]`; los `PUT` piden `version` y responden 409** (`General.ConcurrencyConflict`). Las dos rutas de catálogos no escriben ni toman bloqueos.
- **Lo que sale a WhatsApp se filtra en SQL, antes del tope,** y nunca se trae la lista entera. El operador ve el motivo y la cantidad, nunca las opciones.
- **Los valores son datos de una persona:** se borran al terminar la membresía, en la misma UoW, y no van a los logs. Te frena `FormsPersonalDataPurgeTests`.
- **El núcleo no nombra Forms:** el fin de una membresía y las pestañas de la ficha son puntos neutrales. Te frena `ModuleIsolationTests`.
- **Sin `forms.read`,** `usedBy` y `InUse.uses` no nombran formularios ni preguntas (precisión 3).
- **Lo que manda sobre la spec:** el tablero aprobado del lienzo. Si choca con las decisiones 261 a 264 o la 269, manda la decisión.

**Fuera de la E16:** lo de «Fuera de esta etapa» de la spec, y la prueba con Meta, que queda para la I1 de la E10.

### Orden y dependencias

| Tarea | Repo | Espera a (E16) | Espera a (E14 y E15) |
| --- | --- | --- | --- |
| K0 | back | — | el back entero de la E14 y la E15, mergeado |
| K1 | back | K0 | E14 K1 (`FormDraftErrors`, `FormOfferErrors`, `publication-checks`); E15 K1 (la ruta de columnas) |
| B1 | back | K1 | E14 K1 |
| B2 | back | B1 | — |
| B3 | back | B2 | E14 B3 (el borrador) y B5 (la versión) |
| B4 | back | B3 | — |
| B5 | back | B4 | — |
| B6 | back | B5 | E14 B9 (`FormRecordWriter`); E15 B3 (`FormRecordColumnsBuilder`) y B8 (`FormRecordSheetBuilder`) |
| B7 | back | B6 | E14 B3 (`FormDraft`, `FormDraftEditor`) y B5 (`FormVersionCreator`) |
| B8 | back | B7 | E14 B4 (`FormOfferBuilder`), B7 (la vista oficial) y B8 (mandar) |
| B9 | back | B8 | — |
| B10 | back | B9 | E14 B5 (`FormPublicationService`) |
| B11 | back | B10 | E14 B3 (`IFormReader`) y B4 (`ItemInUse` con `records`) |
| B12 | back | B11 | E14 B11 (la guía para quitar Formularios) |
| B13 | back | B12 | — |
| F1 | front | K1 commiteado | — |
| F2 | front | F1 | E14 F4 (`CatalogCombo` con el origen como parámetro) |
| F3 | front | F2 | — |
| F4 | front | F3 | E14 F7 (el motivo debajo de la opción) |
| F5 | front | F4 | E14 F4 (`CatalogQuestionFields.tsx`) |
| F6 | front | F5 | E14 F5 (`PublishDialog.tsx`) y F8 (`SendFormDialog.tsx`); E15 F3 (`FormRecordsPage.tsx`) |
| F7 | front | F6 (las rutas de B13, con MSW mientras tanto) | — |

### Las tareas del contrato y del back

#### K0 · Confirmar lo que dejaron la base, la E12 a la E15 y las acciones

**Qué pasa.** El plan da por hecha la lista de K0, pero la E14 y la E15 no existen todavía. Arranca con los PR del back de las dos mergeados. Prioridad alta: bloquea todo.

**Cómo verlo.** `rg "FormOfferBuilder|FormPublicationService|FormRecordColumnsBuilder" src`.

**Dónde está.** La lista de K0 del plan y «Qué se comprobó», arriba.

**Qué hacer.**
- Confirmá cada pieza con el nombre del plan, sobre todo: las preguntas del borrador (`fieldId`, `type`, `catalogId?`, `presentation?`); que `FormOfferBuilder` lee una fila más que el tope; `offerProblems`; `publication-checks` con `issues[]` y `changes[]`; `FieldInUse` e `ItemInUse` con su lista `uses`; las claves de columna de la E15.
- Anotá en «Cambios al contrato» las diferencias de «Qué se comprobó» (`AssistantRouteKey.RouteOf`, los escenarios) y las que encuentres, y ajustá la tarea que las usa.

**Qué no hacer.** No programes nada, y no cambies la E14 ni la E15 desde acá.

**Cómo se comprueba.** «Cambios al contrato» tiene cada diferencia, o «Sin diferencias» con la fecha y el commit.

#### K1 · Publicar el contrato de la E16

**Qué pasa.** No existen las rutas de los datos, el permiso, los errores ni los cambios a las rutas de la E14 y la E15. Prioridad alta: bloquea B1 y F1.

**Cómo verlo.** `docs/contracts/openapi.json` no tiene `/person-data`.

**Dónde está.**
- `P/Modules/Forms/Controllers/BusinessFormPersonDataController.cs` (nuevo) y las dos rutas en `BusinessFormCatalogsController.cs` [E12];
- los contratos de «Archivos que los pasos no nombran», en la [parte](16-parte-datos-y-contrato.md#archivos-que-los-pasos-no-nombran);
- los errores en `D/Forms/` y sus textos en `FormsTexts.resx` y `.en.resx`;
- `formpersondata.manage` en `Permissions.cs` y en `Permissions.resx` y `.en.resx`, con `Area.formpersondata`.

Copia el K1 de la E14.

**Qué hacer.**
1. Las once rutas del plan, con su permiso, `[Idempotent]` donde dice y `version` en los `PUT`. Responden 501 hasta su tarea. `GET /person-data/values` pide dos permisos.
2. Los quince errores, con los textos de la tabla del plan, y los cambios a `SourceInUse`, `FieldInUse` e `ItemInUse`.
3. El permiso, sin `Includes` (depende de otra área), con sus textos.
4. Los cambios a las rutas de la E14 y la E15: `fields[].role`, `questions[].recipientFilters`, `warnings[]`, los motivos nuevos de `offerProblems` y `role` en las columnas y el detalle, con las precisiones 1 a 11. Cada lista anidada declara su tope en `GrowingCollectionContractTests`.
5. El build regenera `openapi.json`. Avisá al front que corra `npm run contracts`.

**Qué no hacer.** Nada de lógica ni cuota propia.

**Cómo se comprueba.** El build sin advertencias, `PermissionTextsTests`, `ResourceParityTests`, `AccessDeclarationTests`, `GrowingCollectionContractTests` y, de integración, `ExplicitRouteInventoryTests`.

#### B1 · Dominio, errores y permiso

**Qué pasa.** No existen el dato de una persona, sus valores ni el filtro por destinatario. Prioridad alta. Riesgo: permisos. Espera al K1 de la E14.

**Cómo verlo.** `rg "FormPersonDataDefinition" src` no da nada.

**Dónde está.** `D/Forms/FormPersonDataDefinition.cs`, `FormPersonDataValues.cs`, `FormRecipientFilter.cs` y `FormPersonDataErrors.cs`; los errores del borrador y de la oferta en `FormDraftErrors.cs` y `FormOfferErrors.cs` [E14]; el seed de `TenantAdmin`. Copia `D/Forms/FormCatalog.cs` [E12].

**Qué hacer.** Suma lo que K1 no dejó. El tope de 20 cuenta solo los activos (105). La clave: su formato, que no se repita y que quede fija al guardar (130).

**Qué no hacer.** No le pongas `Includes` al permiso.

**Cómo se comprueba.** 20 contando solo los activos; la clave (formato, repetida y fija); `PermissionTextsTests`.

#### B2 · Tablas y migraciones

**Qué pasa.** No hay tablas para los datos ni para sus valores. Prioridad alta. Riesgos: datos y aislamiento.

**Cómo verlo.** `rg "FormPersonData" src/*/Infrastructure` no da nada.

**Dónde está.**
- `I/Modules/Forms/Persistence/Configurations/FormPersonDataDefinitionConfiguration.cs` y `FormPersonDataValuesConfiguration.cs`;
- `FormPersonDataName` y `FormPersonDataKey` en `A/Modules/Forms/Interfaces/Persistence/UniqueKeys.cs`;
- las migraciones `<fecha>_FormPersonData.cs` y `<fecha>_SystemRoleFormPersonDataPermissions.cs`.

Copia `FormCatalogConfiguration.cs` [E12] y `20261010203618_SystemRoleAssistantPermissions.cs`.

**Qué hacer.** Las tablas de «Datos» de la [parte](16-parte-datos-y-contrato.md#datos), `ITenantOwned`, con RLS y `GRANT`. El SQL va en una línea; el `Down` se niega si hay datos, y la excepción de la 0060 queda anotada en la migración.

**Qué no hacer.** Una migración por vez: si otra sesión generó una, regenerá la tuya encima.

**Cómo se comprueba.** El aislamiento de las dos tablas; la migración, también hacia atrás; los roles existentes reciben el permiso; `ModelSnapshotTests`.

#### B3 · Definir un dato

**Qué pasa.** No se puede crear ni editar un dato. Prioridad alta. Riesgo: datos, por los bloqueos. Espera al B3 y al B5 de la E14.

**Cómo verlo.** `rg "FormPersonDataService" src` no da nada.

**Dónde está.**
- `A/Modules/Forms/Interfaces/Services/IFormPersonDataService.cs`, y en `A/Modules/Forms/Services/`, `FormPersonDataService.cs` y `FormPersonDataEditor.cs`;
- `IFormPersonDataRepository` y `FormPersonDataRepository`;
- `FormPersonDataReader` lee el uso y «Lo usan», en el borrador y en la versión activa.

Copia `FormCatalogService.cs` [E12].

**Qué hacer.** Los bloqueos de la precisión 6: las definiciones de la organización (con `AdvisoryLockExtensions`), el dato y su fuente. Cambiar el tipo con valores pide confirmar, con el `count` exacto.

**Qué no hacer.** La fuente de un dato activo no se da de baja (`SourceInUse`).

**Cómo se comprueba.** Dos personas crean el dato 20 a la vez; en uso por el borrador y por la versión activa; reactivar el 21; el `count` exacto al cambiar el tipo; sin `forms.read`, `InUse` sin nombres; `SourceInUse`.

#### B4 · Valores por delta

**Qué pasa.** No se pueden cargar los datos de una persona. Prioridad alta. Riesgo: datos.

**Cómo verlo.** `rg "FormPersonDataValueEditor" src` no da nada.

**Dónde está.** `FormPersonDataValueEditor.cs`, `IFormPersonDataReader.cs` e `I/Modules/Forms/Persistence/Readers/FormPersonDataReader.cs`. Copia `FormCatalogFieldValuePolicy.cs` [E13].

**Qué hacer.**
- Ausente conserva, `null` limpia, un texto tiene hasta 300 y una opción tiene que ser una activa de la fuente.
- La tabla ordena en SQL por la persona o por un dato (precisión 11), con lo vacío al final y el desempate por la persona.
- Guardar sin cambios compara la versión, y no toca ni audita los valores ([concurrencia](../../rules/concurrencia.md)).

**Qué no hacer.** No muestres correos ni miembros que se fueron.

**Cómo se comprueba.** El delta y `null`; el orden por un dato de texto y por uno de catálogo; guardar sin cambios; una opción dada de baja se conserva; dos guardados a la vez dan 409; un miembro de dos organizaciones; la tabla paginada.

#### B5 · Fin de una membresía

**Qué pasa.** Cuando una persona deja la organización, sus valores quedan. Prioridad alta. Riesgo: datos.

**Cómo verlo.** No existe `IMembershipEndParticipant`.

**Dónde está.**
- `A/Interfaces/Integrations/Legal/IMembershipEndParticipant.cs` y `A/Models/Legal/MembershipEndContext.cs`;
- el aviso en `OrganizationUserRemover.cs`, `OrganizationUserAccessRemover.cs` y `MembershipDeletionParticipant.cs` (precisión 9);
- `A/Modules/Forms/Services/FormsMembershipEndParticipant.cs`, registrado en `FormsModule`;
- `MemberId` en las pistas de `FormsPersonalDataPurgeTests` [E12], y `FormPersonDataValues` inscripta.

Copia `IAccountDeletionParticipant.cs`.

**Qué hacer.** El participante corre en la UoW y el alcance del llamador. Al revocar, avisa cuando el miembro queda `Invited` sin invitaciones pendientes, tenga cuenta o no.

**Qué no hacer.** El núcleo no nombra Forms, y no abras otra UoW.

**Cómo se comprueba.** Sacar a alguien, revocar la invitación de quien no entró (con cuenta y sin ella) y la baja de la cuenta borran los valores en la misma UoW; sin el módulo, nada; `ModuleIsolationTests`.

#### B6 · El papel de un campo

**Qué pasa.** Un campo de catálogo no sabe si es un dato o un filtro. Prioridad media. Espera al B9 de la E14 y al B3 y el B8 de la E15.

**Cómo verlo.** `FormCatalogField.cs` no tiene `Role`.

**Dónde está.** `role` en `FormCatalogField.cs` y `FormCatalogFieldEditor.cs` [E13], en lo que sella `FormRecordWriter.cs` [E14] y en `FormRecordColumnsBuilder.cs` [E15]. Copia esos.

**Qué hacer.** Una respuesta vieja se lee como `Data`. La planilla oculta por defecto las subcolumnas de un `Filter` (precisión 10), y «Todas las preguntas» del Excel las trae.

**Qué no hacer.** Un campo que usa un filtro no se quita ni cambia de papel, tipo o fuente (lección 1).

**Cómo se comprueba.** El campo en uso; la respuesta vieja; «Todas las preguntas».

#### B7 · Filtros en el borrador

**Qué pasa.** Una pregunta de catálogo no puede filtrar sus opciones. Prioridad alta. Espera al B3 y al B5 de la E14.

**Cómo verlo.** `rg "recipientFilters" src` no da nada.

**Dónde está.** `A/Modules/Forms/Services/FormRecipientFilterPolicy.cs`; `recipientFilters` en `FormDraft.cs`, `FormDraftEditor.cs` y `FormVersionCreator.cs` [E14], con los nombres en la lectura. Copia `FormCatalogFiltersPolicy.cs` [E12].

**Qué hacer.** Cada motivo de `RecipientFilterInvalid`. El valor fijo se valida contra su fuente con `FormCatalogFieldValuePolicy` (precisión 4). «Según quien lo recibe» pide un campo «De un catálogo» y un dato con la misma fuente.

**Qué no hacer.** Editar no cambia el `FieldId`.

**Cómo se comprueba.** Cada motivo; el valor fijo contra su fuente (lección 3); editar conserva el `FieldId`; cambiar un filtro es una pregunta cambiada en `changes[]` (lección 6).

#### B8 · La oferta filtrada, en SQL

**Qué pasa.** La oferta manda todas las opciones del catálogo. Prioridad alta. Riesgo: lo que sale a WhatsApp. Espera al B4, el B7 y el B8 de la E14.

**Cómo verlo.** `FormOfferBuilder.cs` [E14] no lee filtros.

**Dónde está.** `FormOfferBuilder.cs` [E14] y `FormCatalogReader.cs` [E12]. Copia esos.

**Qué hacer.** Resolvé al miembro real, filtrá con `FieldValuesJson @>` antes del tope y leé una fila más. Un cliente con un filtro según quien lo recibe da `NotForCustomers`. La vista oficial lleva los filtros fijos y no los según quien lo recibe (176).

**Qué no hacer.** Nunca la lista entera, y el operador nunca ve las opciones.

**Cómo se comprueba.** Dos zonas; sin el dato; un valor que no es de la fuente actual; un filtro roto; un cliente con filtros fijos y con uno según quien lo recibe; 201 opciones; 10.000 opciones con EXPLAIN; la vista oficial.

#### B9 · La vista previa y el máximo

**Qué pasa.** Quien arma la pregunta no ve qué le llega a cada persona. Prioridad alta. Riesgos: permisos y aislamiento.

**Cómo verlo.** `POST /catalogs/{id}/offer-previews` responde 501.

**Dónde está.** `FormCatalogSourceService` y `FormCatalogPreviewBuilder` [E12], y `FormPersonDataReader.cs`. Copia `POST …/previews` [E12].

**Qué hacer.** El máximo se cuenta en SQL, como dice la precisión 7, con los filtros sin guardar.

**Qué no hacer.** No escribe ni toma bloqueos.

**Cómo se comprueba.** `Ready`, `RecipientDataMissing` y `FilterUnavailable`; sin `formcatalogs.read`, 403 (lección 4); una persona de otra organización; el máximo y las personas sin el dato, iguales a los avisos de publicar.

#### B10 · Publicar: problemas y avisos

**Qué pasa.** Publicar no avisa de las personas sin el dato. Prioridad media. Espera al B5 de la E14.

**Cómo verlo.** `publication-checks` no tiene `warnings`.

**Dónde está.** `FormPublicationService.cs` [E14]; los miembros activos con un permiso en `IMemberDirectoryReader.cs` y `MemberDirectoryReader.cs` [E12], contados en SQL sobre el `text[]` de los roles. Copia esos.

**Qué hacer.** Los `warnings` y los problemas nuevos, con `dataName` y `CatalogTooLarge` de la precisión 5.

**Qué no hacer.** Un aviso no frena la publicación.

**Cómo se comprueba.** Un filtro fijo que deja más de 20 en «elegir varias» frena (lección 2); con un filtro según quien lo recibe, un catálogo de más de 200 se publica; el máximo, solo si pasa el límite o da cero (157); personas sin el dato; para clientes frena y para los dos avisa.

#### B11 · Una opción en uso no se borra

**Qué pasa.** Se puede borrar una opción que usa un filtro o que tiene una persona. Prioridad media. Espera al B3 y al B4 de la E14.

**Cómo verlo.** `ItemInUse` no tiene `forms` ni `people` en su lista `uses`.

**Dónde está.** El guardado de `FormCatalogService.cs` [E12], que lee con `IFormReader` [E14] y `FormPersonDataReader`. Copia el `uses: records` de la E14.

**Qué hacer.** `forms` y `people` van al final de la lista `uses`, en ese orden.

**Qué no hacer.** No impidas dar de baja la opción: solo borrarla.

**Cómo se comprueba.** Un filtro fijo del borrador y uno de la versión activa; una persona que la tiene; las dos se pueden dar de baja.

#### B12 · Rutas y contratos

**Qué pasa.** Cada tarea conecta su ruta, pero faltan los ejemplos, la auditoría y la ficha. Prioridad media. Riesgo: permisos. Espera al B11 de la E14.

**Cómo verlo.** Alguna ruta de K1 todavía responde 501.

**Dónde está.** `BusinessFormPersonDataController.cs`, los ejemplos en `FormsContractContributor.cs`, el `AuditSummary` de las dos tablas en `Audit.resx` y `.en.resx`, su línea en la guía para quitar Formularios y las relaciones en `GrowingCollectionContractTests`. Copia `BusinessFormCatalogsController.cs` [E12].

**Qué hacer.** Los ejemplos reales, con errores y vacíos, en `docs/contracts/examples/forms.json`.

**Qué no hacer.** Sin lógica en el controller.

**Cómo se comprueba.** Cada ruta con 401, 403, la feature apagada, la validación, 409 y el paginado; `values` sin uno de los dos permisos da 403; `FormsContractExamplesTests`.

#### B13 · Acciones del asistente

**Qué pasa.** El asistente no puede proponer un dato ni cargar los de una persona. Prioridad media. Riesgo: permisos.

**Cómo verlo.** `rg "formpersondata.create" src` no da nada.

**Dónde está.**
- `A/Modules/Forms/Services/FormPersonDataActionSource.cs`, registrada en `FormsModule.cs`;
- las pantallas en `AssistantActionScreen` y su ruta en `AssistantRouteKey.RouteOf`;
- los textos `Action.*` en `FormsTexts.resx` y `.en.resx`;
- el escenario en `T/Api.IntegrationTests/TestFeatures/AssistantActions/`.

Copia `FormCatalogActionSource.cs` y `FormCatalogActionScenarios.cs`, con la receta de [agregar una acción](../../guides/agregar-una-accion-al-asistente.md).

**Qué hacer.** Las tres acciones de B13 del plan, con sus campos tal cual: la clave no se llama `key`, y `values.edit` es lo armado como dato (`FieldsFromTarget` y `ReadTargetFieldsAsync`). Las reglas del pilar 1 del ADR 0074.

**Qué no hacer.** La propuesta nunca confirma el borrado de valores.

**Cómo se comprueba.** `AssistantActionDeclarationTests`, `AssistantActionContractTests` y la batería genérica.
