# Documentos · lectura genérica con IA (spec)

**Estado:** pendiente · spec aprobada por el dueño el 19/12/2026, falta programarla. Reemplaza la lectura de planillas por títulos ([KAN-774](https://ezequielellena0003.atlassian.net/browse/KAN-774), [KAN-775](https://ezequielellena0003.atlassian.net/browse/KAN-775) y la lógica de totales de [KAN-773](https://ezequielellena0003.atlassian.net/browse/KAN-773)). [KAN-758](https://ezequielellena0003.atlassian.net/browse/KAN-758) sigue aparte. Enmienda el [ADR 0056](../../../decisions/0056-lectura-de-documentos-con-ia.md#enmiendas).

## Qué leer ✓

1. **Lo anterior:** la E25 en la [hoja de ruta de Formularios](../hoja-de-ruta.md) y la [ficha de Documentos](../../../features/formularios-documentos.md).
2. **Decisiones:** [0056](../../../decisions/0056-lectura-de-documentos-con-ia.md) (la IA propone, Forms valida y escribe; ningún tipo de documento en el código), [0057](../../../decisions/0057-la-ia-propone-y-una-persona-crea.md), [0064](../../../decisions/0064-reglas-de-toda-la-ia.md) (cupos y presupuesto), [0060](../../../decisions/0060-dos-versiones-conviven.md), [0083](../../../decisions/0083-transporte-rabbitmq.md).
3. **Fichas:** [textos-libres](../../../rules/textos-libres.md) (lo leído no se ejecuta), [numeros-y-moneda](../../../rules/numeros-y-moneda.md) (comparar montos), [archivos](../../../rules/archivos.md), [trabajos-de-fondo](../../../rules/trabajos-de-fondo.md), [idempotencia](../../../rules/idempotencia.md), [datos-personales](../../../rules/datos-personales.md), [en pantalla](../../../despliegue/en-pantalla.md) (límites configurables), [migracion](../../../guides/migracion.md).
4. **Código para copiar:**
   - preparación del libro: `Infrastructure/Spreadsheets/TabularSpreadsheet.cs` y `SpreadsheetScanner.ScanXlsx`;
   - pedido al proveedor: `Application/Modules/Assistant/Services/AssistantDocumentPromptBuilder.cs` y `AssistantDocumentReader.cs`;
   - validación: `Application/Modules/Forms/Services/FormDocumentValuePolicy.cs`;
   - escritura de filas: `FormDocumentReadingWriter.SaveSpreadsheetAsync`;
   - límites: `Domain/Forms/FormDocumentLimits.cs` y `FormSettingsService`.
5. **Reutilizable del 774 descartado:** `.local/kan-774-descartado/` trae la clave hoja y fila (`FormDocument.SpreadsheetRowKey` y `SpreadsheetCoordinates`), las coordenadas opcionales en `FormDocumentRowResponse`, el origen «Hoja 1 · Fila 2» del front (`documentOrigin.ts`) y los casos de prueba (dos hojas, columnas invertidas, primera vacía, saltos, reintento, archivo previo, PDF sin coordenadas). Se copian por pieza, no se aplica el parche.

## Qué se construye

**Regla general.** La IA lee el documento entero y propone. El código no reconoce casos: no busca totales, no elige hojas, no adivina estructuras. Solo prepara el archivo sin ejecutarlo, comprueba que cada valor propuesto exista en el original, aplica las validaciones fijas de la 0056 y guarda. Una persona confirma, salvo la autocarga vigente.

**Planillas (Excel y CSV).**
- El servidor convierte el libro en un texto estructurado: nombre y número de cada hoja, cada fila no vacía con su número físico, cada celda con su referencia (`B7`), el valor guardado por Excel y, si tiene, el texto de la fórmula. Se marcan las tablas de Excel y su fila de totales, las celdas combinadas y las hojas sin datos. Los gráficos e imágenes se nombran, no se leen.
- La IA recibe ese texto y las preguntas candidatas, y devuelve:
  - el formulario elegido;
  - las operaciones, cada una con hoja, fila y los valores por campo, citando la celda de origen;
  - las filas que descarta, con un motivo (total, subtotal, nota, encabezado repetido, vacía).
- Las filas que la IA descarta como total o subtotal se muestran en el detalle como «Omitidas por la IA», para que la persona las vea.

**Libros grandes.** Si el texto no entra en un solo pedido, se divide por hoja y por bloques de filas. Cada pedido lleva los encabezados y la estructura de su hoja. El formulario se elige una sola vez, con el primer bloque. Si un bloque contradice el formulario elegido, el documento queda «Para revisar». Cada bloque es un resultado recuperable con su propia operación, como hoy `SheetOperationId`.

**Verificación contra el original (genérica).** Por cada valor propuesto, el servidor lee la celda citada y la compara según el tipo del campo:
- número o monto: igualdad exacta del decimal guardado, sin redondear;
- fecha: misma fecha civil;
- texto, opción o email: igual tras normalizar espacios y mayúsculas.
Si no coincide, o si el valor no cita una celda (por ejemplo, lo calculó la IA), el campo queda «Para revisar». Nunca se corrige solo.

**PDF, Word y foto.** Siguen como hoy: ya van enteros a la IA. Esta spec solo cambia las planillas, además de los límites comunes.

**Límites, configurables y en pantalla.**
- **Con la clave de Plataforma:** «Hojas por archivo» (10 por defecto) y «Filas por hoja» (1000 por defecto). Plataforma fija el máximo y la organización elige dentro del rango, como `FormDocumentLimits`.
- **Con clave propia** (`AssistantMode.OwnKey`): la organización puede dejarlos sin tope.
- Siguen los topes técnicos que protegen al servidor: tamaño de archivo, descompresión, adjunto de 10 MB al proveedor y la ventana del modelo, que se cubre dividiendo en bloques.
- **Si el archivo supera los límites:** no se lee. Se avisa a quien lo mandó y en la bandeja, con los números: «El archivo tiene 14 hojas y se leen hasta 10». Nunca se lee una parte en silencio.
- Las 50 filas fijas del código desaparecen. El máximo de operaciones por archivo sale de hojas × filas. La autocarga sigue con «Cargas por planilla».

**Cupos y costo.** Un archivo cuenta como una lectura en los cupos diarios, aunque use varios pedidos. Cada pedido se descuenta del presupuesto mensual de su fuente: módulo con la clave de Plataforma, organización con clave propia ([0051](../../../decisions/0051-precision-tecnica-de-costos-ia.md) y [0064](../../../decisions/0064-reglas-de-toda-la-ia.md), ledger `AssistantKeyFunding`). Si el presupuesto se agota a mitad de un libro, el documento queda «Sin leer» con el motivo, sin publicar lo parcial.

**Cambiar de formulario (KAN-775).** Releer con otro formulario usa el texto preparado del libro, guardado cifrado como hoy `Read`, y no las respuestas del primer formulario. No se reabre el original.

**Origen visible.** Cada operación muestra «Hoja N · Fila M» en la bandeja y en el detalle, como resolvía el 774. Un documento que no es planilla no muestra origen.

## Pantallas ✓

| Tablero | Qué muestra |
| --- | --- |
| Documentos recibidos · bandeja (existente) | Origen «Hoja N · Fila M» por operación, en escritorio y celular. |
| Documentos recibidos · detalle (existente) | Origen, celda citada por campo y «Omitidas por la IA» con su motivo. |
| Configuración de Formularios · Documentos (existente) | «Hojas por archivo» y «Filas por hoja»; con clave propia, la opción «Sin tope». |
| Plataforma · límites de Formularios (existente) | Máximos de hojas y filas para la clave de Plataforma. |

Los cuatro son tableros existentes con agregados. Pasan por la sesión de Diseño antes de programar el front.

## Contrato ✓

- **Rutas.** Sin rutas nuevas. Cambian:
  - `FormDocumentRowResponse`: agrega `sourceSheetNumber` y `sourceRowNumber`, opcionales y ausentes fuera de planillas;
  - el detalle: agrega `sourceCell` por campo y `omittedRows` (hoja, fila, motivo);
  - la configuración de Formularios (organización y Plataforma): agrega `sheetsPerFile` y `rowsPerSheet`, con `null` como «sin tope» solo si la organización usa clave propia.
  Se mantienen acceso, empresa, permiso de bandeja (`Forms.Document.InboxForbidden`), versión y 404 entre organizaciones.
- **Errores y motivos:**
  - `FormDocumentUnreadReason.TooManySheets` y `TooManyRowsPerSheet`, con `ReasonLimit`;
  - `Forms.Settings.UnlimitedRequiresOwnKey`, si una organización pide «sin tope» sin clave propia.
  `TooManyRows` queda solo para leer documentos viejos.
- **Puerto.** `IStructuredDocumentReader.ExtractWorkbookAsync(StructuredDocumentWorkbook, candidatas)` reemplaza a `MapSheetAsync`, que queda una versión para convivir y después se retira.
- **Idempotencia.** Cada bloque usa la operación derivada de documento, hoja y bloque. Repetir el mensaje no duplica operaciones: la unicidad sigue en organización, mensaje y fila.

## Datos ✓

- Sin tablas nuevas.
- **`FormSettings`:** se agregan `SheetsPerFile` y `RowsPerSheet`, enteros que admiten `null`. **Plataforma:** `MaxSheetsPerFile` y `MaxRowsPerSheet`. Migración aditiva: la versión anterior las ignora.
- **`FormDocument.SourceRow`:** pasa a ser la clave hoja y fila del 774. La primera hoja conserva los números viejos, así que los documentos previos se siguen leyendo igual.
- **Proceso por evento:** sigue en la cola `forms`, con `ReadFormDocument`. Los bloques son pasos del mismo consumidor, con su operación recuperable, no mensajes nuevos.
- **Convivencia (0060):**
  1. Primer despliegue: el nuevo lector y las columnas se agregan, pero `MapSheetAsync` sigue disponible.
  2. Segundo despliegue: se retira `MapSheetAsync` y la lógica de totales de Documentos (`IdentifyTotals`, `IsTableTotal`, `IsAmbiguousAggregate`, `IsTotalsRow`). Catálogos no los usa.

## Pasos ✓

| # | Qué hace | Archivos | Copia de | Test |
| --- | --- | --- | --- | --- |
| B1 | Límites nuevos en dominio, configuración y Plataforma, con «sin tope» solo con clave propia | `FormDocumentLimits.cs`, `FormSettingsService.cs`, migración | `LoadsPerSpreadsheet` | `FormSettingsTests` (rangos, clave propia, 0060) |
| B2 | Preparar el libro entero como texto estructurado, sin ejecutar nada, con los topes técnicos | `TabularSpreadsheet.cs` (método nuevo), `FormDocumentTextExtractor.cs` | `ReadWorkbook` y `ScanXlsx` | `TabularSpreadsheetTests` (hojas, fórmulas, combinadas, tablas, gráficos, bombas de descompresión) |
| B3 | Puerto y pedido al proveedor por bloques, con elección única del formulario | `IStructuredDocumentReader.cs`, `AssistantDocumentPromptBuilder.cs`, `AssistantDocumentReader.cs` | `ClassifyAsync` | `FormDocumentReaderTests` con un doble de IA (bloques, contradicción, presupuesto agotado) |
| B4 | Verificación de cada valor contra la celda citada | `FormDocumentValuePolicy.cs` o una pieza `*Policy` nueva | `CheckAsync` | Pruebas unitarias por tipo (monto exacto, fecha, texto, sin celda) |
| B5 | Escritura: una operación por fila con la clave hoja y fila, omitidas, autocarga sin cambios | `FormDocumentReadingWriter.cs`, `FormDocument.cs` | parche del 774 | `FormDocumentAutoLoadTests` (casos del 774, reintento sin duplicar) |
| B6 | Releer con otro formulario desde el texto preparado (775) | `FormDocumentReclassificationService.cs`, `FormDocumentService.cs` | `ExtractAsync` | `FormDocumentReclassificationTests` (A → B conserva la columna; no se mandan respuestas) |
| B7 | Respuestas, contrato y ejemplos | `FormDocumentResponses.cs`, `FormDocumentQueryService.cs`, `openapi.json` | parche del 774 | `FormDocumentHttpContractTests` |
| B8 | Segundo despliegue: retirar `MapSheetAsync`, `FormDocumentSheetBuilder` y los totales de Documentos | los archivos citados | — | `DuplicateCodeTests`, build y Catálogos verdes |
| F1 | Origen en bandeja y detalle, celda citada y omitidas | `documents/**`, `locales` | `documentOrigin.ts` del 774 | `DocumentsPage.test.tsx` y `DocumentPanel.test.tsx` |
| F2 | Límites en Configuración y Plataforma | pantallas de configuración existentes | campo de cargas por planilla | sus pruebas existentes ampliadas |
| D1 | Ficha, manual con «Para probar» y enmienda de la 0056 | `formularios-documentos.md`, `documentos.mdx` | — | `docs-site/build.test.mjs` |

## Acciones del asistente ✓

| Operación y ruta | Acceso, dueño, módulo y permiso | Acción del asistente y confirmación | Lectura interna y reporte | MCP externo | Prueba y tarea |
|---|---|---|---|---|---|
| Leer un documento recibido (cola `forms`) | Organización del canal, módulo Forms y Asistente, remitente con formularios elegibles | No es una acción: la dispara el mensaje entrante | Sí: la bandeja y su detalle, que ya existen | Excluido: documentos privados de terceros | B3, B5 |
| Cambiar los límites de hojas y filas | Organización, `forms.settings` | Se suma a la acción vigente de configuración (`FormSettingsActionSource`), con confirmación | No | Excluido: configuración interna | B1, F2 |
| Revisar y pasar al formulario | Sin cambios | Sin cambios | Sin cambios | Sin cambios | — |

## Qué verificar al arrancar ✓

| Marca | Qué hay que confirmar | Qué asume esta spec |
| --- | --- | --- |
| Ventana del modelo | Tamaño de bloque seguro para `Assistant:Documents:ProviderModelId` | Bloques por hoja y filas, medidos con el contador de tokens del proveedor |
| Clave propia | `AssistantChannelModelPolicy.ResolveDocumentAsync` expone el modo para decidir el tope | Existe `AssistantMode.OwnKey` |
| Costo | Medir con un proveedor real 1 hoja × 50 filas y 10 × 1000 antes de fijar los valores por defecto | Requiere el visto bueno del dueño |

## Decisiones tomadas

- 19/12/2026, el dueño: la IA interpreta el documento entero y no se escribe código específico por caso. Límites configurables: con la clave de Plataforma, 10 hojas y 1000 filas por hoja; con clave propia, sin tope.
- Técnicas, confirmadas por el dueño al aprobar:
  - verificar cada valor contra la celda citada;
  - si el archivo supera los límites, no leerlo y avisar;
  - un archivo cuenta como una lectura en los cupos.

## Fuera de esta etapa

KAN-758 (una fila rechazada frena la autocarga del resto). Leer gráficos o imágenes dentro del libro. Evaluar fórmulas: se usa el valor que guardó Excel. Otros proveedores además de Anthropic, que es el plan P2 de IA.

## Cómo se cierra ✓

- Pruebas dirigidas B1–B7 y F1–F2 en verde, build sin advertencias, contrato y ejemplos.
- Una evaluación con el doble de IA sobre los casos del 774 y del 773: dos hojas, columnas invertidas, total de tabla, suma manual y una operación llamada «Total».
- Una evaluación con el proveedor real, autorizada, que mide precisión y costo.
- La bandeja en el navegador, en escritorio y celular.
- B8 en el segundo despliegue.

## Requisitos previos

Spec aprobada el 19/12/2026. Antes del front, Diseño ajusta los cuatro tableros.

| Ticket | Qué cubre | Pasos |
| --- | --- | --- |
| [KAN-869](https://ezequielellena0003.atlassian.net/browse/KAN-869) | Lectura entera y verificación contra la celda | B2–B5, B7 |
| [KAN-870](https://ezequielellena0003.atlassian.net/browse/KAN-870) | Límites de hojas y filas en pantalla | B1, F2 |
| [KAN-871](https://ezequielellena0003.atlassian.net/browse/KAN-871) | Cambiar de formulario desde el libro preparado | B6 |
| [KAN-872](https://ezequielellena0003.atlassian.net/browse/KAN-872) | Origen, celda y omitidas en Documentos recibidos | F1 |
| [KAN-873](https://ezequielellena0003.atlassian.net/browse/KAN-873) | Retirar la lectura por títulos y los totales | B8 |
| [KAN-874](https://ezequielellena0003.atlassian.net/browse/KAN-874) | Medir costo y precisión con la IA real | Qué verificar al arrancar |

KAN-774 y KAN-775 se cerraron como descartados.
