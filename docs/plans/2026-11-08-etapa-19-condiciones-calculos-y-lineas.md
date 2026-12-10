# E19 · Condiciones, cálculos y líneas · plan ejecutable

**Estado:** en curso · [Spec](formularios/19-condiciones-calculos-y-lineas.md) y [contrato, datos y pasos](formularios/19-parte-contrato-datos-y-pasos.md). Tableros redibujados y aprobados en el lienzo v189 (decisión 287), con el recorrido guiado `un-pedido-con-renglones`.

| Parte | Tareas | Estado |
| --- | --- | --- |
| Contrato | K0 | Hecha |
| Contrato | K1 | Hecha |
| Contrato | K2 | Hecha · Meta publicó 7 de 7 con cero errores de Flow JSON en la [cuenta de prueba](https://business.facebook.com/latest/whatsapp_manager/flows?business_id=3463172367157242&asset_id=1658125822339116) |
| Back | B1–B10 | Hechas |
| Front | F1–F7 | Hechas |
| IA y MCP | Lecturas de Formularios | Hechas |
| Reportes | `form_submissions@1` | Pendiente de soporte del motor antes del cierre |

## Forma de trabajo

Modo rápido ([etapa en paralelo](../guides/etapa-en-paralelo.md) y [ADR 0071](../decisions/0071-conductor-en-carriles.md)): contrato primero; después los carriles del back y el front a la vez; la revisión en paralelo, con los tests enteros y los detectores; los arreglos; la última revisión de código y el cierre. No hay puerta por etapa: el E2E real, la galería y el recorrido van en la verificación de la etapa (abajo), sobre una copia de su corte, mientras se programa la siguiente. Un arreglo corre solo lo que toca. La tabla de estado la actualiza el cierre del conductor ([conducir una etapa](../guides/conducir-una-etapa.md)). El evaluador, la fórmula, la captura y el Flow arrancan con su test en rojo.

**Revisión adversarial** ([AGENTS.md](../../AGENTS.md)): una vez, en la revisión de la etapa, un revisor por cada tema de riesgo de las tareas **(R)**.

**Reglas de cada chat:** todo en main, sin ramas, worktrees, stash, reset ni push; commits propios con `git commit -- <rutas>`, en español y conventional, con la línea `Tarea: 19-condiciones-calculos-y-lineas/<id>`; con la app levantada, nadie edita el `src` del front; TDD donde hay lógica. Cada tarea corre su test dirigido y el build (en el front, `tsc -b` y el lint de lo que tocó), con `node scripts/arneses/verificar.mjs` en el back y `node scripts/verificar.mjs` en el front; los tests enteros, los de integración y los de seguridad corren una vez, en la revisión de la etapa. El contrato no cambia sin anotarlo en «Cambios al contrato»; ninguna clave real pasa por vos; al usuario, solo lo de producto, por la Guía.

## Qué se verificó al arrancar

| Fila de la spec | Qué se encontró | Qué cambia |
| --- | --- | --- |
| [Meta] Una pantalla por ítem | Probado allá el 6 y el 7/11, con el `routing_model`. **El bloque al final** pasó el 9/11 solo con la pantalla de cierre, y 10 ítems de 600 caracteres con eñes, 34,6 KB, llegaron enteros (traspaso 12, §4). | B4 suma la pantalla de cierre (204). K2 la prueba. La respuesta grande, con número propio, va a la I1 de la E10 (123). |
| [Meta] `If` y su expresión | Allá (CO1-A, 2026-11-11): una comparación por `If`, sin `&&` ni `\|\|`, y hasta tres anidados. En Flow JSON 7.3 `>`, `>=`, `<` y `<=` comparan solo números, `==` pide el mismo tipo (los números y fechas son texto, y `PhotoPicker`/`DocumentPicker` devuelven un arreglo) y `${screen.<pantalla>.form.<campo>}` existe desde Flow JSON 4.0. | B4 frena con `ConditionNotSupported`. F2 y F5 muestran `reason: "file"` (315) en el aviso y la fila de problemas ya dibujados. |
| [Meta] Archivo con «Mostrar si» | Meta no admite `PhotoPicker` ni `DocumentPicker` dentro de un `If`; allá aceptó saltear la pantalla del archivo desde la anterior con un `If` de un `Footer` por rama. | B4 y K2. |
| Allá: renglones | Probado de punta a punta con Meta el 9/11. Los ítems van en una columna `Row`; acá, en `FormRecordRowValues`. Sirven 450 campos, cómo empareja «Pasan al bloque», el mismo ítem para varias condiciones, el Excel por ítem (227) y el cálculo del ítem (233). | B3, B4, B7 y B8 los toman. |
| Datos de referencia | `ICurrencyCatalog.FindAsync` da `MinorUnits` (`int?`); `ValidCurrency()` está en `ValidationRules.cs`; `Money.Round` usa `AwayFromZero`. | B2 (232). |

## Contrato

**Sin rutas, permisos ni acciones del asistente nuevos** (0057 y 0068). Se amplían las rutas existentes de la E12 a la E16 en `FormsContractContributor.Forms.cs`, con `[Access(Access.Business)]`, `[FeatureGate("forms")]` (o `whatsapp` en las bandejas), cuotas generales y la misma concurrencia e idempotencia. La tabla completa de rutas, cuerpos, valores (`hidden`, `money`, `rows`), puertos y los nueve errores nuevos (`Forms.Draft.ConditionInvalid`, `FormulaInvalid`, `RowsInvalid`, `RowsEmpty`, `WhatsApp.Flow.ConditionNotSupported`, `RowsMinimumOverLimit`, `ValidationUnlocated`, `Forms.Record.RowsInvalid` y `Forms.RecordExport.TooManyRows`) con sus textos es/en en `FormsTexts.resx` y `WhatsAppTexts.resx` es la de [`19-parte-contrato-datos-y-pasos.md#contrato`](formularios/19-parte-contrato-datos-y-pasos.md#contrato), más dos precisiones: `componentCount` es el de la pantalla más cargada, y en el Excel un monto lleva su moneda en el encabezado («Total (ARS)»).

### K0 · Lo que dejó la etapa anterior

Se confirmaron las piezas en `main` con E18 verificada. Las diferencias para los carriles siguientes están en «Cambios al contrato».
- **E14:** `FormQuestionType`, `FormDraft` (`titles[]` con `start`), `FormVersion` y `FormRecordValues` (clave `(TenantId, RecordId, FieldId, Position)`, `NumberValue numeric(28,10)`); `FormDraftEditor` (8/8 deps), `FormPublicationPolicy` (8/8 deps), `FormVersionCreator`, `FormPublicationService` (8/8 deps), `FormRecordService.CaptureAsync`, `FormRecordValuesBuilder`, `FormRecordWriter` (8/8 deps), `FormOfferBuilder`, `FormRecordSource` y `FormRecordCardBuilder`; `WhatsAppFlowBuilder`, `WhatsAppFlowReplyVerifier` (16 KiB, 50 campos), `WhatsAppStructuredFormChannel.Check`, `WhatsAppFlowLimits.Profile` en `D/WhatsApp/WhatsAppFlowBinding.cs` y `WhatsAppFormCardBuilder`; `StructuredFormModels.cs` y `StructuredRecordModels.cs`; `issues[]` y `changes[]`; `Forms.Record.InvalidResponse`, `WhatsApp.Flow.TooManyComponents`, `ResponseTooLarge`, `Forms.Catalog.FieldInUse` e `ItemInUse`; `FormsAccountDeletionParticipant` y el Meta simulado (`TestFeatures/WhatsAppBrowser/`); en el front, `QuestionEditor.tsx`, `PublishDialog.tsx`, `FormPreviewPhone.tsx` y `src/modules/whatsapp/chats/components/FormMessageCard.tsx`.
- **E15:** `FormRecordCondition` y `FormRecordFiltersPolicy`, con la tabla de verdad de `unanswered` y `notAsked`; `FormRecordQueryFilters`, `FormRecordReader{,.Detail,.Dashboard,.Export,.Facets}.cs`, `FormRecordQueryService`, `FormRecordColumnsBuilder`, `FormRecordRowBuilder`, `FormRecordDetailBuilder`, `FormRecordSheetBuilder`, `IFormRecordSpreadsheet`, `FormRecordExportService` y `FormDashboardBuilder`; la hoja «Respuestas»; el índice trigram y `SearchIndexTests`; los valores `{kind}`; en el front, `FormRecordsPage.tsx`, `lib/values.ts`, `lib/recordFilters.ts`, `lib/recordFilterChips.ts`, `RecordFiltersMenu.tsx`, `RecordFacetControl.tsx`, `RecordsFilterBar.tsx`, `QuickView.tsx`, `RecordValues.tsx`, `RecordFullPage.tsx`, `ExportDialog.tsx`, `FormDashboard.tsx`, `lib/recordForm.ts` y `RecordForm.tsx` (266).
- **E16 y E17:** `FormRecipientFilterPolicy`, `recipientFilters[]` (`fixed`, `recipient`), `warnings[]`, `offerProblems`, `CatalogQuestionFields.tsx` y la zona «Avisos»; `FormDefinitionCopyCreator` y las lecturas que parten de la definición.
- **E18:** `flow-static-7.3-r10`, donde cada pregunta de archivo abre su pantalla y las siguientes la comparten; 64 KiB con archivos, los tipos `Photo` y `Document` y `StoredFileResults` (`KAN-451`).
- **E12, E13 y Base 2:** `FormsContractContributor.Forms.cs`, `FormsContractExamplesCoverageTests`, `FormsPersonalDataPurgeTests`, `fields[].id` (`Guid`) de los campos numéricos de catálogo, `parseDecimalText` en `src/shared/format/parsers.ts`, `numberAmbiguous` (207), `Picker` (262) y el orden por columnas (264).
- **Rendimiento (`KAN-473`):** `FormReader` usa las proyecciones `FormCatalogReferences` y `FormCatalogFieldReferences` para los usos de catálogos y campos. `FormRecordExportService` hidrata en lotes de 1.000 y ya aplica una barrera de concurrencia y un presupuesto de tiempo.

### K1 · Publicar el contrato

El chat del contrato actualiza los contratos HTTP y `FormsContractContributor.Forms.cs`, regenera `docs/contracts/openapi.json` y anota temporalmente en `FormsContractExamplesCoverageTests.NotReachableYet` los códigos HTTP que alcanzará B10. K1 publica el esquema anticipado con la disponibilidad de cada ampliación. Los pedidos válidos previos conservan su conducta. Los clientes empiezan a enviar y usar los campos nuevos con B3 para borradores, B7 para lecturas y filtros, y B8 para exportación y tablero. `ClosedStageNo501ContractTests` sigue aplicando ([ADR 0077](../decisions/0077-patrones-transversales-pre-e18.md), `KAN-459`). El front corre `npm run contracts` y `npm run contracts:check`.

### K2 · Lo que falta probar con Meta

En el Flow Builder de la app de Meta de desarrollo (303), sin levantar la app ni pasar claves por el agente: el agente escribe los siete Flow JSON en `.local/` y los sube y publica él mismo desde el Chrome del usuario (`AGENTS.md`, regla del 2026-11-25). K1, B1–B3 y F1–F7 no esperan a K2; solo B4 espera confirmar:
1. `==` de `Dropdown`, `RadioButtonsGroup` y `CalendarPicker` contra un literal y contra `${data.…}`;
2. `!= ''` y `== ''` en `TextInput`, `Dropdown` y `CalendarPicker` opcionales vacíos;
3. `${screen.<pantalla>.form.<campo>}` desde una pantalla posterior;
4. un `CalendarPicker` dentro de un `If`, y tres `If` anidados, sin `else`;
5. la marca `<clave>_shown`, fijada con `update_data` en `RadioButtonsGroup` y `Dropdown`, leída en la misma pantalla y en una posterior;
6. un `If` con un `Footer` por rama que saltea una pantalla con `PhotoPicker`, con su `routing_model`, también con la foto al final hacia la pantalla de cierre;
7. el bloque al final: el «No» y el último ítem navegan a la pantalla de cierre, y ninguna pantalla de ítem manda.

Cada Flow vale solo sin `validation_errors`. Lo que Meta rechace va a «Cambios al contrato» antes de B4 y frena con `ConditionNotSupported`.

**Texto para el chat del Contrato**

```text
Leé AGENTS.md, este plan y la spec de la E19 con su parte, con las decisiones 264, 266 y 315 de la hoja de ruta. K0: confirmá cada nombre de la lista en el código y anotá lo que difiera en «Cambios al contrato». K1: publicá el contrato en FormsContractContributor.Forms.cs, generá openapi.json, anotá en FormsContractExamplesCoverageTests.NotReachableYet los códigos nuevos hasta B10 y avisá a la Guía. K2: escribí los siete Flow JSON en .local/ y subilos y publicalos vos desde el Chrome del usuario en el Flow Builder de la app de desarrollo (303), comprobando que validation_errors vuelva vacío. Reglas: las de «Forma de trabajo» de este plan.
```

## Back

Cada tarea toma sus archivos, su molde y sus tests de la tabla de [`19-parte-contrato-datos-y-pasos.md#pasos`](formularios/19-parte-contrato-datos-y-pasos.md#pasos), con `Result` y ProblemDetails, `OperationLog.RunAsync`, `[LoggerMessage]` (nunca fórmulas con datos ni valores), `TimeProvider`, textos es/en y una UoW por escritura. Forms y WhatsApp se hablan solo por `StructuredData`, y nada escrito por una persona se ejecuta como SQL (ADR 0053).

1. **B1 · Condiciones en memoria.** `D/Forms/FormConditionEvaluator.cs` junto a `FormRecordCondition.cs` [E15], sumando `notShown` y una tabla de casos compartida con SQL (B7).
2. **B2 · La fórmula.** `D/Forms/FormFormula.cs` y `FormFormulaEvaluator.cs` en `decimal`, con redondeo al par (`MidpointRounding.ToEven`, 232) a los decimales sellados en cada cálculo (también por ítem) y suma sobre lo ya redondeado, sin tocar `Money.Round`. Desborde: > 13 dígitos enteros en monto y > 15 en número (T9).
3. **B3 · Las preguntas en el borrador (R: datos, por los bloqueos).** `FormLogicPolicy.cs` (con `ICurrencyCatalog`), respetando las **8/8 dependencias** de `FormDraftEditor` y `FormPublicationPolicy` (`ServiceDependencyCountTests`):
   - reserva las identidades de preguntas y opciones nuevas, resuelve las referencias temporales del pedido según el contrato y valida la lógica con las identidades definitivas antes de guardar;
   - sin cálculo ni pregunta del bloque en «Mostrar si», y sin «Mostrar si» en el bloque ni en sus preguntas; Foto y Documento anteriores admiten `answered` y `unanswered` (315);
   - un cálculo del bloque usa solo su ítem, y uno externo usa el bloque solo en `rowSum` (233), sin mezclar dos monedas; un monto sella `decimals = MinorUnits` (sin `MinorUnits` → `FormulaInvalid`) y cambiar moneda o pasar número ↔ monto cambia identidad (T17);
   - `ItemInUse` cuenta las opciones selladas en los ítems (129) y las condiciones en `uses: forms`, bloqueando definiciones antes de borrar opciones (orden E16). `titles[].start` cuenta el bloque como una sola pregunta y se corre al meter o sacar preguntas.
4. **B4 · Publicar y el Flow, con `flow-static-7.3-r11` (R: Meta).** Sin condiciones ni bloque mantiene los bytes de `r10` [E18]; con alguno, `r11`, respetando las **8/8 dependencias** de `FormPublicationService`:
   - una comparación por `If`, sin `&&` ni `||` y hasta tres anidados; lo no soportado —incluida cualquier condición sobre Foto o Documento (`reason: "file"`, 315)— devuelve `ConditionNotSupported`;
   - una pregunta de archivo con «Mostrar si» (sobre una pregunta anterior soportada) se saltea desde la pantalla previa con un `If` de un `Footer` por rama (o frena con `file` si esa previa ya ramifica);
   - una pantalla por ítem hasta 10 o el máximo con el mismo `name`, `routing_model` con las dos ramas, textos en `data` por idioma (T6) y **pantalla de cierre** (204) cuando el bloque o un archivo salteado van al final (ninguna pantalla de ítem manda);
   - topes: 50 componentes por pantalla (contando cada `If`), 64 KiB con bloque (`_r<n>`), 450 campos en `WhatsAppFlowReplyVerifier`, `ValidationUnlocated` con los dos `GET` de Meta y respuestas con ítems/ocultas en el Meta simulado.
5. **B5 · Tabla, columnas y migración (R: datos, migración y aislamiento).** `FormRecordRowValue`, su configuración, `<fecha>_FormLogic.cs` (`HiddenFieldIds`, `Currency char(3)` con CHECK a `NumberValue`, índices de catálogo y trigram) y `["tenant.FormRecordRowValues"] = Kept(...)` en `FormsPersonalDataPurgeTests.cs` (decisión 23). Extiende las proyecciones de KAN-473 para conservar «Lo usan» y `FieldInUse` sin escanear borradores y versiones en cada lectura. La migración y su control documentan la excepción de la ADR 0060, con el efecto de volver a la imagen anterior. El `Down` se niega si hay datos E19 que perdería o que la imagen anterior no podría leer.
6. **B6 · La captura (R: datos).** `FormRecordLogicPolicy.cs` y `FormRecordValuesBuilder.cs`, sin pasar de **8/8 dependencias** en `FormRecordWriter`: orden visibilidad → descarte → ítems → sellado → cálculos (primero por ítem, luego externos), más limpieza de `ChoiceLabel` de ítems en `FormsAccountDeletionParticipant`.
7. **B7 · Lo que se lee.** `FormRecordColumnsBuilder`, `FormRecordRowBuilder`, `FormRecordDetailBuilder`, `FormRecordFiltersPolicy`, `FormRecordQueryFilters`, `FormRecordReader{,.Detail,.Dashboard,.Export,.Facets}.cs` (`ListRowValuesByRecordIdsAsync`, `PersistenceNamingTests`) y `FormRecordQueryService`, leyendo desde la definición [E17] y exponiendo la forma de la versión (266).
8. **B8 · Excel y tablero (R: archivos).** Una sola hoja (227), `rowsPer` (`item` o `record`), conteo previo con tope de 100.000 filas (`TooManyRows`), montos en el tablero y descarga por `StoredFileResults` [E18, `KAN-451`]. Conserva el tope de 10.000 respuestas, los lotes de 1.000, la barrera y el presupuesto de KAN-473. Cuenta antes de abrir el escritor e hidrata en bloque solo el lote en curso.
9. **B9 · La tarjeta y «Mensajes» (R: permisos).** `FormRecordSource`, `FormRecordCardBuilder` y `WhatsAppFormCardBuilder`: un ítem numerado por línea con « · », cálculos y guarda `formrecords.read`.
10. **B10 · Contratos y ejemplos.** Contratos HTTP, `FormsContractContributor.Forms.cs`, `StructuredFormModels.cs` y `StructuredRecordModels.cs`; graba ejemplos reales en `docs/contracts/examples/forms.json` con `FormsContractExamplesTests` y vacía `NotReachableYet`.

**Texto para el chat del Back**

```text
Leé AGENTS.md, este plan, la spec de la E19 con su parte, las decisiones 264 y 266 de la hoja de ruta y las fichas de su «Qué leer». Esperá K0 y K1, y K2 antes de B4. Hacé B1 a B10 en orden, copiando el molde de cada tarea; no toques el front ni la tabla de estado del plan. La revisión adversarial de las tareas (R) va después, en la revisión de la etapa. Reglas: las de «Forma de trabajo» de este plan.
```

## Front

Las pantallas copian los tableros aprobados en v189, con i18n en es y en, tipos generados, `shared/format` y TanStack Query; el front nunca recalcula respuestas guardadas (muestra lo sellado por el servidor, y en F3 deja lista la aritmética exacta con redondeo al par que usa la vista previa en gris de la E20, decisión 234). Todo texto dice «ítem» («item»). Tests con MSW, ejemplos exportados, zod estricto y axe.

1. **F1 · Tipos y llamadas.** Suma a `F/src/modules/forms/api/forms.ts` [E14] y `records.ts` [E15], y a `F/src/modules/whatsapp/chats/api/chats.ts` [E14]. Copia la API de la E18. El editor envía los UUID temporales y concilia las referencias con las identidades devueltas al guardar, conservando las claves locales. Tests: zod estricto con los ejemplos de B10, también la columna del bloque y los valores `hidden`, `money` y `rows`.
2. **F2 · «Mostrar si».** `components/logic/ConditionsEditor.tsx` y `lib/conditions.ts`, que evalúa como B1. Tableros `FRM-Editor-Condiciones` y su teléfono. Tests: pregunta, condición y valor en la pieza (262); solo las anteriores que sirven (Foto y Documento con `answered`/`unanswered`, 315); el aviso de WhatsApp debajo de la condición con cada `reason` de `ConditionNotSupported`, incluidos fecha anterior/posterior y `file` (235 y 315); «Agregar condición» grisado con «No hay preguntas anteriores que sirvan.»; la referencia rota, con «Corregir»; hasta 10; «1.500» marca `numberAmbiguous` en su campo (207); `FormPreviewPhone.tsx` muestra y oculta; la tabla de casos de B1.
3. **F3 · La pregunta «Cálculo».** `components/logic/CalculationEditor.tsx`, `lib/formula.ts` y `lib/decimal.ts`, la aritmética decimal exacta con el redondeo al par (232), que usa la vista previa de la E20; lo escrito, acá o en una condición, se lee con `parseDecimalText` de `src/shared/format/parsers.ts` [E12] (207), con los dígitos de su pregunta (T9), y `lib/decimal.ts` opera sobre ese texto. Tableros `FRM-Editor-Calculo` y su teléfono. Tests: piezas y «Agregar dato ▾»; «1.500» ambiguo en un número fijo; en el bloque, solo lo de su ítem; la pregunta, la suma y la moneda en la pieza, sin diálogo (262), también con un cálculo del ítem; «Falta un dato después de «+».» y el dato quitado; «Es un monto», con la moneda de los datos de referencia; el teléfono no la muestra.
4. **F4 · El bloque.** `components/logic/RowsBlockEditor.tsx`; suma «Agregar bloque» a la banda, «Se carga varias veces» a `QuestionEditor.tsx` y la pantalla de un ítem a `FormPreviewPhone.tsx` [E14]. Tableros `FRM-Editor-Lineas` y su teléfono, y «Pasar al bloque» en `FRM-Editor-Condiciones`. «46 de 50 componentes» sale de `componentCount` del último `publication-checks`, desde 45: el front no cuenta. Tests: los de F4 de la spec, con «Ya hay un bloque.» y «¿Pasar «Monto» al bloque?».
5. **F5 · Publicar.** Suma a `PublishDialog.tsx` [E14 y E16]. Tablero `FRM-Publicar-19`. Tests: los de F5 de la spec, con cada `reason` de `ConditionNotSupported`.
6. **F6 · Planilla, detalle, filtros, tablero y tarjeta.** El bloque, en `components/records/RecordRowsTable.tsx` y `RecordRowsCards.tsx`, nuevos y de solo lectura, sobre `Table` de `table.tsx`, que usa `RecordForm.tsx`. Suma a `FormRecordsPage.tsx`, `lib/recordFilters.ts` (habilita `"Calculation"`, expande `col.questions[]` del bloque y admite operadores de presencia sin `values`), `lib/recordFilterChips.ts` (encabezado del bloque y chip `«(en algún ítem de {Bloque})»`), `RecordFiltersMenu.tsx`, `RecordFacetControl.tsx`, `RecordsFilterBar.tsx`, `QuickView.tsx`, `RecordFullPage.tsx`, `lib/recordForm.ts`, `RecordForm.tsx`, `RecordValues.tsx`, `FormDashboard.tsx` y `lib/values.ts` [E15], y a `F/src/modules/whatsapp/chats/components/FormMessageCard.tsx` [E14]. Tableros `FRM-Respuestas-19`, `FRM-Respuesta-19`, `FRM-Tablero-19` y `WA-Chats-Respuesta-19`, con sus teléfonos. Tests: los de F6 de la spec, más operadores con `values: []`, el número del ítem sin encabezado y «Ítem» para el lector de pantalla, los datos del catálogo como columna, el recuadro también en la vista rápida sin desplazarse de costado y la tarjeta.
7. **F7 · Exportar.** Suma «Filas» a `ExportDialog.tsx` [E15] (reusando chips de `lib/recordFilterChips.ts`). Tablero `FRM-Respuestas-Exportar-19`. Tests: «Filas» en la pieza (262), con «Una por ítem de Productos» y «Una por respuesta»; el chip «Estado: Dañado (en algún ítem de Productos)»; `TooManyRows` con su texto.

**Texto para el chat del Front**

```text
Leé AGENTS.md del front, ../ArquitecturaBaseMutitenant/docs/plans/2026-11-08-etapa-19-condiciones-calculos-y-lineas.md y la spec de la E19 con su parte, con las decisiones 262 a 264, 266, 269, 287 y 315 de la hoja de ruta. Esperá K1 y corré npm run contracts. Hacé F1 a F7 contra los tipos generados, copiando los tableros aprobados en v189; no toques el lienzo, las specs, el back ni la tabla de estado del plan. Verificá cada tarea solo con sus tests dirigidos y node scripts/verificar.mjs (tsc -b y lint de lo tocado); npm run build lo corre la revisión del código listo. Reglas: las de «Forma de trabajo» de este plan.
```

## IA, reportes y MCP de la etapa

- **Acciones (`IAssistantActionSource`):** ninguna; el diseño y la publicación de formularios siguen bajo [ADR 0057](../decisions/0057-la-ia-propone-y-una-persona-crea.md) y [ADR 0068](../decisions/0068-acciones-del-asistente.md).
- **Lecturas (`IReadCapabilitySource`, [ADR 0074](../decisions/0074-ia-integral-reportes-y-mcp.md)):** `FormReadSource` y `FormRecordReadSource` exponen definiciones y respuestas por el catálogo existente. En MCP, una credencial recibe detalle y cantidades de adjuntos según su permiso de Formularios. El enlace a la conversación requiere el permiso de la bandeja medido para una cuenta.
- **Reporte (`IReportDatasetSource`):** `form_submissions@1` ([E15 B13–B14](../backlog.md#e15--bloque-ia-b13b14-espera-kan-335-y-kan-341)) mantiene una fila base por respuesta, agrega los cálculos de nivel respuesta y la cantidad de ítems. Las métricas con moneda exigen agrupar o filtrar por `currency` (`Reports.Query.MixedCurrencies`). Es requisito del cierre y se expondrá por el catálogo MCP con los permisos y el aislamiento de B13–B14.
- **Dependencia del reporte:** el motor declara campos estáticos y dimensiones escalares. Antes de registrar el dataset, tiene que resolver los campos tipados del formulario autorizado y admitir dimensiones multivaluadas al agrupar. Según B13 de la [guía de E15](formularios/15-parte-guia-por-tarea.md#b13--el-dataset-form_submissions1), una respuesta cuenta en cada empresa al agrupar y sigue siendo una fila en la consulta base.

## Revisión y cierre

Sin tareas: los hace el conductor ([conducir una etapa](../guides/conducir-una-etapa.md)). La lista de control de la revisión suma el riesgo de la [prueba integral de ArquitecturaBase](../backlog.md#lo-que-vio-la-prueba-integral-de-arquitecturabase): la vista previa del formulario aplica las condiciones (O17). Al cerrar, `docs/features/formularios.md` suma la sección; `docs/features/whatsapp.md`, el perfil `r11`, y nace el `AGENTS.md` de `components/logic/` en el front.

**Pendiente para la I1 de la E10.** Con el número de una organización de prueba: las pruebas de «Cómo se cierra» de la spec, con el bloque al final, una respuesta de unos 40 KB y, en un celular, una pregunta condicional y una pantalla de archivo salteada.

## Verificación de la etapa

Lo que recorre la verificación de esta etapa, el segundo hito, después del código listo ([conducir una etapa](../guides/conducir-una-etapa.md)). Cuando el cierre retira el plan, esta sección pasa a `docs/backlog.md`, a «Verificación de la etapa 19-condiciones-calculos-y-lineas».

- **E2E real** (`F/scripts/test-e2e-real-condiciones-calculos-lineas.mjs`), con «Pedido de materiales» y el Meta simulado: publicar; capturar con 3 ítems, con uno y «No», con mínimo 0 y «No», con el bloque al final y con «Monto» oculto; verlas en la planilla, el detalle, el Excel con una fila por ítem y el tablero; copiar el formulario.
- **Recorrido** (`--etapa=19-condiciones-calculos-y-lineas`, a 1440 y 390): `F/scripts/recorrido-usuario-condiciones-calculos-lineas.mjs` (`un-pedido-con-renglones`), registrado en `stageJourneys` de `F/scripts/recorrido-usuario.mjs`.
- **Galería** (`F/scripts/galeria-etapa-19.mjs` y `F/scripts/capturas/etapa-19.json`), contra los tableros v189/v192 de la etapa (y verificación en 320 px de la tarjeta de ítems).

## Relación con otras etapas

**Usa de las anteriores:** lo de K0, la gramática C5 de la E12 y, de la base, los botones que trabajan (43 y 115), `PageLoading`, `FormSkeleton` y la escala (180). No suma fuentes a la campana.

**Deja para las siguientes:**
- **Borrador y versión:** los tipos `Calculation` y `Rows`; `visibleIf`, `calculation` (con `catalogFieldId`), `rows` y `rowsOf`.
- **Back:** `FormConditionEvaluator` (en memoria, sin ítems), `FormFormula`, `FormFormulaEvaluator`, `FormRecordRowValue`, `FormLogicPolicy` y `FormRecordLogicPolicy`; la tabla `FormRecordRowValues`, `FormRecords.HiddenFieldIds` y `FormRecordValues.Currency`.
- **Lectura:** los valores `hidden`, `money` y `rows`; `notShown`; «En algún ítem de…» en `FormRecordQueryFilters`, con varias condiciones en el mismo ítem.
- **Puertos y Flow:** `StructuredFormVersion` con `VisibleIf`, `Calculation` y `Rows`; `StructuredRecordCapture.Rows`; `StructuredRecordCard` con ítems; `flow-static-7.3-r11`, el último hasta la E21; el Meta simulado con ítems.
- **Errores:** los nueve de la tabla del contrato, el aviso `RowsOverLimit` y `movedToBlock`.
- **Front:** `components/logic/ConditionsEditor.tsx`, `CalculationEditor.tsx` y `RowsBlockEditor.tsx`; `components/records/RecordRowsTable.tsx` y `RecordRowsCards.tsx`, de solo lectura; `lib/conditions.ts`, `lib/formula.ts` y `lib/decimal.ts`; los textos del bloque en `forms.json`.
- **Para quién:** la E20 carga con `lib/conditions.ts` y la captura del bloque, también el cálculo de cada ítem; la E21 suma «algún ítem» en memoria, con la regla de B7, lee `FormRecordRowValues`, pone el cálculo del ítem en el PDF como una pregunta más del bloque y suma `r12`; la E22 copia la fórmula por `catalogFieldId`; la E23 saltea el bloque al prellenar, y tampoco prellena una pregunta con «Mostrar si» ni la que fija una marca, que arranca en `false` y un valor prellenado no cambia; la E25 copia `FormLogicPolicy.cs`.

## Cambios al contrato

- El alta comparte `FormQuestionHttpInput` con el borrador. Los filtros de respuestas se comparten entre búsquedas, facetas, navegación, Excel y tablero. La tabla de la spec enumera el alcance común, incluido `notShown` como operador de presencia.
- En las definiciones, `questions` admite 40 preguntas y el bloque (41 entradas). El bloque queda fuera del conteo, y sus preguntas cuentan según la decisión 13 de la spec.
- Los listados `sample-members` y `sample-contacts` admiten el parámetro opcional `ids` para recuperar las etiquetas de valores seleccionados en una condición. Conservan los permisos del origen.
- El Flow `r10` y los formatos existentes siguen legibles. K1 declara las ampliaciones sin habilitar la escritura E19. B3–B10 implementan y exportan ejemplos reales.
- B4 compila y verifica el Flow `r11`. B6 habilita su publicación junto con la captura para que las respuestas de un Flow publicado se puedan conservar completas.

## Para decidir

Nada. Lo de Foto o Documento en «Mostrar si» por WhatsApp quedó en la decisión 315 de la hoja de ruta, confirmada el 2026-12-08 (KAN-465).
