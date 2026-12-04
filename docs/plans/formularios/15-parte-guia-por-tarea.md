# E15 · Respuestas: guía por tarea (back y contrato)

Guía para programar la E15 de a una tarea por vez, con su ticket de Jira. El alcance y las decisiones están en el [plan](../2026-11-08-etapa-15-respuestas.md), la [spec](15-respuestas.md) y su [parte de datos y contrato](15-parte-datos-y-contrato.md): esta guía no los cambia, solo dice en qué orden se hace cada tarea, qué espera, qué copia y cómo se comprueba. Si algo de acá contradice al plan, manda el plan y se anota en «Cambios al contrato». El front tiene su guía aparte: [15-parte-guia-front.md](15-parte-guia-front.md).

**Abreviaturas:** `D/`, `A/`, `I/`, `P/` son `src/ArquitecturaBaseMultitenant.{Domain,Application,Infrastructure,Api}/`; `T/` es `tests/ArquitecturaBaseMultitenant.`; `F/` es `../ArquitecturaBaseMutitenantFront/`. `[E12]`, `[E13]` y `[E14]` marcan lo que deja esa etapa.

**Jira:** la épica es KAN-193 («E15 · Respuestas: planilla, detalle, Excel y tablero»). Los hitos son KAN-207 (contrato), KAN-221 (carril back), KAN-235 (carril front), KAN-249 («Código listo») y KAN-263 («Verificada»). Cada tarea tiene su subtarea, en la tabla de [Orden y dependencias](#orden-y-dependencias).

## Cuándo arranca

- **La E15 lee lo que guarda la E14.** K0 arranca con el back de la E14 mergeado en `main` (hoy van los PR #40, contrato, y #41, B1 a B4; faltan B5 a B12). Si una pieza de la lista de K0 todavía no está, K0 lo anota y frena: no se programa contra una rama sin mergear.
- **Cada tarea espera lo que dice su fila** en la tabla de abajo, en la E15 y en la E14. Una tarea del back que solo espera a la anterior de la E15 puede arrancar aunque la E14 siga con su front.
- **El front** arranca con K1 commiteado y `npm run contracts` corrido, y sigue su propia guía; las rutas que el back todavía no conectó se simulan con MSW.

## Lo que vale para todas

Las premisas comunes de la §18.1 de la guía de la E14 valen igual. Acá van escritas para que esta guía se lea sola, cada una con lo que la frena:

| Premisa | Qué pide | Lo que la frena |
| --- | --- | --- |
| Capas | `Controller → I<X>Service → <X>Service → reader, repositorio o puerto`; sin handlers, repositorio genérico ni Minimal APIs; los helpers con un sufijo de la lista cerrada de [capas-y-flujo](../../rules/capas-y-flujo.md) | `ArchitectureTests`, `ControllerServiceRepositoryTests` |
| Módulos | Forms no lee tablas de WhatsApp ni de identidad: usa `IStructuredContactSource`, `IStructuredRecordOriginSource`, `IMemberDirectoryReader` e `IUserDisplayNameReader`. El núcleo no nombra Forms | `ModuleIsolationTests`, las guardas de identidad |
| Guardado | Solo los ajustes del tablero escriben, con `IUnitOfWork.ExecuteInTransactionAsync` una vez; las lecturas no abren UoW y nunca escriben | [guardado](../../rules/guardado.md) |
| Errores | `Result`, errores en `D/Forms/<Entidad>Errors.cs`, códigos `Forms.<Entidad>.<Motivo>` con texto en `FormsTexts{,.en}.resx` | `ErrorCodeTests`, `ErrorDeclarationTests`, `ResourceParityTests` |
| Accesos | Cada ruta con `[Access(Access.Business)]`, `[FeatureGate("forms")]` y su permiso; el permiso se comprueba antes de buscar el recurso; lo ajeno, lo excluido y lo ausente dan el mismo 404 | `AccessDeclarationTests`, `RouteIsolationMatrixTests` del módulo |
| Aislamiento | Las tablas nuevas son `ITenantOwned`, en `tenant`, con RLS y `GRANT`; nadie setea `TenantId` a mano | los tests de aislamiento de B2 |
| Lo privado | Búsqueda, personas y condiciones viajan en el cuerpo de un `POST`, nunca por query ni en los logs; `ToString()` de cada pedido sin filtros | B11, [logs](../../rules/logs.md) |
| Una sola función de filtros | `FormRecordQueryFilters` sirve a la planilla, los conteos, la navegación, el Excel y el tablero; no hay otra copia | `DuplicateCodeTests` |
| Tiempo | `TimeProvider`, `…Utc`, `DateOnly`; los períodos y `received.preset`, en la zona de quien mira (`IProfileService`) | `BannedSymbols.txt` |
| Números | `decimal`, `AwayFromZero`, `null` sin dato; los porcentajes como fracción, calculados en el back | [numeros-y-moneda](../../rules/numeros-y-moneda.md) |
| Logs | `[LoggerMessage]`, cada método público en `OperationLog.RunAsync`; ningún valor, texto buscado, persona ni filtro | [logs](../../rules/logs.md) |
| Topes | Los de la etapa (10.000, 30 s, 366, 20 condiciones, 100 valores, 100 claves) son técnicos y quedan en el código (270) | `GrowingCollectionContractTests` para cada lista |
| Carpetas | Una carpeta nueva nace con su `AGENTS.md` y `CLAUDE.md`, y su fila en `docs/architecture/arbol.md` | el arnés de carpetas |

**Cómo se trabaja cada tarea:**
1. Mové su ticket a «En curso» y comentá «En análisis (Claude)» o «En análisis (Antigravity)».
2. Releé su fila de [Qué se comprobó](#qué-se-comprobó-el-2026-12-04) y confirmá con `rg` que lo que espera ya está en `HEAD`.
3. TDD donde hay lógica: el test dirigido en rojo, después el código.
4. Corré el test dirigido y el build: `node scripts/arneses/verificar.mjs --proyecto <P> --clase <Clase>` o `--integracion --clase <Clase>`. Los tests enteros, la integración entera y la seguridad corren una vez, en «Código listo».
5. Antes del commit, repasá tu diff con las listas de los tres cazadores («Lo que se rompe al usarlo», «Entradas hostiles e ingreso», «Volumen y escala»).
6. Commit propio, `git commit -- <rutas>`, en español y conventional, con las líneas `Tarea: 15-respuestas/<id>` y `Jira: KAN-<n>`.
7. Comentá en el ticket el commit, las rutas, los tests corridos y las decisiones técnicas, y pasalo a «En revisión». «Hecho» lo da «Código listo» (KAN-249).

## Orden y dependencias

En el back, cada tarea espera a la anterior porque usa lo que deja. **(R)** marca la revisión adversarial que le toca en «Código listo».

| Tarea | Jira | Espera (E15) | Espera (E14) | Riesgo (R) | Prioridad |
| --- | --- | --- | --- | --- | --- |
| K0 · Confirmar lo que dejaron las anteriores | KAN-343 | — | el back entero, mergeado | — | alta |
| K1 · Publicar el contrato | KAN-344 | K0 | K1 | permisos | alta |
| B1 · Condición, errores y permiso | KAN-345 | K1 | K1 | permisos | alta |
| B2 · Tablas, índices, carril y migraciones | KAN-346 | B1 | B1 | datos, aislamiento | alta |
| B3 · Columnas y campos sellados | KAN-347 | B2 | B1 y B9 (`FormRecordWriter`) | datos | alta |
| B4 · Filtros, orden y la planilla | KAN-348 | B3 | B1 y B9 | — | alta |
| B5 · Nombres por lote | KAN-349 | B4 | — | aislamiento | alta |
| B6 · Conteos | KAN-350 | B5 | — | — | media |
| B7 · Detalle, origen y navegación | KAN-351 | B6 | B8 (`WhatsAppFlowSessions`) y B9 (`SourceKey`) | permisos | alta |
| B8 · Excel | KAN-352 | B7 | — | archivos, cuotas | alta |
| B9 · Tablero y ajustes | KAN-353 | B8 | B11 (`FormsAccountDeletionParticipant`) | datos | media |
| B10 · La lista | KAN-354 | B9 | B3 (`IFormReader`, `FormReader`) | — | media |
| B11 · Rutas, contrato y ficha | KAN-355 | B10 | — | permisos | media |
| B12 · Volumen | KAN-356 | B11 | — | — | media |

**Bloques para subir (supuesto, como la E14):** contrato (K0–K1), back 1 (B1–B4), back 2 (B5–B8) y back 3 (B9–B12), cada uno en un PR cuando lo pida el usuario.

## Qué se comprobó el 2026-12-04

Contra `main` del back `2bf9eb77` y del front `3bc0e51`, y las ramas de la E14 `e14/contrato` (`6eeee2c1`), `e14/back-1` (`043be907`) y, en el front, `e14/front-piezas` (`505a794`). K0 lo repite contra el `HEAD` del día en que arranca.

| Qué | Qué se encontró | Qué cambia |
| --- | --- | --- |
| E14 en `main` | Nada de la E14 está en `main`: el contrato y B1–B4 están en los PR #40 y #41, sin mergear | K0 espera el merge |
| `FormRecord`, `FormRecordValue`, `FormDefinitionState`, `FormVersion`, `FormQuestionType` (rama `e14/back-1`) | Existen con los nombres del plan. `FormRecord` trae además `VersionId`; `FormRecordValue` trae `ChoiceLabel`, `CatalogId`, `ChoiceCode`, `ChoiceDetail`, `ChoiceValue` y `ChoiceFields` (texto JSON) | B3 y B7 usan `VersionId` para la forma de la versión |
| `FormRecordErrors` (rama `e14/back-1`) | Tiene `InvalidResponse`, `ReplayConflict`, `NotAllowed` y `OptionWithdrawn`; no tiene `NotFound` | B1 lo suma, como dice el plan |
| `FormRecordWriter`, `FormsAccountDeletionParticipant`, `WhatsAppFlowSession` | Todavía no existen ni en las ramas: son de B8, B9 y B11 de la E14 | B3, B4, B7 y B9 esperan esas tareas |
| `formrecords.read` (rama `e14/contrato`) | Existe como `Permissions.Forms.RecordsRead` | K1 suma `RecordsExport` al lado |
| El seed de `TenantAdmin` | `SystemRoles.CreateTenantAdmin()` usa `Permissions.All`: un permiso de organización nuevo entra solo al seed | B1 no toca el seed; la migración de roles de B2 se lo da a los roles que ya existen |
| `FormWorkLease` [E12] | Índice único `(TenantId, UserId)` en `FormWorkLeaseConfiguration.cs`; `FormWorkLeaseStore.cs` está en `I/Modules/Forms/Persistence/Repositories/` con `ON CONFLICT ("TenantId", "UserId")`; `Kind` es `FormWorkLeaseKind` | B2 como dice el plan |
| `IMemberDirectoryReader` [E12] | Ya tiene `ListCompaniesByIdAsync` y `ListRolesByIdAsync`; no tiene búsqueda de cuentas por nombre | B5 suma solo la búsqueda por nombre; las empresas por id ya están |
| `IStructuredContactSource` [E12] | Tiene `FindAsync` de a uno y listas paginadas; no tiene nombres por lote ni búsqueda por nombre que devuelva ids | B5 los suma |
| `IUserDisplayNameReader` | `FindAsync(IReadOnlyCollection<Guid>)` devuelve id → nombre | B5 lo usa tal cual |
| Interfaces de servicio de Forms | Van en `A/Modules/Forms/Interfaces/Services/` (como `IFormCatalogService`), no en `Services/` como dicen los tickets de B4, B8 y B9 | esta guía las ubica ahí |
| `ApplySearch` | En `I/Persistence/Extensions/QueryableExtensions.cs` | B4 lo usa |
| Agrupar en otra zona | `AssistantUsageReader.cs` ya usa `ConvertTimeBySystemTimeZoneId` en un `GroupBy` | B9 copia esa forma |
| Moldes nombrados | Existen: `CompanyReader`, `FormCatalogFiltersPolicy`, `FormCatalogExportBuilder`, `IFormCatalogSpreadsheet`, `IWhatsAppContactSpreadsheet`, `WhatsAppFileResults`, `BusinessAssistantController`, `AssistantAccountDeletionParticipant`, `AssistantOrganizationSettingsConfiguration`, `20261010203618_SystemRoleAssistantPermissions`, `FormCatalogVolumeTests`, `SearchIndexTests`, `SortIndexTests`, `GrowingCollectionContractTests`, `FormsPersonalDataPurgeTests`, `FormWorkLeaseTests`, `ModelSnapshotTests`, el `RouteIsolationMatrixTests` de Forms y `scripts/arneses/verificar.mjs` | nada |

## Las tareas

### K0 · Confirmar lo que dejaron la base, la E12, la E13 y la E14 (KAN-343)

- **Hacer:** confirmar con `rg` cada nombre de la lista K0 del plan, sobre todo las columnas de `FormRecords` y `FormRecordValues` con `ChoiceFields` (`{id, key, name, type, value}`) y el texto sellado también en las opciones propias, `FormDefinitionStates.LastRecordNumber`, el `SourceKey` `whatsapp:<sessionId>` y que la baja de la cuenta deje `RespondentUserId` en `null` (`FormRecord.ForgetRespondent`). Cada diferencia va a «Cambios al contrato» y se ajusta la tarea que la usa.
- **No hacer:** programar, o cambiar la E14 desde acá. Si falta algo de la E14, se avisa y se frena.
- **Se comprueba:** «Cambios al contrato» tiene cada diferencia, o «K0 (<fecha>, <commit>): sin diferencias»; `node scripts/arneses/arnes.mjs alinear-etapas --detectar` sin hallazgos de la E15. Commit: `docs(formularios): K0 de la E15`.

### K1 · Publicar el contrato (KAN-344, R: permisos)

- **Archivos:** `P/Modules/Forms/Controllers/BusinessFormRecordsController.cs` (nuevo) y `BusinessFormsController.cs` [E14] para `GET /` y `GET /overview`; los contratos de «Archivos que los pasos no nombran» de la parte; los siete errores en `D/Forms/` (`FormRecordErrors.NotFound`, `FormRecordFilterErrors`, `FormRecordExportErrors`, `FormDashboardErrors`) con sus textos en `FormsTexts{,.en}.resx`; `formrecords.export` en `Permissions.cs` y `Permissions{,.en}.resx`, en `Area.formrecords`, con su `Includes` hacia `formrecords.read`.
- **Copia:** el K1 de la E14 (`e14/contrato`), sobre todo el controller en 501 hasta conectar su servicio.
- **Hacer:** las doce rutas del plan, cada una con su permiso, responden 501 hasta su tarea; las precisiones 1 a 10 en los cuerpos; cada lista anidada con su tope en `GrowingCollectionContractTests`; el par del `Includes` en `PermissionInclusionsTests` y en la lista «Hoy:» de `docs/rules/permisos.md`, en el mismo commit; el build regenera `openapi.json`, y se avisa al front que corra `npm run contracts`.
- **No hacer:** lógica, `[Idempotent]`, cuota propia o filtros por query.
- **Se comprueba:** el build sin advertencias, `PermissionInclusionsTests`, `PermissionTextsTests`, `ResourceParityTests`, `ErrorCodeTests`, `AccessDeclarationTests`, `GrowingCollectionContractTests` y, de integración, `ExplicitRouteInventoryTests`.

### B1 · Condición, errores y permiso (KAN-345, R: permisos)

- **Archivos:** `D/Forms/FormRecordCondition.cs`; los errores de K1 si falta alguno.
- **Copia:** `D/Forms/FormCatalogErrors.cs` [E12] y la gramática de `FormCatalogFiltersPolicy.cs` [E12].
- **Hacer:** la condición con los operadores de cada tipo (texto: `contains`, `equals`; número y fecha: `equals`, `gte`, `lte`; elegir una y sí o no: `in`; elegir varias: `anyOf`; todos: `answered`, `unanswered`, `notAsked`). `RecordFilter.Invalid` lleva su campo (`conditions[i]`, `received` o `sort`), y `TooManyAtOnce`, el `Retry-After`. El seed no se toca: `Permissions.All` ya lo incluye.
- **No hacer:** copiar la gramática de la E12: si las dos la necesitan, se centraliza ([duplicacion](../../rules/duplicacion.md)).
- **Se comprueba:** `T/Domain.UnitTests/Forms/FormRecordConditionTests.cs` (cada operador por tipo, cero y `false`); `ErrorCodeTests`, `PermissionTextsTests`, `ResourceParityTests`, `PermissionInclusionsTests`; un rol con solo `formrecords.export` ve la planilla (260).

### B2 · Tablas, índices, carril de la barrera y migraciones (KAN-346, R: datos y aislamiento)

- **Archivos:** `D/Forms/FormDashboardSettings.cs` y `FormRecordCatalogField.cs`, con sus configuraciones en `I/Modules/Forms/Persistence/Configurations/`; la barrera: `FormWorkLease.cs` suma `Lane` (`Catalogs` o `Records`) y `FormWorkLeaseKind` suma `RecordExport`; `FormWorkLeaseConfiguration.cs` pasa al índice único `(TenantId, UserId, Lane)`; `IFormWorkLease.cs` recibe el carril; `FormWorkLeaseStore.cs` hace `ON CONFLICT ("TenantId", "UserId", "Lane")`; migraciones `<fecha>_FormRecordsRead.cs` y `<fecha>_SystemRoleFormRecordsExport.cs`.
- **Copia:** `AssistantOrganizationSettingsConfiguration.cs` y `20261010203618_SystemRoleAssistantPermissions.cs`.
- **Hacer:** las columnas de «Datos» de la parte; los índices de esa parte (en `FormRecords` y en `FormRecordValues`, con `IX_FormRecordValues_Search_TextValue` parcial en `LongText`); el relleno de `FormRecordCatalogFields` con las respuestas que existen; las barreras que existen quedan en `Catalogs`; SQL en una línea y sin `\r`; el `Down` se niega si hay ajustes guardados; la excepción de la 0060 anotada en la migración.
- **No hacer:** auditoría o versión en `FormDashboardSettings`, ni FK en `UserId`. Una migración por vez: si otra sesión generó una, regenerá la tuya encima.
- **Se comprueba:** el aislamiento de las dos tablas; `SearchIndexTests` declara el índice nuevo; la migración hacia atrás; los roles existentes reciben el permiso; `FormWorkLeaseTests` con una barrera de catálogo y una de respuestas a la vez; `ModelSnapshotTests`.

### B3 · Las columnas y los campos sellados (KAN-347, R: datos)

- **Archivos:** `A/Modules/Forms/Services/FormRecordColumnsBuilder.cs`; `FormRecordWriter.cs` [E14] suma la escritura de `FormRecordCatalogFields` en su UoW.
- **Copia:** `FormCatalogExportBuilder.cs` [E12].
- **Hacer:** fijar las versiones una vez por pedido y deserializar cada `Questions` una vez; una columna por `FieldId`, primero el orden de la versión activa y después las retiradas, con las claves de la precisión 1; las subcolumnas salen de `FormRecordCatalogFields`, también los campos quitados, en su orden; `sortable` sigue la regla del orden (264).
- **No hacer:** escribir desde una lectura, o sacar las subcolumnas recorriendo las respuestas.
- **Se comprueba:** `FormRecordColumnsBuilderTests` (orden activo y retiradas; subcolumnas con un campo quitado; una publicación a mitad del pedido no mezcla columnas; un campo que solo selló una respuesta vieja aparece; una captura repetida no duplica).

### B4 · Filtros, orden y la planilla (KAN-348)

- **Archivos:** `A/Modules/Forms/Interfaces/Persistence/IFormRecordReader.cs`; `I/Modules/Forms/Persistence/Readers/FormRecordReader.cs` y `FormRecordQueryFilters.cs`; en `A/Modules/Forms/Services/`, `FormRecordFiltersPolicy.cs`, `FormRecordQueryService.cs` y su interfaz en `A/Modules/Forms/Interfaces/Services/`; `A/Modules/Forms/Validation/FormRecordFiltersValidator.cs`.
- **Copia:** `CompanyReader.cs`, `FormCatalogFiltersPolicy.cs` [E12] y `ApplySearch`.
- **Hacer:** `FormRecordQueryFilters` es la única función de filtros y orden; la política valida contra las columnas y decide en memoria qué versiones tienen cada pregunta, para `notAsked`; el orden de la precisión 2 (una opción por su texto sellado, un dato sellado con su tipo, lo vacío al final en los dos sentidos, desempate `-submittedAtUtc` e `Id`); `received.preset` en la zona de quien mira, con fin exclusivo; la búsqueda mira solo los textos largos.
- **No hacer:** un `CASE` por versión, traer las respuestas a memoria o poner filtros en los logs.
- **Se comprueba:** `FormRecordFiltersPolicyTests` y `FormRecordsTests` (la tabla de verdad de `answered`, `unanswered` y `notAsked`, igual en memoria y en SQL; cero y `false`; `anyOf`; una opción retirada; el orden por una opción y por un dato sellado numérico con lo vacío al final; una segunda página; un rango invertido y una columna que no ordena dan 400).

### B5 · Nombres por lote (KAN-349, R: aislamiento)

- **Archivos:** `IMemberDirectoryReader.cs` y `MemberDirectoryReader.cs` [E12] suman la búsqueda de cuentas por nombre entre todos los miembros, también los que se fueron (las empresas por id ya existen); `IStructuredContactSource.cs`, `DisabledStructuredContactSource.cs` y `WhatsAppStructuredContactSource.cs` [E12] suman los nombres por ids y la búsqueda por nombre, sin teléfonos. Los nombres de las cuentas, con `IUserDisplayNameReader.FindAsync`.
- **Hacer:** un pedido de cada uno por página; buscar en `respondent` pide hasta 100 ids por nombre (precisión 7); sin dato, «Persona sin información»; un cliente sin WhatsApp dice «Cliente».
- **No hacer:** leer tablas de WhatsApp ni de identidad desde Forms, o devolver teléfonos.
- **Se comprueba:** un pedido por página; un ex miembro y una cuenta dada de baja; sin WhatsApp; otra organización; `IdentityAccessTests` y las guardas de identidad, sin cambios.

### B6 · Conteos (KAN-350)

- **Archivos:** `FormRecordReader.cs` y `FormRecordQueryService.cs` suman `facets` y `facet-options`. Copia `CompanyReader.cs`.
- **Hacer:** cada dimensión ignora solo su filtro y se piden solo las visibles; «elegir varias» cuenta la respuesta en cada opción; hasta 20 opciones con `hasMore`; las opciones de la precisión 7 (las propias, de todas las versiones; las de catálogo, las que eligió alguna respuesta, con la última etiqueta sellada; `retired`).
- **No hacer:** una consulta por opción.
- **Se comprueba:** cada dimensión ignora la suya; las históricas en cero; una respuesta en dos opciones; 20 y `hasMore`; la segunda página de `facet-options`.

### B7 · Detalle, origen y navegación (KAN-351, R: permisos)

- **Archivos:** `A/Interfaces/Integrations/StructuredData/IStructuredRecordOriginSource.cs` y `A/Models/StructuredData/StructuredRecordOrigin.cs`; `I/StructuredData/DisabledStructuredRecordOriginSource.cs`, registrado con `TryAdd`; `A/Modules/WhatsApp/Services/WhatsAppStructuredRecordOriginSource.cs`; el reader suma el detalle y la navegación.
- **Copia:** `IStructuredContactSource.cs` y `DisabledStructuredContactSource.cs` [E12].
- **Hacer:** el origen sale del `SourceKey` (quién la mandó y cuándo); la conversación y `conversationInbox` (`customers` o `internal`) van solo si quien mira tiene el permiso de esa bandeja; el detalle trae la forma de la versión de la respuesta (`FormRecord.VersionId`, 266); la navegación de la precisión 4, una sola consulta de EF con subconsultas.
- **No hacer:** `ROW_NUMBER`, `LAG` o `LEAD` (EF no los traduce), SQL a mano o traer los ids; que el núcleo nombre Forms.
- **Se comprueba:** la forma es la de la versión de la respuesta; sin el permiso de la bandeja no hay conversación; sin WhatsApp no hay origen; anterior, siguiente y posición con empates, filtros y bordes en una consulta; ausente, excluida y ajena dan el mismo 404; `ModuleIsolationTests`.

### B8 · Excel (KAN-352, R: archivos y cuotas)

- **Archivos:** `A/Modules/Forms/Interfaces/Integrations/IFormRecordSpreadsheet.cs` e `I/Modules/Forms/FormRecordSpreadsheet.cs` (ClosedXML); `A/Modules/Forms/Interfaces/Services/IFormRecordExportService.cs`, y en `A/Modules/Forms/Services/`, `FormRecordExportService.cs` y `FormRecordSheetBuilder.cs`; el carril `Records` en `FormWorkLeaseStore.cs`.
- **Copia:** `IWhatsAppContactSpreadsheet.cs`, `WhatsAppContactSpreadsheet.cs` y `FormCatalogExportBuilder.cs` [E12].
- **Hacer:** toma la barrera del carril `Records` sin esperar, lee los ids ordenados hasta 10.001, los hidrata en lotes de 100 con un presupuesto de 30 s y suelta la barrera; la hoja sigue «El Excel» de la parte (tipos de celda, más de 15 dígitos como texto, un `=` literal, «elegir varias» unida con «; », la columna «pregunta · valor», la hoja «Respuestas»/«Responses», encabezados en el idioma del pedido con «Es cliente», el nombre del archivo en la zona de quien exporta). Cuenta en los topes por organización y de la instalación de la E12 (C11).
- **No hacer:** trabajos de fondo, o repetir la lectura por página. El carril `Records` no frena una vista previa de catálogo, ni al revés.
- **Se comprueba:** `FormRecordSheetBuilderTests` y `FormRecordExportTests` (10.000 y 10.001; `Busy` y una vista previa de catálogo que no la frena; `TooManyAtOnce` con `Retry-After`; el presupuesto; los tipos de celda, 16 dígitos, `=` y «; »; todas y solo las visibles, en es y en; los bytes se abren con ClosedXML; 250 filas sin releer por página).

### B9 · Tablero y ajustes (KAN-353, R: datos)

- **Archivos:** `A/Modules/Forms/Interfaces/Services/IFormDashboardService.cs`, y en `A/Modules/Forms/Services/`, `FormDashboardService.cs` y `FormDashboardBuilder.cs`; `A/Modules/Forms/Interfaces/Persistence/IFormDashboardSettingsRepository.cs` e `I/Modules/Forms/Persistence/Repositories/FormDashboardSettingsRepository.cs`; `UpdateFormDashboardSettingsRequestValidator.cs`; `FormsAccountDeletionParticipant.cs` y su cleanup [E14] suman los ajustes; la tabla se inscribe en `FormsPersonalDataPurgeTests` [E12].
- **Copia:** `AssistantUsageReader.cs` para agrupar y `AssistantAccountDeletionParticipant.cs`.
- **Hacer:** agrupar en SQL en la zona de quien mira, con `ConvertTimeBySystemTimeZoneId` dentro del `GroupBy`; semanas de lunes a domingo; todos los períodos, también los vacíos, hasta 366; hasta seis filas con «Otras»; `share` y `sumShares` con dos decimales `AwayFromZero` y `null` sin base; los números como texto decimal canónico; el `PUT` reemplaza todo en una UoW; una clave que ya no existe se ignora al leer.
- **No hacer:** comparar con el período anterior, o guardar los filtros.
- **Se comprueba:** `FormDashboardBuilderTests` y `FormDashboardTests` (otra zona alrededor de la medianoche; semanas, días vacíos y 366; seis filas con «Otras» y ninguna tarjeta para una fecha; un `countBy` por tarjeta y sumas sin redondeo; `share` en «elegir varias», en «Otras» y sin respuestas; la baja de la cuenta borra los ajustes).

### B10 · La lista (KAN-354)

- **Archivos:** `IFormReader.cs`, `FormReader.cs` y `BusinessFormsController.cs` [E14] suman `recordCount`, `lastRecord` y `GET /overview`.
- **Hacer:** los filtros de las dos rutas en una sola función; `lastRecord` es la respuesta con `Number = LastRecordNumber`; `overview` trae solo los publicados, con el nombre de la versión activa; los órdenes nuevos entran en `SortIndexTests` como proyecciones sin índice (precisión 3), con los formularios sin respuestas al final.
- **No hacer:** una consulta por fila, o el nombre del borrador en `overview`.
- **Se comprueba:** una consulta paginada; `overview` con el nombre de la versión activa aunque el borrador cambió; `null` sin `formrecords.read`; cada orden, con los que no tienen respuestas al final.

### B11 · Rutas, contrato y ficha (KAN-355, R: permisos)

- **Archivos:** `BusinessFormRecordsController.cs`, `P/Modules/Forms/FormRecordFileResults.cs` y los ejemplos en `FormsContractContributor.cs`; la variante «filtros en el cuerpo», con su orden propio, en `docs/rules/paginado-y-busqueda.md`; las relaciones en `GrowingCollectionContractTests`.
- **Copia:** `BusinessAssistantController.cs` y `WhatsAppFileResults.cs`.
- **Hacer:** ninguna ruta sigue en 501; el archivo va adjunto, en UTF-8, con `no-store` y `nosniff`; `ToString` de los pedidos sin filtros; los ejemplos reales, con errores y vacíos, en `docs/contracts/examples/forms.json`.
- **No hacer:** filtros privados por query.
- **Se comprueba:** cada ruta con 401, 403, la feature apagada (404), 400 y el paginado, en `FormRecordsTests` y en el `RouteIsolationMatrixTests` del módulo; `FormsContractExamplesTests` y `FormsContractExamplesCoverageTests`.

### B12 · Volumen (KAN-356)

- **Archivos:** `T/Api.IntegrationTests/Modules/Forms/FormRecordsVolumeTests.cs`. Copia `FormCatalogVolumeTests.cs` [E12].
- **Hacer:** sembrar unas 10.000 respuestas y correr un EXPLAIN sobre el SQL real de EF (`ToQueryString`) de la lista, la planilla (también ordenada por un dato sellado), los conteos, la navegación, los ids del Excel y el tablero; cada una usa su índice.
- **No hacer:** escribir a mano el SQL del EXPLAIN.
- **Se comprueba:** el test, solo, con `--integracion --clase FormRecordsVolumeTests`.

## Supuestos de esta guía

Se confirman o se corrigen antes de programar:
1. La E15 arranca con el back de la E14 mergeado en `main`, no sobre sus ramas.
2. Se sube por bloques en PR, como la E14 (#40 y #41), aunque las reglas dicen «todo en main»: cada tarea commitea por su cuenta y el usuario decide cuándo se arma el PR del bloque.
3. Los tableros de la v192 del lienzo ya traen los redibujos que la spec marca «Se redibuja» (tienen «Ordenar por» y «N de M respondidas»); si alguno no, la tarea del front que lo usa sigue con lo demás y lo avisa.
4. B5 no suma empresas por id: `ListCompaniesByIdAsync` ya existe.
5. B1 no toca el seed de `TenantAdmin`: `Permissions.All` ya incluye todo permiso de organización.
