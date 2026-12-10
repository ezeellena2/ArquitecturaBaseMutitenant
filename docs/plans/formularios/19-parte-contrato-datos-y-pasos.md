# E19 · Condiciones, cálculos y líneas: contrato, datos y pasos (spec, parte)

**Estado:** cerrado · código listo el 2026-12-10 · parte de la [spec de la E19](19-condiciones-calculos-y-lineas.md), que dice qué leer y cómo se cierra.

## Contrato

**Sin rutas nuevas.** Se amplían los contratos existentes en `FormsContractContributor.Forms.cs`, con ejemplos exportados de una corrida real en `docs/contracts/examples/forms.json` al completar B10.

| Ruta | Qué suma |
| --- | --- |
| `POST /api/organization/forms`, `GET /{id}`, `PUT /{id}/draft` y la respuesta de `POST /{id}/copies` | tipos `Calculation` y `Rows`. `questions[]` suma `visibleIf?[]`, con `{fieldId, operator, values[]}`, `calculation?`, con `{tokens[], currency?, decimals}`, y `rows?`, con `{minRows, maxRows}`. Las preguntas del bloque llevan `rowsOf`, el `fieldId` del bloque, y una de catálogo lleva `recipientFilters[]` (168). Los campos nuevos se omiten cuando no aplican para preservar lo sellado y sus huellas |
| `POST /{id}/publication-checks` | suma los errores de abajo y `componentCount`; `changes[]` suma `kind` `movedToBlock`, que es «Pasan al bloque»; `warnings[]` suma `RowsOverLimit`, con `limit` y `max`, y los avisos de la E16 en las preguntas de catálogo del bloque |
| `POST /{id}/publications` y consulta de su resultado | publicar mantiene su validación y el seguimiento de la publicación muestra el rechazo de Meta, también si no se puede ubicar en una pregunta |
| `GET /{id}/records/columns` | tipos nuevos, y `currency?`. La columna del bloque suma `questions[]`, las columnas de sus preguntas, que no tienen columna propia |
| `POST …/records/search` y el detalle | los valores de abajo. `sort` admite `field:<id>` de un cálculo, no del bloque ni de sus preguntas (264) |
| `GET …/records/{recordId}` | la forma de la versión (266): `questions[]` suma los tipos nuevos, `calculation?`, que la (i) del cálculo dice con los nombres de sus datos, y `rowsOf?`; una pregunta oculta llega `{kind: "hidden"}` y no se dibuja |
| `POST …/records/search`, `facets`, `facet-options`, `{recordId}/navigation`, `export` y `dashboard` | los filtros compartidos suman `notShown`. Las preguntas del bloque filtran por algún ítem mediante `EXISTS`, manteniendo una fila por respuesta en los listados y conteos. Varias condiciones del mismo bloque se cumplen en el mismo ítem. Los operadores `answered`, `unanswered`, `notAsked` y `notShown` miran la respuesta entera |
| `POST …/records/export` | `rowsPer`, `item` (por defecto) o `record`: una sola hoja, con una fila por ítem o por respuesta (227); una celda «No se mostró». Las filas se cuentan antes de escribir, y más de 100.000 es `Forms.RecordExport.TooManyRows`: las copias atienden a todas las organizaciones, y allá un millón de filas tardó 84 s y 2,8 GB, y cien mil, 11 s y 0,4 GB |
| `POST …/records/dashboard` | `numbers[]` suma los cálculos y `currency?` |
| `GET …/conversations/{id}/forms` | `optionCounts` y `offerProblems` cuentan también las preguntas de catálogo del bloque, con sus filtros por destinatario |

**Un dato de la fórmula** es `{kind: "number", value}`, `{kind: "question", fieldId}`, `{kind: "catalogField", fieldId, catalogFieldId}` o `{kind: "rowSum", fieldId}`, con el `fieldId` de una pregunta numérica del bloque, también un cálculo. Las otras piezas son `{kind: "op", op}`, `{kind: "open"}` y `{kind: "close"}`. **El alcance** (233): un cálculo del bloque, con `rowsOf`, usa números fijos y preguntas y campos del catálogo de su ítem, sin `rowSum`, y se calcula en cada ítem; uno de afuera usa una pregunta del bloque solo dentro de un `rowSum`.

`catalogFieldId` es la identidad del campo, la misma del contrato de la E13: la clave queda adentro. **Lo que usa un campo o un catálogo cuenta:** `Forms.Catalog.FieldInUse` y «Lo usan» suman las fórmulas y las preguntas de catálogo del bloque, así quitar un campo no deja los totales en «Sin respuesta» sin avisar.

**Valores nuevos,** en el mapa de la E15:
- `{kind: "hidden"}`: no se mostró;
- `{kind: "money", amount, currency}`, para un cálculo con moneda, con el monto como en `Money`;
- `{kind: "rows", count, rows?[{position, values}]}`: la planilla muestra `count` («3 ítems», 206), y `rows` va solo en el detalle, con todos los ítems y todas las preguntas del bloque de su versión, en orden y `null` en las vacías, también en un ítem vacío.

**Puertos** (`A/Models/StructuredData/StructuredFormModels.cs` y `StructuredRecordModels.cs`): `StructuredFormVersion.Questions` suma `VisibleIf`, `Calculation` y `Rows`. `StructuredRecordCapture` suma `Rows[BlockFieldId, Items]`: un arreglo por ítem, en orden, con sus `[FieldId, Text?|Number?|Date?|Bool?|Choice?]` y la opción como en la E14; un ítem vacío es `[]`. **Una pregunta de catálogo del bloque tiene su oferta,** con sus filtros por destinatario (168) y el mismo tope que una suelta, y todos los ítems usan la misma lista. `StructuredRecordCard` suma los ítems y los cálculos. `IStructuredFormChannel.Check` valida el perfil nuevo: `routing_model`, el mínimo y el máximo contra el tope de 10, los 64 KiB y cada condición.

**Cómo se arma el Flow** (validado con Meta el 9 y 11/11: traspaso 12 §4 y `docs/features/whatsapp.md`; regla, no código para copiar, 18):
- **Una comparación por `If`:** Meta rechaza `&&` y `||`, aun con paréntesis. Sí/no y elegir una usan `==` (en catálogo, contra el id local de `data`, y `-` si no se ofreció); fecha, `==`; `answered`, `!= ''`, y `unanswered`, `== ''` (solo en tipos escalares: `PhotoPicker` y `DocumentPicker` devuelven arreglo y frenan con `ConditionNotSupported`, `file`, 315). Entre pantallas se lee `${screen.<pantalla>.form.<campo>}`.
- **Varios valores** en opciones propias leen `<clave>_shown`, fijada con `update_data` (`true` en las opciones que muestran), iniciada en `false` y pasada en cada `navigate`. Un catálogo llega con el mensaje y no puede fijarla.
- **«y» son `If` anidados** sin `else` (hasta tres en toda la cadena de dependencias, así una dependiente se oculta en cadena).
- **Un control va en un solo `If`,** nunca en dos ramas; un título entra al `If` solo si todas sus preguntas comparten condición.
- **Ninguna pantalla que manda navega en otra rama:** cuando la rama siguiente sería enviar (el «No» o el último ítem de un bloque al final, o saltear una pregunta de archivo al final), navega a la **pantalla de cierre** (204) con el nombre del formulario, el texto final y el botón que envía todo lo visitado. Ninguna pantalla de ítem manda.
- **Lo que dijo Meta se lee:** un `validation_errors` sin pregunta es `WhatsApp.Flow.ValidationUnlocated` (sin «Ir a la pregunta»), verificado con `GET /{flow-id}?fields=status,json_version,validation_errors` y `GET /{flow-id}/assets`.

**Errores**, en `FormDraftErrors.cs` y `FormRecordErrors.cs` [E14] y `FormRecordExportErrors.cs` [E15], con sus textos en `FormsTexts.resx` y `.en.resx`; los `WhatsApp.Flow.*`, en `D/WhatsApp/WhatsAppErrors.cs` y `WhatsAppTexts.resx`:

| Código | Tipo | Cuándo |
| --- | --- | --- |
| `Forms.Draft.ConditionInvalid` | Validation (`questions[i].visibleIf[j]`) | más de 10, una pregunta que no está antes o no sirve, un operador o valor fuera de la gramática, o una opción de catálogo que no existe |
| `Forms.Draft.FormulaInvalid` | Validation (`questions[i].calculation`) | vacía, mal armada, un dato que no es numérico o no está antes, uno fuera de su alcance, montos de dos monedas, o una moneda fuera de los datos de referencia |
| `Forms.Draft.RowsInvalid` | Validation (`questions[i].rows`) | un mínimo o un máximo fuera de rango, un segundo bloque, un tipo que no entra o un catálogo que no se puede usar |
| `Forms.Draft.RowsEmpty` | Validation (`questions[i]`) | publicar un bloque sin preguntas |
| `WhatsApp.Flow.ConditionNotSupported` | Validation (`questions[i].visibleIf[j]`), con `reason`, que elige el texto | el canal no la puede mostrar: un número (`number`), una fecha con `gte` o `lte` (`date`), elegir varias (`multiple`), varios valores de una pregunta de catálogo (`catalogValues`), más de tres `If` en cadena (`chain`), `unanswered` sobre una pregunta que también tiene condición (`unansweredConditional`: oculta cuenta como sin responder, y eso pediría un «o»), o una condición sobre una foto o un documento (315) o una pantalla de archivo que acá no se puede saltear (`file`) |
| `WhatsApp.Flow.RowsMinimumOverLimit` | Validation (`questions[i].rows`) | un mínimo de más de 10, con `limit` y `minimum` (178) |
| `Forms.Record.RowsInvalid` | Validation | menos ítems que el mínimo, más que el máximo o que el tope de WhatsApp, o un ítem sin una obligatoria |
| `WhatsApp.Flow.ValidationUnlocated` | Failure (en `channel`, como `ValidationFailed` de la E14) | Meta rechazó el Flow con errores que no caen en ninguna pregunta |
| `Forms.RecordExport.TooManyRows` | Conflict, como `TooMany` de la E15 | el Excel tendría más de 100.000 filas |

**Referencias al crear preguntas y opciones en el mismo pedido.** El alta y el guardado de borrador admiten `clientFieldId?: uuid` cuando `fieldId` es nulo u omitido, y `clientChoiceId?: uuid` para una opción propia nueva cuando `choiceId` es nulo u omitido. Los UUID temporales pueden aparecer en los campos UUID de las condiciones, los tokens de cálculo y `rowsOf` según el tipo de referencia. Cada alias vive en ese pedido, y el de opción solo se resuelve dentro de su pregunta. El servidor asigna los IDs definitivos, resuelve los alias antes de validar la lógica y guarda y devuelve solo identidades definitivas. Las identidades existentes mantienen sus reglas y las huellas selladas se preservan.

**Una opción que se borra mientras una condición la nombra** (como allá): `Forms.Catalog.ItemInUse` suma a `uses: forms` las condiciones del borrador y de la versión activa y protege las opciones selladas en los ítems. Guardar un catálogo con opciones por borrar toma antes el bloqueo de las definiciones de la organización, en el orden de la E16. Las referencias de fórmulas y catálogos del bloque se integran a las proyecciones de KAN-473 para conservar los conteos y el detalle de los usos.

**Lo que llega del bloque:** cada pregunta de un ítem llega como `field_<N>_r<n>` y «¿Agregás otro ítem?» como `field_<bloque>_r<n>` (con mínimo 0, `_r0` es «¿Agregás un ítem?»); de lo no visitado no llega clave y lo posterior a un «No» se ignora. `TooManyComponents` y `ResponseTooLarge` cuentan cada pantalla de ítem; un valor en una oculta se descarta al capturar, y un `_r` ilegible es `Forms.Record.InvalidResponse` (sin consumir número).

## Datos

Una migración aditiva, `<fecha>_FormLogic.cs`, prepara los datos antes del primer despliegue (123). Según la [ADR 0060](../../decisions/0060-dos-versiones-conviven.md), B5 anota en la migración y su control por qué se pueden agregar y escribir `Calculation` y `Rows` en el mismo corte, y qué pasa al volver a la imagen anterior. Esa imagen no puede leer los tipos nuevos una vez escritos. El `Down` rechaza datos E19 en vez de borrarlos. La definición de una pregunta se guarda en el jsonb.

| Tabla | Columna | Tipo | Regla |
| --- | --- | --- | --- |
| `FormRecords` | `HiddenFieldIds` | uuid[], vacío por defecto | las preguntas que no se mostraron |
| `FormRecordValues` | `Currency` | texto 3? | en un cálculo con moneda; CHECK que lo ata a `NumberValue`. Se valida con `ValidCurrency()`, sin FK |
| `FormRecordValues` | `NumberValue`, en la fila del bloque | — | la cantidad de ítems, de 1 a 100, con `Type` `Rows`; sin ítems no hay fila, y es «Sin respuesta», como una opcional |
| `FormCatalogFieldReferences` | `ByCalculation` | booleano, falso por defecto | marca un campo usado por una fórmula del borrador o de la versión sellada para computar «Lo usan» y protegerlo sin escanear definiciones |

**FormRecordRowValues** (`ITenantOwned`, esquema `tenant`, con RLS, sin auditoría: es parte de la respuesta)

| Columna | Tipo | Regla |
| --- | --- | --- |
| `TenantId`, `RecordId`, `BlockFieldId`, `RowPosition`, `FieldId` | uuid y smallint | PK; FK compuesta a `FormRecords`. `RowPosition` va de 0 a la cantidad del bloque menos uno; un ítem vacío no tiene filas |
| `Type` | texto | el tipo de la pregunta |
| `TextValue`, `NumberValue`, `DateValue`, `BoolValue` | los de `FormRecordValues` | CHECK: exactamente un valor |
| `Currency` | texto 3? | el de un cálculo del ítem con moneda, como en `FormRecordValues` |
| `ChoiceId`, `ChoiceLabel`, `CatalogId`, `ChoiceCode`, `ChoiceDetail`, `ChoiceValue`, `ChoiceFields` | los de `FormRecordValues` | sellados, como en una pregunta suelta |

Una tabla aparte, porque una columna más cambiaría la clave de `FormRecordValues`, que la E15 lee por `FieldId` y `Position`. La clave lleva `RowPosition`: la misma opción puede elegirse en dos ítems.

## Pasos

Abreviaturas: `D/`, `A/`, `I/` y `P/` son las capas del back; `F/`, el front, y `[E14]` a `[E18]`, un archivo que deja esa etapa.

**Back:**

| # | Qué hace | Archivos | Copia de | Test |
| --- | --- | --- | --- | --- |
| B1 | Evaluar condiciones en memoria, con la regla de la E15 | `D/Forms/FormConditionEvaluator.cs`, junto a `FormRecordCondition.cs` [E15] | `FormRecordFiltersPolicy.cs` [E15] | cada operador; en cadena, y `unanswered` sobre una oculta se cumple; la tabla de verdad igual que en SQL |
| B2 | Calcular una fórmula | `D/Forms/FormFormula.cs` y `FormFormulaEvaluator.cs` | — | precedencia y paréntesis; división por cero; dato que falta; desborde; al par, 2,205 da 2,20; los decimales de la moneda; el cálculo de cada ítem y su suma afuera |
| B3 | Las preguntas en el borrador | suma a `FormQuestionType.cs`, `FormDraft.cs`, `FormDraftEditor.cs` (8/8 deps), `FormPublicationPolicy.cs` (8/8 deps), `FormVersionCreator.cs` y `FieldInUse` [E14]; `A/Modules/Forms/Services/FormLogicPolicy.cs` (con `ICurrencyCatalog`) | `FormRecipientFilterPolicy.cs` [E16] | cada motivo de error; Foto y Documento admiten `answered`/`unanswered` (315); referencia rota al quitar, mover y cambiar tipo; guardar incompleto; campo usado en fórmula; catálogo del bloque en «Lo usan» y filtros por destinatario; pasar al bloque y sacar con otra identidad; alcance del cálculo del bloque; opción borrada mientras se guarda, con dos actores; alta y edición con condición, opción, cálculo y bloque nuevos en una guarda, IDs definitivos en respuesta y base; rechaza alias vacíos, repetidos o ambiguos, desconocidos, de otra pregunta o combinados con un ID existente |
| B4 | Publicar y el Flow con `If`, una pantalla por ítem y `routing_model` (`r11`) | suma a `WhatsAppFlowBinding.cs` (`WhatsAppFlowLimits`), `WhatsAppFlowBuilder.cs`, `WhatsAppStructuredFormChannel.cs`, `FormOfferBuilder.cs` y `FormPublicationService.cs` (8/8 deps) [E14] | esos mismos | cada `reason` de `ConditionNotSupported` (`date` con `gte`/`lte`, `file` sobre Foto/Documento 315 y archivo no salteable); 50 componentes; 16 y 64 KiB; título oculto; lo sellado no se recompila; «¿Agregás otro ítem?» desde el mínimo; dos ramas por `If` en `routing_model`, sin `&&` ni `\|\|` y hasta 3 anidados; marca `_shown`; pantalla de cierre sin pantalla que mande y navegue; aviso del máximo y freno del mínimo > 10; bloque vacío; «Pasan al bloque»; oferta y avisos del bloque; error de Meta sin pregunta |
| B5 | Tabla, columnas y migración | `D/Forms/FormRecordRowValue.cs`; `I/…/Configurations/FormRecordRowValueConfiguration.cs`; `FormRecordConfiguration.cs` (`HiddenFieldIds`) y `FormRecordValueConfiguration.cs` (`Currency`) [E14]; migración; `FormsPersonalDataPurgeTests.cs` (`Kept`) | `FormRecordValueConfiguration.cs` [E14] | aislamiento y migración ida y vuelta; `FormsPersonalDataPurgeTests`; la cantidad en la fila del bloque |
| B6 | La captura: visibilidad, descarte, ítems, sellado y cálculo, en ese orden | `A/Modules/Forms/Services/FormRecordLogicPolicy.cs`; suma a `FormRecordService.cs`, `FormRecordValuesBuilder.cs`, `FormRecordWriter.cs` (8/8 deps) [E14] y `WhatsAppFlowReplyVerifier.cs` | esos mismos | valor en oculta descartado; obligatoria oculta; cantidad contra mínimo, máximo y tope; ítem vacío cuenta y se guarda; catálogo en ítem; claves `_r<n>`, sin lo no visitado ni lo posterior al «No»; ítem ilegible queda «no se pudo guardar», nunca «no reconocida»; dos capturas iguales |
| B7 | Lo que se lee: planilla, conteos, detalle y navegación | suma a `FormRecordColumnsBuilder.cs`, `FormRecordRowBuilder.cs`, `FormRecordDetailBuilder.cs`, `FormRecordFiltersPolicy.cs`, `FormRecordQueryFilters.cs`, `FormRecordReader{,.Detail,.Dashboard,.Export,.Facets}.cs` (`ListRowValuesByRecordIdsAsync`) [E15] | esos mismos | `notShown` y `unanswered`; un cálculo se filtra y ordena, y el bloque no (264); la forma de la versión con el cálculo (266); algún ítem con `EXISTS` y varias del bloque en el mismo ítem, también en conteos; búsqueda en ítems; sin consultas por fila |
| B8 | Excel y tablero | suma a `FormRecordExportService.cs`, `FormRecordSheetBuilder.cs`, `FormRecordSpreadsheet.cs` y `FormDashboardBuilder.cs` [E15] (descarga por `StoredFileResults` [E18]) | esos mismos | una fila por ítem, con datos repetidos; «Ítem» vacío sin ítems y «—» sin el bloque; «Una por respuesta»; 100.000 y 100.001 filas sin escribir; monto con su moneda en encabezado; total en su moneda |
| B9 | La tarjeta del chat y «Mensajes» | suma a `FormRecordSource.cs`, `FormRecordCardBuilder.cs` y `WhatsAppFormCardBuilder.cs` [E14] | esos mismos | un ítem por línea y el total; sin `formrecords.read`, solo el número |
| B10 | Contratos y ejemplos | suma a los contratos de la E14 y la E15, `FormsContractContributor.Forms.cs`, `A/Models/StructuredData/StructuredFormModels.cs` y `StructuredRecordModels.cs` | esos mismos [E14] | ejemplos reales grabados en `docs/contracts/examples/forms.json`, incluida la columna del bloque, vaciando `NotReachableYet`; copiar conserva todo |

**Front:**

| # | Qué hace | Archivos | Copia de | Test |
| --- | --- | --- | --- | --- |
| F1 | Tipos y llamadas | suma a `F/src/modules/forms/api/forms.ts` [E14] y `records.ts` [E15], y a `F/src/modules/whatsapp/chats/api/chats.ts` [E14] | la API de la E18 | zod estricto con los ejemplos, también el bloque; un pedido con alias de pregunta y opción nuevas, y el siguiente con referencias definitivas tras conciliar el guardado |
| F2 | «Mostrar si» | `components/logic/ConditionsEditor.tsx`, `lib/conditions.ts` | su tablero | pregunta, condición y valor en la pieza (262); solo anteriores que sirven (Foto y Documento con `answered`/`unanswered`, 315); referencia rota; hasta 10; aviso de WhatsApp por cada `reason`, también fecha y `file` (235 y 315) |
| F3 | La pregunta «Cálculo» | `components/logic/CalculationEditor.tsx`, `lib/formula.ts`, `lib/decimal.ts` (con `parseDecimalText` de `src/shared/format/parsers.ts`) | su tablero | armar con piezas; dato, suma y moneda en la pieza, sin diálogo (262); en el bloque, solo lo de su ítem; «1.500» ambiguo, también en una condición (207); el teléfono no la muestra; moneda de los datos de referencia |
| F4 | El bloque | `components/logic/RowsBlockEditor.tsx`; suma «Agregar bloque» a la banda, «Se carga varias veces» a `QuestionEditor.tsx` y la pantalla de un ítem a `FormPreviewPhone.tsx` [E14] | su tablero | «Agregar bloque» lo abre y se apaga con uno; «Tipo de respuesta» no lo ofrece; lo que no entra, apagado con su tooltip; marcar y desmarcar; mínimo y máximo; quitar pide confirmar; catálogo con filtros; textos con «ítem»; axe |
| F5 | Publicar | suma a `PublishDialog.tsx` [E14 y E16] | su tablero | cada problema, con el texto de su `reason`, e «Ir a la pregunta»; «Pasan al bloque»; el máximo y el mínimo |
| F6 | Planilla, respuesta, filtros, tablero y tarjeta | `components/records/RecordRowsTable.tsx` y `RecordRowsCards.tsx`, nuevos y de solo lectura; suma a `FormRecordsPage.tsx`, `lib/recordFilters.ts`, `lib/recordFilterChips.ts`, `RecordFiltersMenu.tsx`, `RecordFacetControl.tsx`, `RecordsFilterBar.tsx`, `lib/recordForm.ts`, `RecordForm.tsx`, `RecordValues.tsx`, `FormDashboard.tsx` y `lib/values.ts` [E15], y a `F/src/modules/whatsapp/chats/components/FormMessageCard.tsx` [E14] | su tablero | «No se mostró», «Sin respuesta» y «—»; «3 ítems» y «1 ítem»; el cálculo se filtra y ordena y el bloque no (264); «En algún ítem de…» y su chip; operadores sin `values`; en la respuesta, sin lo oculto, cálculo en gris con fórmula en la (i) y bloque en tabla o recuadros (266); monto con su moneda |
| F7 | Exportar | suma «Filas» a `ExportDialog.tsx` [E15] (reusando chips de `lib/recordFilterChips.ts`) | su tablero | las dos opciones de «Filas», en la pieza (262); el chip «(en algún ítem de Productos)»; `TooManyRows` con su texto |

**Al cerrar:** `docs/features/formularios.md` suma la sección.

## Los textos del bloque

Todo texto que ve el usuario dice «ítem» («item» en inglés) donde allá decía «renglón» (177). «Ítem» lleva tilde y mayúscula solo al empezar, y va con «otro» y «un». «Renglón» queda donde es una línea. Son los de esta etapa:

| Dónde | Dice | En inglés |
| --- | --- | --- |
| El botón, y apagado | «Agregar bloque» · «Ya hay un bloque.» | «Add block» · «There is already a block.» |
| El nombre con que arranca | «Bloque» | «Block» |
| La lista del editor (263) | Tipo «Bloque»; el rango va solo en «Mínimo» y «Máximo», dentro de su ✎ (287) | «Block» |
| El recuadro, y sobre «Mínimo» y «Máximo» | «Preguntas de cada ítem» · «Ítems» | «Questions for each item» · «Items» |
| La (i) del máximo | «En WhatsApp se cargan hasta 10 ítems.» | «WhatsApp loads up to 10 items.» |
| La casilla y su (i) | «Se carga varias veces» · «Se carga una vez por ítem.» | «Loaded several times» · «Loaded once per item.» |
| El tooltip de Foto y Documento, apagadas en el bloque | «No se carga varias veces.» | «Not loaded several times.» |
| El tooltip de Elegir varias y de «Permitir elegir varias», apagadas en el bloque | «En un bloque se elige una sola opción.» | «A block picks a single option.» |
| Un rango que no sirve | «Elegí un mínimo entre 0 y el máximo, y un máximo entre 1 y 100.» | «Choose a minimum between 0 and the maximum, and a maximum between 1 and 100.» |
| Quitar el bloque | «¿Quitar el bloque?», «Se quitan el bloque «Productos» y sus 2 preguntas.» y «Quitar el bloque» | «Remove the block?», «The block «Productos» and its 2 questions are removed.» and «Remove the block» |
| La fórmula | «La suma de una pregunta del bloque» | «The sum of a block question» |
| «Qué se publica» | «Pasan al bloque» | «Move into the block» |
| Publicar, sin preguntas | «Agregá al menos una pregunta al bloque.» | «Add at least one question to the block.» |
| Publicar, el máximo y el mínimo | «En WhatsApp se cargan hasta 10 ítems; el máximo es 20.» · «…; el mínimo es 15.» | «WhatsApp loads up to 10 items; the maximum is 20.» · «…; the minimum is 15.» |
| WhatsApp: el título de cada pantalla | «Productos · ítem 2» | «Productos · item 2» |
| WhatsApp: la pregunta de cada ítem, y con mínimo 0 | «¿Agregás otro ítem?» · «¿Agregás un ítem?» | «Add another item?» · «Add an item?» |
| WhatsApp: la pantalla de cierre, con el nombre del formulario de título (204) | «Tocá «{botón final}» para mandar el formulario.» | «Tap “{final button}” to send the form.» |
| «Filtros» | «En algún ítem de Productos» | «In any item of Productos» |
| La respuesta: la banda del recuadro de un ítem, en la vista rápida y el teléfono (266) | «Ítem 2» | «Item 2» |
| El Excel y su diálogo (227) | la columna «Ítem»; «Filas», «Una por ítem de Productos» y «Una por respuesta»; el chip «Estado: Dañado (en algún ítem de Productos)»; el tope (`TooManyRows`), «El Excel tendría más de 100.000 filas, una por ítem. Acotá los filtros o sacá el bloque de las columnas.» | «Item»; «Rows», «One per item of Productos» and «One per response»; «Estado: Dañado (in any item of Productos)»; «The Excel file would have more than 100,000 rows, one per item. Narrow the filters or remove the block from the columns.» |
| Publicar, un error de Meta sin pregunta (`ValidationUnlocated`) | «WhatsApp no aceptó cómo la app armó el formulario. No es un problema de tus preguntas: si vuelve a pasar, avisá a soporte.» | «WhatsApp didn't accept how the app built the form. It isn't a problem with your questions: if it happens again, contact support.» |
| El aviso de «Mostrar si» (235 y 315) y su fila en «Problemas», que suma «: «{condición}»», según el `reason` de `ConditionNotSupported` | `number`, «WhatsApp no muestra una condición con números.»; `date`, «WhatsApp no muestra una fecha anterior o posterior a otra.»; `multiple`, «WhatsApp no muestra una condición sobre «Elegir varias».»; `catalogValues`, «WhatsApp admite una sola opción de un catálogo en una condición.»; `chain`, «WhatsApp muestra hasta tres condiciones en cadena, y esta es la cuarta.»; `unansweredConditional`, «WhatsApp no muestra «sin respuesta» sobre una pregunta que también tiene condición.»; `file`, «WhatsApp no muestra una condición sobre una foto o un documento, o no puede ocultarla acá.» | «WhatsApp doesn't show a condition with numbers.»; «WhatsApp doesn't show a date before or after another one.»; «WhatsApp doesn't show a condition on “Choose several”.»; «WhatsApp allows a single catalog option in a condition.»; «WhatsApp shows up to three conditions in a chain, and this is the fourth.»; «WhatsApp doesn't show “no answer” on a question that also has a condition.»; «WhatsApp doesn't show a condition on a photo or document, or can't hide it here.» |

El rango no se resume en una frase como «De 1 a 10 ítems»: el ✎ del bloque muestra solo «Mínimo» y «Máximo» (287). El nombre del bloque es contenido, y va como se escribió (35). «¿Agregás otro ítem?» usa 19 de los 30 caracteres que Meta admite en un sí o no.

## Lo que puede salir mal (no repetir)

Cada punto lleva su test:
1. **Confiar en lo que llega:** un cliente puede mandar el valor de una oculta o saltear una obligatoria.
2. **Una regla en memoria y otra en SQL:** `unanswered` da lo mismo en las dos.
3. **Un cálculo que rompe la captura:** ninguna fórmula frena una respuesta.
4. **`double` intermedio:** todo en `decimal`, y `Math.Round` siempre con modo explícito.
5. **Un cálculo que cambia solo:** se guarda el resultado, no se recalcula al leer.
6. **Varios ítems en varias respuestas:** lo resuelve el bloque (146).
7. **Sin `routing_model`, «No» cortaba el Flow:** el test fija las dos ramas de cada `If`.
8. **Captura sin bloque:** nace con el bloque; lo ilegible queda «no se pudo guardar», no «no reconocida».
9. **Planilla que rechaza el bloque:** la columna sale con su ejemplo exportado y el esquema zod del front a la vez.
10. **Mínimo que WhatsApp no cumple:** con más de 10, publicar frena (178) y la captura valida siempre el mínimo.
11. **Dar por aceptado lo que Meta no aceptó:** allá el bloque al final falló con `INVALID_PROPERTY_VALUE` («Expected 'complete'»); la verificación lee `GET /{flow-id}?fields=status,json_version,validation_errors` y `GET /{flow-id}/assets`, y ninguna pantalla que manda navega.
12. **`&&` o `||` en una condición, o más de tres `If` anidados:** Meta los rechaza; el test comprueba que ningún Flow compilado los tenga.
13. **Contar el bloque entre las 40 preguntas:** no cuenta el bloque; sí sus preguntas.
14. **Opción borrada mientras una condición la nombra:** guardar lo valida y borrar toma antes el lock de las definiciones (test con dos actores).
15. **Excel sin tope de filas:** se cuentan las filas antes de escribir (100.000 vs 100.001).
