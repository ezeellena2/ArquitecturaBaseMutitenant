# E15 · Respuestas: guía por tarea (spec, parte)

**Estado:** cerrado · se cerró el 2026-12-05, con el código listo, con la [spec de la E15](15-respuestas.md), de la que es parte; ella dice cómo se cerró y qué falta verificar. Tiene lo común y las tareas del contrato y del back del plan, que se retiró al cerrar y queda en la historia de git: sus archivos, su molde, su test, lo que no se hace y la tarea de la E14 que espera cada una. Las tareas del front están en la [guía del front](15-parte-guia-front.md). Cada tarea es una subtarea de KAN-193 en Jira, con el mismo texto.

## Guía por tarea

### Lo que vale para todas

**Qué se comprobó el 2026-12-03** (back `f1841160`, front `6e229c55`):
- **La E14 no está programada.** No existen `FormDefinitions`, `FormVersions`, `FormRecords`, `FormRecordValues`, `FormRecordWriter`, `IFormReader`, `BusinessFormsController`, `FormsAccountDeletionParticipant` ni `WhatsAppFlowSessions`. En el front tampoco existen `FormsPage.tsx`, `FormPage.tsx`, `lib/formTabs.ts` ni `api/forms.ts`. Lo marcado [E14] espera a la tarea de la E14 que lo crea, con el nombre de su [guía](14-parte-guia-por-tarea.md). La tabla de orden de abajo dice cuál.
- **Lo de la E12, la E13 y el núcleo existe,** con los nombres del plan y estas diferencias:
  - `IMemberDirectoryReader` ya tiene `ListCompaniesByIdAsync`. B5 no suma las empresas por id, solo la búsqueda de cuentas por nombre.
  - `IStructuredContactSource` tiene `FindAsync(contactId)`, de a uno. B5 suma el lote y la búsqueda.
  - La barrera es `FormWorkLease`, con `Kind` (`Preview`, `Apply` o `Export`) y el índice único `(TenantId, UserId)`. `I/Modules/Forms/Persistence/Repositories/FormWorkLeaseStore.cs` hace `ON CONFLICT ("TenantId", "UserId")` y devuelve `FormCatalogImportErrors.Busy` y `TooManyAtOnce`. El plan no nombra el store: B2 cambia el conflicto para que sea por carril, y B8 hace que el carril `Records` devuelva los errores de `FormRecordExportErrors`.
  - La prueba de volumen de la E12 es `T/Api.IntegrationTests/Modules/Forms/FormCatalogVolumeTests.cs`. Los ejemplos del contrato los exporta `FormsContractExamplesTests` y los cuida `FormsContractExamplesCoverageTests`.
  - `ApplySearch` está en `I/Persistence/Extensions/SearchFunctions.cs`, y `FormCatalogReader.cs` lo usa.
- **Permisos:** `Permissions.Forms` tiene solo `formcatalogs.read` y `formcatalogs.manage`. `forms.read`, `formrecords.read` y el área `formrecords` los suma el K1 de la E14.
- **Front:** no hay panel al costado (`Sheet.tsx` es un `Dialog`): F5 crea `SidePanel.tsx`. Ya existen `FilterBar`, `DataTable`, `Picker`, `ColumnsMenu` (en `shared/ui/`), `PercentText`, `table.tsx` con `pinned`, `useFilters`, `usePagedQuery`, `knownItems` (en `AddMemberDialog.tsx`), `CatalogCombo.tsx` y los dos scripts de Forms. El chat toma la bandeja de `?inbox=` (precisión 10).
- **La P2 de la E14 reemplaza `DetailGrid`** por una sola pieza de etiqueta y valor (decisión 291). F7 usa esa pieza.
- **Tableros:** los once de la E15 están en el lienzo y aprobados (v187, decisión 286), y se redibujaron el 2026-11-29. Ninguna tarea espera al lienzo.
- **Spec contra plan:** para la navegación y la bandeja del chat manda el plan (precisiones 4 y 10), no la spec.
- **ADR 0074 (sumado el 2026-12-03 por pedido del usuario):**
  - **pilar 1:** sin acciones del asistente, porque la etapa solo lee y los ajustes del tablero son la vista de cada persona;
  - **pilar 2:** B13 declara el dataset `form_submissions@1`, que el ADR nombra «desde E15»;
  - **pilar 3:** B14 expone las lecturas y el dataset por MCP, y declara las exclusiones.

  `IReportDatasetSource` e `IMcpCapabilitySource` todavía no existen (`rg` no da nada): los dejan KAN-335 y KAN-341. Los nombres de esas piezas son los del ADR y se ajustan a los que dejen esos tickets. KAN-335 cuenta `form_submissions@1` entre sus primeros datasets «al entrar E15»: lo programa B13, no KAN-335.

**Abreviaturas:**
- `D/`, `A/`, `I/` y `P/` son `src/ArquitecturaBaseMultitenant.{Domain,Application,Infrastructure,Api}/`;
- `T/` es `tests/ArquitecturaBaseMultitenant.`;
- `F/` es `../ArquitecturaBaseMutitenantFront/`;
- [E12], [E13] y [E14] marcan lo que deja esa etapa.

**Cómo se trabaja cada tarea:**
1. Mirá `git log --grep "Tarea: 15-respuestas/<id>"`: si tiene commit, no se repite. Pasá el ticket a «In Progress».
2. Evaluala contra el código, la spec y el tablero, y dejá la evaluación como primer comentario del ticket. Frená solo por lo de producto, un plan o un tablero equivocados, un riesgo serio o una forma claramente mejor; lo técnico menor lo decidís vos.
3. Test dirigido en rojo, código y verde: `node scripts/arneses/verificar.mjs --sin-build --proyecto <P> --clase <C>`, con `--integracion` si es de integración. Después, `dotnet build ArquitecturaBaseMultitenant.slnx` sin advertencias. Las suites enteras no se corren.
4. Antes del commit, repasá lo tuyo con las listas de los tres cazadores (`CAZADORES`, en `.agents/workflows/etapa.js`).
5. Commit en `main`, solo con tus rutas, con las líneas `Tarea: 15-respuestas/<id>` y `Jira: KAN-<n>`. Cerrá el ticket con un comentario: el commit, los tests que pasaron y los avisos.

**Bloques y PR:** salen siete PR, uno por bloque: contrato (K0–K1), back-1 (B1–B4), back-2 (B5–B8), back-3 (B9–B12), front-1 (F1–F4), front-2 (F5–F8) e ia (B13–B14). Se arman como los de la E14, con la rama `e15/<bloque>` en una copia y `cherry-pick` por la línea `Tarea:`, y los mergea el usuario.
- El PR del contrato espera a que estén mergeados los cuatro PR del back de la E14.
- El front-1 espera a los PR de front-piezas y front-1 de la E14.
- **El de ia va al final y no frena a nadie.** Espera mergeados `e15/back-3`, KAN-335 (para B13) y KAN-341 (para B14). Ningún otro bloque lo espera, tampoco el contrato de la E16, y la etapa puede llegar a «Código listo» sin él. Si KAN-335 o KAN-341 no están, B13 y B14 quedan en «To Do» y el bloque sale cuando lleguen.

**Premisas comunes:** las de la [§18.1 de la E14](14-parte-guia-por-tarea.md#181-lo-que-vale-para-todas) valen igual (capas y helpers, guardado, errores, accesos, tiempo y números, textos, logs, datos y dos versiones, carpetas nuevas y front). Estas son las propias de la E15:
- **La etapa solo lee.** Solo abren una UoW los ajustes del tablero y la captura de la E14, que escribe `FormRecordCatalogFields`. Los `POST` de búsqueda responden 200, sin `[Idempotent]` ni `version`. Te frena `TransactionBoundaryTests`.
- **El permiso va antes que el recurso.** Un 403 nunca devuelve datos ni conteos, y lo ajeno, lo excluido y lo ausente dan el mismo 404 (`Forms.Definition.NotFound` o `Forms.Record.NotFound`). Te frenan el `RouteIsolationMatrixTests` del módulo y `AccessDeclarationTests`.
- **Una sola función de filtros y orden,** `FormRecordQueryFilters`, para la planilla, los conteos, la navegación, el Excel y el tablero. Te frena `DuplicateCodeTests`.
- **Lo privado no sale de la memoria.** La búsqueda, las personas y las condiciones viajan en el cuerpo, nunca en la URL, el storage ni los logs. Los logs no llevan valores, textos buscados, personas ni filtros.
- **Forms no lee tablas de WhatsApp ni de la cuenta.** Los nombres y el origen salen de los puertos neutrales, con su versión apagada registrada con `TryAdd`. Te frena `ModuleIsolationTests`.
- **Sin consultas por fila:** columnas y versiones, una vez por pedido; nombres, un pedido por página. Lo mide B12.
- **Los porcentajes y las sumas los calcula el back,** con `AwayFromZero`, y el front los muestra con `PercentText`.
- **Lo que manda sobre la spec:** el tablero aprobado del lienzo. Si choca con las decisiones 261 a 264, 266, 267 o 275, manda la decisión.

**Fuera de la E15:** lo de «Fuera de esta etapa» de la spec. No hay acciones del asistente, y nada escribe por MCP.

### Orden y dependencias

| Tarea | Repo | Espera a (E15) | Espera a (E14) |
| --- | --- | --- | --- |
| K0 | back | — | el back entero, mergeado (sus cuatro PR) |
| K1 | back | K0 | K1 (`BusinessFormsController`, los permisos y `FormRecordErrors.cs`) |
| B1 | back | K1 | K1 |
| B2 | back | B1 | B1 (las tablas) |
| B3 | back | B2 | B1 y B9 (`FormRecordWriter`) |
| B4 | back | B3 | B1 y B9 |
| B5 | back | B4 | — |
| B6 | back | B5 | — |
| B7 | back | B6 | B8 (`WhatsAppFlowSessions`) y B9 (`SourceKey`) |
| B8 | back | B7 | — |
| B9 | back | B8 | B11 (`FormsAccountDeletionParticipant`) |
| B10 | back | B9 | B3 (`IFormReader`, `FormReader` y la lista) |
| B11 | back | B10 | — |
| B12 | back | B11 | — |
| B13 | back | B12 (y con él, B3, B4, B5 y B9) y KAN-335 mergeado | — |
| B14 | back | B13 y KAN-341 mergeado | — |
| F1 | front | K1 commiteado | F1 (`api/forms.ts`) |
| F2 | front | F1 | F2 (`FormsPage`, `FormPage`, `formTabs` y `registration.ts`) y P1 |
| F3 | front | F2 | F2 |
| F4 | front | F3 | — |
| F5 | front | F4 (las rutas de B7, con MSW mientras tanto) | — |
| F6 | front | F5 | — |
| F7 | front | F6 (las rutas de B8, con MSW) | P2 (la pieza que reemplaza a `DetailGrid`) |
| F8 | front | F7 (las rutas de B9, con MSW) | — |

### Las tareas del contrato y del back

#### K0 · Confirmar lo que dejaron la base, la E12, la E13 y la E14

**Qué pasa.** El plan da por hecha la lista de K0, pero hoy la E14 no existe. Esta tarea arranca con los PR del back de la E14 mergeados. Prioridad alta: bloquea todo.

**Cómo verlo.** `rg "class FormRecordValue|FormRecordWriter|BusinessFormsController|FormsAccountDeletionParticipant|WhatsAppFlowSession" src`.

**Dónde está.** La lista de K0 del plan y «Qué se comprobó», arriba.

**Qué hacer.**
- Confirmá cada pieza de la E14 con el nombre del plan, sobre todo:
  - las columnas de `FormRecords` y de `FormRecordValue`, con `ChoiceFields` (`{id, key, name, type, value}`) y el texto sellado también en las opciones propias;
  - `FormDefinitionStates.LastRecordNumber` y el `SourceKey` `whatsapp:<sessionId>`;
  - que la baja de la cuenta deje `RespondentUserId` en `null`.
- Anotá cada diferencia en «Cambios al contrato» antes de seguir, y ajustá la tarea que la usa.

**Qué no hacer.** No programes nada, y no cambies la E14 desde acá. Si falta algo de la E14, avisá y frená.

**Cómo se comprueba.** «Cambios al contrato» del plan tiene cada diferencia, o «Sin diferencias» con la fecha y el commit.

#### K1 · Publicar el contrato de la E15

**Qué pasa.** No existen las rutas, el permiso, los errores ni sus textos. Prioridad alta: bloquea B1 y F1. Espera al K1 de la E14.

**Cómo verlo.** `docs/contracts/openapi.json` no tiene `/records/`.

**Dónde está.**
- `P/Modules/Forms/Controllers/BusinessFormRecordsController.cs` (nuevo), y `BusinessFormsController.cs` [E14] para `GET /` y `GET /overview`;
- los contratos de «Archivos que los pasos no nombran», en la [parte](15-parte-datos-y-contrato.md#archivos-que-los-pasos-no-nombran);
- los errores en `D/Forms/` y sus textos en `FormsTexts.resx` y `.en.resx`;
- `formrecords.export` en `Permissions.cs` y en `Permissions.resx` y `.en.resx`.

Copia el K1 de la E14.

**Qué hacer.**
1. Las doce rutas del plan, cada una con su permiso, `[Access(Access.Business)]` y `[FeatureGate("forms")]`. Responden 501 hasta su tarea.
2. Los siete errores, con los textos de la tabla del plan.
3. El permiso, con sus textos y su `Includes` hacia `formrecords.read`. El par va en `PermissionInclusionsTests` y en la lista «Hoy:» de `docs/rules/permisos.md`, en el mismo commit.
4. Los contratos con las precisiones 1 a 10. Cada lista anidada declara su tope en `GrowingCollectionContractTests`.
5. El build regenera `openapi.json`. Avisá al front que corra `npm run contracts`.

**Qué no hacer.**
- Nada de lógica.
- Sin `[Idempotent]` ni cuota propia.
- Ningún filtro por query.

**Cómo se comprueba.** El build sin advertencias, `PermissionInclusionsTests`, `PermissionTextsTests`, `ResourceParityTests`, `AccessDeclarationTests`, `GrowingCollectionContractTests` y, de integración, `ExplicitRouteInventoryTests`.

#### B1 · Condición, errores y permiso

**Qué pasa.** No hay una condición para filtrar respuestas. Prioridad alta. Riesgo: permisos. Espera al K1 de la E14.

**Cómo verlo.** `rg "FormRecordCondition" src` no da nada.

**Dónde está.**
- `D/Forms/FormRecordCondition.cs`, con la gramática de la E12 (C5):
  - texto, `contains` y `equals`;
  - número y fecha, `equals`, `gte` y `lte`;
  - elegir una y sí o no, `in`;
  - elegir varias, `anyOf`;
  - en todos, `answered`, `unanswered` y `notAsked`;
- los errores de K1 y `NotFound` en `FormRecordErrors.cs` [E14];
- el seed de `TenantAdmin`.

Copia `D/Forms/FormCatalogErrors.cs` [E12] y la gramática de `FormCatalogFiltersPolicy.cs` [E12].

**Qué hacer.** Suma lo que K1 no dejó: la condición, el seed y los tests. `RecordFilter.Invalid` lleva su campo (`conditions[i]`, `received` o `sort`), y `TooManyAtOnce`, el `Retry-After`.

**Qué no hacer.** No copies la gramática de la E12. Si los dos la necesitan, se centraliza ([duplicacion](../../rules/duplicacion.md)).

**Cómo se comprueba.**
- `T/Domain.UnitTests/Forms/FormRecordConditionTests.cs`: cada operador por tipo, cero y `false`;
- `ErrorCodeTests`, `PermissionTextsTests`, `ResourceParityTests` y `PermissionInclusionsTests`;
- un rol con solo `formrecords.export` ve la planilla (260).

#### B2 · Tablas, índices, carril de la barrera y migraciones

**Qué pasa.** No existen `FormDashboardSettings`, `FormRecordCatalogFields` ni los índices de lectura, y la barrera tiene un solo carril. Prioridad alta. Riesgos: datos y aislamiento. Espera al B1 de la E14.

**Cómo verlo.** `rg "FormDashboardSettings|FormRecordCatalogField|Lane" src` no da nada.

**Dónde está.**
- `D/Forms/FormDashboardSettings.cs` y `FormRecordCatalogField.cs`, con sus configuraciones en `I/Modules/Forms/Persistence/Configurations/`;
- la barrera:
  - `FormWorkLease.cs` suma `Lane` (`Catalogs` o `Records`), y `Kind` suma `RecordExport`;
  - `FormWorkLeaseConfiguration.cs` pasa al índice único `(TenantId, UserId, Lane)`;
  - `IFormWorkLease.cs` recibe el carril;
  - `FormWorkLeaseStore.cs` hace `ON CONFLICT ("TenantId", "UserId", "Lane")`;
- las migraciones `<fecha>_FormRecordsRead.cs` y `<fecha>_SystemRoleFormRecordsExport.cs`.

Copia `AssistantOrganizationSettingsConfiguration.cs` y `20261010203618_SystemRoleAssistantPermissions.cs`.

**Qué hacer.**
- Las dos tablas son `ITenantOwned`, en el esquema `tenant`, con RLS, `GRANT` y las columnas de «Datos» de la [parte](15-parte-datos-y-contrato.md#datos).
- **Índices** (los de la parte):
  - en `FormRecords`: `(TenantId, DefinitionId, SubmittedAtUtc, Id)`, `(TenantId, DefinitionId, RespondentUserId)`, `(TenantId, DefinitionId, RespondentContactId)` y un GIN sobre `RespondentCompanyIds`;
  - en `FormRecordValues`: `(TenantId, FieldId, ChoiceId)`, `(TenantId, FieldId, NumberValue)`, `(TenantId, FieldId, DateValue)` e `IX_FormRecordValues_Search_TextValue`.
- `FormRecordCatalogFields` se llena con las respuestas que ya existen, y las barreras que ya existen quedan en `Catalogs`.
- El SQL va en una línea y sin `\r`. El `Down` se niega si hay ajustes guardados, y la excepción de la 0060 queda anotada en la migración.

**Qué no hacer.**
- `FormDashboardSettings` no lleva auditoría ni versión, y `UserId` no lleva FK.
- Una migración por vez: si otra sesión generó una, regenerá la tuya encima.

**Cómo se comprueba.**
- el aislamiento de las dos tablas;
- `SearchIndexTests` declara el índice nuevo;
- la migración hacia atrás;
- los roles existentes reciben el permiso;
- `FormWorkLeaseTests`: una barrera de catálogo y una de respuestas, a la vez;
- `ModelSnapshotTests`.

#### B3 · Las columnas y los campos sellados

**Qué pasa.** Nadie arma las columnas de todas las versiones, ni guarda qué campos de catálogo selló cada pregunta. Prioridad alta. Riesgo: datos, por la captura. Espera al B1 y al B9 de la E14.

**Cómo verlo.** `rg "FormRecordColumnsBuilder" src` no da nada.

**Dónde está.**
- `A/Modules/Forms/Services/FormRecordColumnsBuilder.cs`;
- `FormRecordWriter.cs` [E14] suma la escritura de `FormRecordCatalogFields`, en su UoW.

Copia `FormCatalogExportBuilder.cs` [E12].

**Qué hacer.**
- Fijá las versiones una vez por pedido y deserializá cada `Questions` una sola vez.
- Una columna por `FieldId`: primero el orden de la versión activa y después las retiradas, con las claves de la precisión 1.
- Las subcolumnas salen de `FormRecordCatalogFields`, también los campos quitados, en su orden.
- `sortable` sigue la regla del orden (264).

**Qué no hacer.** La lectura nunca escribe, y las subcolumnas no se sacan recorriendo las respuestas.

**Cómo se comprueba.** `FormRecordColumnsBuilderTests`:
- el orden activo y las retiradas;
- las subcolumnas con un campo quitado;
- una publicación a mitad del pedido no mezcla columnas;
- un campo que solo selló una respuesta vieja aparece;
- una captura repetida no duplica.

#### B4 · Filtros, orden y la planilla

**Qué pasa.** No se pueden buscar respuestas. Prioridad alta. Espera al B1 y al B9 de la E14.

**Cómo verlo.** `rg "FormRecordQueryFilters" src` no da nada.

**Dónde está.**
- `A/Modules/Forms/Interfaces/Persistence/IFormRecordReader.cs`;
- `I/Modules/Forms/Persistence/Readers/FormRecordReader.cs` y `FormRecordQueryFilters.cs`;
- en `A/Modules/Forms/Services/`: `FormRecordFiltersPolicy.cs`, `IFormRecordQueryService.cs` y `FormRecordQueryService.cs`;
- `A/Modules/Forms/Validation/FormRecordFiltersValidator.cs`.

Copia `CompanyReader.cs`, `FormCatalogFiltersPolicy.cs` [E12] y `ApplySearch`.

**Qué hacer.**
- `FormRecordQueryFilters` es la única función de filtros y orden.
- La política valida contra las columnas y decide en memoria qué versiones tienen cada pregunta, para `notAsked`.
- **El orden** sigue la precisión 2:
  - una opción se compara por su texto sellado, y un dato sellado, con su tipo;
  - lo vacío va al final, en los dos sentidos;
  - el desempate es `-submittedAtUtc` y después `Id`.
- `received.preset` se resuelve en la zona de quien mira (`IProfileService`), con fin exclusivo.
- La búsqueda mira solo los textos largos.

**Qué no hacer.**
- Sin un `CASE` por versión.
- No traigas las respuestas a memoria.
- No pongas filtros en los logs.

**Cómo se comprueba.** `FormRecordFiltersPolicyTests` y `FormRecordsTests`:
- la tabla de verdad de `answered`, `unanswered` y `notAsked`, igual en memoria y en SQL;
- cero y `false`, `anyOf` y una opción retirada;
- el orden por una opción y por un dato sellado numérico, con lo vacío al final;
- una segunda página;
- un rango invertido y una columna que no ordena dan 400.

#### B5 · Nombres por lote

**Qué pasa.** Forms guarda ids y no tiene cómo nombrarlos de a una página. Prioridad alta. Riesgo: aislamiento. No espera a la E14.

**Cómo verlo.** `IStructuredContactSource` no tiene un método por lote.

**Dónde está.**
- los nombres de las cuentas: `IUserDisplayNameReader.FindAsync(userIds)`, que ya existe;
- `IMemberDirectoryReader.cs` y `MemberDirectoryReader.cs` [E12] suman la búsqueda de cuentas por nombre entre todos los miembros, también los que se fueron;
- `IStructuredContactSource.cs`, `DisabledStructuredContactSource.cs` y `WhatsAppStructuredContactSource.cs` [E12] suman los nombres por ids y la búsqueda por nombre, sin teléfonos.

Copia esos mismos.

**Qué hacer.**
- Un pedido de cada uno por página.
- Buscar en `respondent` o en `company` busca por nombre entre los que aparecen en las respuestas, sin tope (precisión 7).
- Sin dato, «Persona sin información»; un cliente sin WhatsApp dice «Cliente».

**Qué no hacer.** No leas tablas de WhatsApp ni de identidad desde Forms, y no devuelvas teléfonos.

**Cómo se comprueba.**
- un pedido por página;
- un ex miembro y una cuenta dada de baja;
- sin WhatsApp;
- otra organización;
- `IdentityAccessTests` y las guardas de identidad, sin cambios.

#### B6 · Conteos

**Qué pasa.** «Filtros» no tiene de dónde sacar sus opciones. Prioridad media. No espera a la E14.

**Cómo verlo.** `FormRecordReader.cs` no tiene `facets`.

**Dónde está.** `FormRecordReader.cs` y `FormRecordQueryService.cs` suman `facets` y `facet-options`. Copia `CompanyReader.cs`.

**Qué hacer.**
- Cada dimensión ignora solo su propio filtro, y se piden solo las visibles.
- En «elegir varias», la respuesta cuenta en cada opción.
- Hasta 20 opciones, con `hasMore`.
- **Las opciones** siguen la precisión 7:
  - las propias, las de todas las versiones;
  - las de catálogo, las que eligió alguna respuesta, con la última etiqueta sellada;
  - `retired`, como dice esa precisión.

**Qué no hacer.** Nada de una consulta por opción.

**Cómo se comprueba.**
- cada dimensión ignora la suya;
- las históricas en cero;
- una respuesta en dos opciones;
- 20 y `hasMore`;
- la segunda página de `facet-options`.

#### B7 · Detalle, origen y navegación

**Qué pasa.** No hay detalle, ni forma de saber de qué conversación vino una respuesta. Prioridad alta. Riesgo: permisos, por la bandeja. Espera al B8 y al B9 de la E14.

**Cómo verlo.** `rg "IStructuredRecordOriginSource" src` no da nada.

**Dónde está.**
- `A/Interfaces/Integrations/StructuredData/IStructuredRecordOriginSource.cs` y `A/Models/StructuredData/StructuredRecordOrigin.cs`;
- `I/StructuredData/DisabledStructuredRecordOriginSource.cs`, registrado con `TryAdd`;
- `A/Modules/WhatsApp/Services/WhatsAppStructuredRecordOriginSource.cs`;
- el reader suma el detalle y la navegación.

Copia `IStructuredContactSource.cs` y `DisabledStructuredContactSource.cs` [E12].

**Qué hacer.**
- **El origen sale del `SourceKey`:** quién la mandó y cuándo. La conversación y su bandeja (`conversationInbox`, que es `customers` o `internal`) van solo si quien mira tiene `whatsapp.customers` o `whatsapp.internal`, según la bandeja.
- El detalle trae la forma de la versión de la respuesta (266): `questions[]` y `titles[]`.
- **La navegación** (precisión 4) es una sola consulta de EF con subconsultas:
  - la anterior y la siguiente, por la clave del orden;
  - la posición, contando las que van antes.

**Qué no hacer.**
- Ni `ROW_NUMBER`, ni `LAG`, ni `LEAD`, porque EF no los traduce.
- Ni SQL a mano, ni traer los ids.
- Que el núcleo no nombre Forms.

**Cómo se comprueba.**
- la forma es la de la versión de la respuesta, no la de la activa;
- sin el permiso de la bandeja no hay conversación;
- sin WhatsApp no hay origen;
- la anterior, la siguiente y la posición, con empates, filtros y en los bordes, en una sola consulta;
- ausente, excluida y ajena dan el mismo 404;
- `ModuleIsolationTests`.

#### B8 · Excel

**Qué pasa.** Las respuestas no se pueden exportar. Prioridad alta. Riesgos: archivos y cuotas por alcance. No espera a la E14.

**Cómo verlo.** `rg "FormRecordSpreadsheet" src` no da nada.

**Dónde está.**
- `A/Modules/Forms/Interfaces/Integrations/IFormRecordSpreadsheet.cs` e `I/Modules/Forms/FormRecordSpreadsheet.cs`, con ClosedXML;
- `IFormRecordExportService.cs`, y en `A/Modules/Forms/Services/`, `FormRecordExportService.cs` y `FormRecordSheetBuilder.cs`;
- el carril `Records` en `FormWorkLeaseStore.cs`.

Copia `IWhatsAppContactSpreadsheet.cs`, `WhatsAppContactSpreadsheet.cs` y `FormCatalogExportBuilder.cs` [E12].

**Qué hacer.**
- **El recorrido de una exportación:**
  1. toma la barrera del carril `Records`, sin esperar;
  2. lee los ids ordenados, hasta 10.001;
  3. los hidrata en lotes de 100, con un presupuesto de 30 s;
  4. suelta la barrera.
- **La hoja** sigue las reglas de «El Excel» de la [parte](15-parte-datos-y-contrato.md#el-excel):
  - los tipos de celda, y más de 15 dígitos como texto;
  - un `=` queda literal;
  - «elegir varias», unida con «; », y la columna «pregunta · valor»;
  - la hoja «Respuestas» («Responses») y los encabezados en el idioma del pedido, con «Es cliente»;
  - el nombre del archivo, en la zona de quien exporta.

**Qué no hacer.**
- Sin trabajos de fondo.
- No repitas la lectura por página.
- El carril `Records` no frena a una vista previa de catálogo, y una vista previa no lo frena a él.

**Cómo se comprueba.** `FormRecordSheetBuilderTests` y `FormRecordExportTests`:
- 10.000 y 10.001;
- `Busy` entre dos exportaciones, y una vista previa de catálogo no la frena;
- `TooManyAtOnce` con `Retry-After`, y el presupuesto;
- los tipos de celda, 16 dígitos como texto, un texto con `=` y «; »;
- todas las preguntas y solo las visibles, con los encabezados en es y en;
- los bytes se abren con ClosedXML;
- 250 filas, sin releer por página.

#### B9 · Tablero y ajustes

**Qué pasa.** No hay tablero. Prioridad media. Riesgo: datos. Espera al B11 de la E14.

**Cómo verlo.** `rg "FormDashboardBuilder" src` no da nada.

**Dónde está.**
- `IFormDashboardService.cs`, y en `A/Modules/Forms/Services/`, `FormDashboardService.cs` y `FormDashboardBuilder.cs`;
- `IFormDashboardSettingsRepository.cs` e `I/Modules/Forms/Persistence/Repositories/FormDashboardSettingsRepository.cs`;
- `UpdateFormDashboardSettingsRequestValidator.cs`;
- `FormsAccountDeletionParticipant.cs` y su cleanup [E14] suman los ajustes;
- la tabla se inscribe en `FormsPersonalDataPurgeTests` [E12].

Copia `AssistantUsageReader.cs`, para agrupar, y `AssistantAccountDeletionParticipant.cs`.

**Qué hacer.**
- **Agrupar en SQL, en la zona de quien mira,** con `TimeZoneInfo.ConvertTimeBySystemTimeZoneId` dentro del `GroupBy`:
  - las semanas van de lunes a domingo;
  - todos los períodos, también los vacíos, hasta 366;
  - hasta seis filas, con «Otras».
- **Los números:**
  - `share` y `sumShares`, con dos decimales `AwayFromZero` y `null` sin base;
  - los números, como texto decimal canónico.
- **Los ajustes:**
  - el `PUT` reemplaza todo, en una UoW;
  - una clave que ya no existe se ignora al leer.

**Qué no hacer.** No compares con el período anterior, y no guardes los filtros.

**Cómo se comprueba.** `FormDashboardBuilderTests` y `FormDashboardTests`:
- otra zona, alrededor de la medianoche;
- las semanas, los días vacíos y 366 períodos;
- seis filas con «Otras», y ninguna tarjeta para una fecha;
- un `countBy` por tarjeta, y las sumas sin redondeo;
- `share` en «elegir varias», en «Otras» y sin respuestas;
- la baja de la cuenta borra los ajustes.

#### B10 · La lista

**Qué pasa.** La lista no dice cuántas respuestas hay, y quien solo ve respuestas no tiene lista. Prioridad media. Espera al B3 de la E14.

**Cómo verlo.** `FormSummaryResponse` [E14] no tiene `recordCount`.

**Dónde está.** `IFormReader.cs`, `FormReader.cs` y `BusinessFormsController.cs` [E14] suman `recordCount`, `lastRecord` y `GET /overview`. Copia esos mismos.

**Qué hacer.**
- Los filtros de las dos rutas van en una sola función.
- `lastRecord` es la respuesta con `Number = LastRecordNumber`.
- `overview` trae solo los publicados, con el nombre de la versión activa.
- Los órdenes nuevos entran en `SortIndexTests` como proyecciones sin índice (precisión 3), y los formularios sin respuestas van al final.

**Qué no hacer.**
- Ninguna consulta por fila.
- Nunca el nombre del borrador en `overview`.

**Cómo se comprueba.**
- una consulta paginada;
- `overview` con el nombre de la versión activa, aunque el borrador cambió;
- `null` sin `formrecords.read`;
- cada orden, con los que no tienen respuestas al final.

#### B11 · Rutas, contrato y ficha

**Qué pasa.** Cada tarea conecta su ruta, pero faltan el archivo, los ejemplos y la ficha. Prioridad media. Riesgo: permisos.

**Cómo verlo.** Alguna ruta de K1 todavía responde 501.

**Dónde está.**
- `P/Modules/Forms/Controllers/BusinessFormRecordsController.cs`, `FormRecordFileResults.cs` y los ejemplos en `FormsContractContributor.cs`;
- la variante «filtros en el cuerpo», con su orden propio, en `docs/rules/paginado-y-busqueda.md`;
- las relaciones en `GrowingCollectionContractTests`.

Copia `BusinessAssistantController.cs` y `WhatsAppFileResults.cs`.

**Qué hacer.**
- El archivo va adjunto, en UTF-8, con `no-store` y `nosniff`.
- `ToString` de los pedidos, sin los filtros.
- Los ejemplos reales, con errores y vacíos, en `docs/contracts/examples/forms.json`.

**Qué no hacer.** Los filtros privados nunca van por query.

**Cómo se comprueba.**
- cada ruta con 401, 403, la feature apagada (404), 400 y el paginado, en `FormRecordsTests` y en el `RouteIsolationMatrixTests` del módulo;
- `FormsContractExamplesTests` y `FormsContractExamplesCoverageTests`.

#### B12 · Volumen

**Qué pasa.** Nadie midió las consultas con volumen. Prioridad media.

**Cómo verlo.** No existe `FormRecordsVolumeTests.cs`.

**Dónde está.** `T/Api.IntegrationTests/Modules/Forms/FormRecordsVolumeTests.cs`. Copia `FormCatalogVolumeTests.cs` [E12].

**Qué hacer.** Sembrá unas 10.000 respuestas y corré un EXPLAIN sobre el SQL real de EF (`ToQueryString`) de la lista, la planilla (también ordenada por un dato sellado), los conteos, la navegación, los ids del Excel y el tablero. Cada una usa su índice.

**Qué no hacer.** No escribas a mano el SQL del EXPLAIN.

**Cómo se comprueba.** El test, solo, con `--integracion`.

### Las tareas de IA, reportes y MCP (ADR 0074)

Van en el bloque `e15/ia`, después de B12. No las programa el carril del back hasta que KAN-335 o KAN-341 estén mergeados: mientras tanto, se saltean y se anotan.

#### B13 · El dataset `form_submissions@1`

**Qué pasa.** El asistente no puede cruzar ni agrupar respuestas para armar un reporte a pedido. El ADR 0074 (pilar 2) nombra `form_submissions@1` «desde E15». Prioridad media. Riesgos: aislamiento y datos. Espera a KAN-335 mergeado.

**Cómo verlo.** `rg "IReportDatasetSource" src` no da nada hasta KAN-335; después, `rg "form_submissions@1" src` no da nada.

**Dónde está.**
- `A/Modules/Forms/Services/FormSubmissionsReportDataset.cs`, que implementa `IReportDatasetSource` [KAN-335] y se registra en `FormsModule.cs`;
- la consulta, en `I/Modules/Forms/Persistence/Readers/FormRecordReader.cs`, sobre `FormRecordQueryFilters` (B4), con la forma de declararla que deje KAN-335;
- los textos del dataset y de sus dimensiones, en `FormsTexts.resx` y `.en.resx`, si el puerto los pide;
- el test, en `T/Api.IntegrationTests/Modules/Forms/FormSubmissionsReportDatasetTests.cs`.

Copia el primer dataset que deje KAN-335 (`members@1` o el que llegue antes) y, para registrarlo en el módulo, `FormCatalogActionSource.cs`. Los nombres del puerto, del ejecutor (`SemanticReportExecutor`) y de sus piezas son los del ADR: se ajustan a los de KAN-335.

**Qué hacer.**
- **Clave y acceso:**
  - `form_submissions@1`, con `Access.Business` y la feature `forms`: apagada, el dataset no se lista y el pedido da 404;
  - el permiso vivo es `formrecords.read` (`HasPermissionAsync`);
  - exportar el reporte pide `formrecords.export`, como el Excel de B8. Si el puerto de KAN-335 no tiene un permiso propio para exportar, el dataset no ofrece la exportación, y se anota en «Cambios al contrato».
- **Una fila por respuesta** (`FormRecords`), bajo RLS.
- **Las dimensiones fijas:**
  - `form`, el formulario (`eq` e `in`), con el nombre de la versión activa, como `overview` de B10;
  - `received`, la fecha de recepción (`between`, `gte`, `gt`, `lte` y `lt`), que agrupa por día, semana o mes. La zona la pone el ejecutor de KAN-335: el dataset no convierte fechas;
  - `company`, las empresas de quien respondió (`eq` e `in`): una respuesta cuenta en cada una de sus empresas, como «elegir varias» en B6;
  - `respondent`, quien respondió (`eq` e `in`), con el nombre por lote de B5, y `isCustomer` (`eq`), que es la columna «Es cliente» del Excel.
- **Las preguntas, con un solo formulario.** Si el pedido fija `form eq <id>`, cada columna de `FormRecordColumnsBuilder` (B3) es una dimensión más. Lleva la clave de la precisión 1 y, en las de catálogo, sus subcolumnas selladas. Según el tipo de la pregunta:
  - elegir una, sí o no y elegir varias: agrupa y filtra con `in`. En «elegir varias», la respuesta cuenta en cada opción, con su texto sellado;
  - número: filtra con `eq`, `gte`, `lte` y `between`, y tiene las métricas `sum`, `avg`, `min` y `max`, como texto decimal canónico y con `AwayFromZero`;
  - fecha: filtra con `between`, `gte` y `lte`, y agrupa por día, semana o mes;
  - texto: solo `contains` normalizado, que es la búsqueda de B4. No se agrupa ni se proyecta.

  Cada filtro se traduce a `FormRecordCondition` (B1) y corre por `FormRecordQueryFilters`, la misma función de la planilla. `answered`, `unanswered` y `notAsked` no entran, porque no están en la lista cerrada del ADR; una pregunta sin respuesta cae en el grupo vacío.
- **Las métricas:** `count` de respuestas y `count_distinct` de `respondent`, más las de los números. No hay `Money`: los montos por moneda llegan con la E19, que suma la moneda obligatoria a este dataset.
- **La privacidad:**
  - `SubjectUserIds` lleva los `RespondentUserId` de las filas que proyecta o agrupa por persona. Los clientes de WhatsApp no son cuentas y no van;
  - una respuesta con `RespondentUserId` en `null` (la baja de la cuenta, B11 de la E14) sale como «Persona sin información»;
  - el origen y la conversación no se proyectan.
- **El volumen:** `FormRecordsVolumeTests` (B12) suma al EXPLAIN la consulta del dataset agrupada por una opción y por semana, y cada una usa su índice de B2.

**Qué no hacer.**
- No copies filtros ni orden: todo pasa por `FormRecordQueryFilters`. Te frena `DuplicateCodeTests`.
- Ni SQL a mano ni expresiones en texto ([0053](../../decisions/README.md)): solo lo que declara el dataset.
- No leas tablas de WhatsApp ni de la cuenta: los nombres salen de los puertos de B5. Te frena `ModuleIsolationTests`.
- Sin dimensiones de preguntas cuando el pedido no fija un formulario: las claves de columna son de cada formulario.
- No toques el motor de KAN-335. Si le falta algo, avisá y frená.

**Cómo se comprueba.** `FormSubmissionsReportDatasetTests`, de integración, y la batería genérica de datasets si KAN-335 la deja:
- sin `formrecords.read`, el dataset no se lista ni corre;
- con `forms` apagada, no se lista;
- otra organización da 0 filas, y un `form` ajeno, el mismo 404 que la planilla;
- un filtro por una pregunta trae las mismas respuestas que la planilla con la misma condición;
- agrupar por «elegir varias» cuenta la respuesta en cada opción, y una opción retirada sale con su texto sellado;
- `sum` y `avg` de un número;
- `SubjectUserIds` trae a los miembros que respondieron y no a los clientes;
- sin `formrecords.export`, no se ofrece exportar;
- el EXPLAIN de `FormRecordsVolumeTests`.

#### B14 · Respuestas por MCP

**Qué pasa.** Un sistema externo conectado por MCP no puede leer las respuestas de una organización. Es el pilar 3 del ADR 0074. Prioridad media. Riesgos: permisos y aislamiento. Espera a KAN-341 mergeado y a B13.

**Cómo verlo.** `rg "IMcpCapabilitySource" src` no da nada hasta KAN-341; después, Forms no aporta capacidades.

**Dónde está.**
- `A/Modules/Forms/Services/FormRecordMcpCapabilitySource.cs`, que implementa `IMcpCapabilitySource` [KAN-341] y se registra en `FormsModule.cs`;
- las exclusiones de `BusinessFormRecordsController`, en la lista cerrada de `CapabilityCoverageTests` [KAN-341], cada una con su motivo;
- el test, en `T/Api.IntegrationTests/Modules/Forms/FormRecordMcpCapabilityTests.cs`.

Copia la primera fuente de capacidades que deje KAN-341 y sus tests. Los nombres son los del ADR: se ajustan a los de KAN-341.

**Qué hacer.**
- **Las lecturas** delegan en los mismos servicios de la etapa, sin lógica propia, y cada esquema lleva su versión (`@1`):
  - `forms.records.overview@1`: los formularios con `recordCount` y `lastRecord` (`GET /overview`, B10);
  - `forms.records.columns@1`: las columnas y sus claves (B3), que un sistema necesita para filtrar;
  - `forms.records.search@1`: la planilla, con los filtros y el orden en el cuerpo, y el paginado y los topes de B4;
  - `forms.records.get@1`: el detalle, con la forma de su versión (B7). El origen dice quién la mandó y cuándo; la conversación y su bandeja van solo si la credencial tiene `whatsapp.customers` o `whatsapp.internal`, como en B7.
- **El reporte:** `form_submissions@1` (B13), por la capacidad de reportes de KAN-341.
- **Las acciones:** ninguna, porque la etapa solo lee.
- **Las exclusiones,** con su motivo:
  - el tablero y sus ajustes (`POST …/records/dashboard` y `GET` y `PUT …/dashboard-settings`): son la vista de cada persona, y una credencial no es una persona. Los agregados van por `form_submissions@1`;
  - `facets`, `facet-options` y `navigation`: son piezas de la pantalla. Los conteos van por el dataset, y un sistema pagina con `search`;
  - la exportación `.xlsx`: es un archivo para personas, y un sistema lee paginado.
- **Permiso y aislamiento:**
  - cada capacidad pide el permiso de su ruta, contra los de la credencial;
  - con `forms` apagada, no se lista y da 404;
  - un id de otra organización da el mismo 404 que la ruta;
  - los filtros y la búsqueda van en el cuerpo y nunca a los logs.

**Qué no hacer.**
- No reescribas filtros, permisos ni lecturas: delegá en los servicios.
- La organización sale de la credencial, nunca de un parámetro.
- Sin escrituras ni `IExecutionActorScope`: la etapa solo lee.

**Cómo se comprueba.** `FormRecordMcpCapabilityTests`, de integración:
- una credencial sin `formrecords.read` no lista ni corre las capacidades;
- con `forms` apagada, no se listan y dan 404;
- un id de otra organización da 404;
- sin el permiso de la bandeja, no hay conversación;
- `search` da lo mismo que la ruta con el mismo cuerpo;
- `CapabilityCoverageTests` en verde, con las exclusiones de arriba.
