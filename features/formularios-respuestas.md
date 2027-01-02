---
title: "Respuestas"
icon: "inbox"
description: "Cómo se guarda, se corrige y se exporta una respuesta."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/formularios/respuestas) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Cómo entran y se consultan las respuestas: la captura por WhatsApp y por la web, la planilla, el Excel y el tablero, las respuestas propias, los archivos adjuntos y cómo se corrige o anula una respuesta. Lo común del módulo (rutas, permisos, carpetas y tests) está en el [resumen](/features/formularios).

**Referencia visual aprobada el 17/12/2026.** [V4D](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/41b07d4a30f01ba2836f15e219e00abb8b694bbd/docs/design/estudio/V4D-Resultados/README.md) conserva los filtros privados al pasar de la planilla a Excel y al tablero. D02, D04, D05, D10 y D12 agregan filtros, página completa, cadena de origen, exportación y diseño del comprobante en celular. Comparar D06 con D07 para distinguir autoría de tarea pendiente. En D15 ver [decisión 324](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/traspasos/22/spec.md). La aprobación visual no cambia el contrato.

## Respuestas

**Cómo entra una respuesta:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Alguien responde por WhatsApp o por la app"] --> B["Se revisa con la versión que se contestó"]
  B -->|"Algo no vale"| X["Se avisa y no se guarda"]
  B -->|"Está bien"| C["Se guarda con su número"]
  B -->|"Ya había llegado"| E["Se devuelve el mismo número"]
  C --> D["Se aplican las reglas: avisos, aprobación y comprobante"]
```

- **Entrada:** por WhatsApp (`IStructuredRecordSink`, `FormRecordSink`) o por la web (`POST {id}/records`); las dos validan contra la versión sellada y numeran con la misma secuencia (`VIS-000123`).
- La captura es idempotente por `SourceKey` (`whatsapp:<sesión>`, `web:<cuenta>:<clave>`, `document:<id>`): repetir devuelve el mismo número, y otro contenido da `Forms.Record.ReplayConflict`.
- El chat, la bandeja y «Mensajes» de WhatsApp muestran una tarjeta de la respuesta por `IStructuredRecordSource` (`FormRecordSource`); sin `formrecords.read`, solo el número.
- **Planilla:** una columna por pregunta y por dato sellado, de todas las versiones publicadas. Los filtros son privados y viajan en el cuerpo ([Listados y búsqueda](/rules/paginado-y-busqueda)); la dirección compartible lleva solo orden, versiones, columnas y la respuesta abierta. Cuando se cambian dos condiciones seguidas se conservan ambas y el filtrado vuelve a la primera página. En `useFormRecordViewState` los datos privados siguen en memoria por acceso y formulario. Para las claves compartibles, `useQueryUpdate` combina las escrituras pendientes de la misma visita y sesión. Lo comprueban `useFilters.test.tsx` y `useFormRecordViewState.test.ts`.
- **Filtros compatibles.** Se puede buscar y elegir varias opciones. Dentro de cada filtro alcanza una coincidencia y entre filtros deben cumplirse todos. Al volver del detalle se mantiene la selección. Quitar una opción no borra las demás. Para preguntas de opciones se usa una sola condición con los valores elegidos.
- **En el celular,** cada fila muestra el número y el estado y, abajo, el cliente y el primer cálculo visible, si los hay. Si respondió alguien de la organización, va su primera pregunta de texto o de elegir: el contrato no dice cuál es la del cliente. Tocar la fila abre la respuesta, sin ⋮. Las cifras del tablero no se repiten arriba de la planilla.
- Un solo armador, `FormRecordQueryFilters`, filtra y ordena la planilla, los conteos, la navegación, el Excel y el tablero. `notAsked` es «la pregunta no existía en esa versión» y `notShown`, «quedó oculta».
- **Detalle:** la respuesta con la definición de su versión, quién la mandó y, con el permiso de su bandeja, la conversación (`IStructuredRecordOriginSource`).
- **Excel** (`FormRecordExportService`, `FormRecordSheetBuilder`): filtros y orden de la planilla, una fila por respuesta o por ítem (`rowsPer`), con los topes de `FormLimits` (`Forms.RecordExport.TooMany`, `TooManyRows`), la barrera de la persona y un plazo (`Forms:RecordExports:Budget`); sale con `StoredFileResults`. Sin respuesta va en blanco, «—» si no existía y «No se mostró» si quedó oculta. Al descargarlo se vuelve a comprobar la cuenta y el acceso a la organización, al módulo y a los datos.
- **Tablero:** respuestas por día, semana o mes en la zona de quien mira; cada persona guarda sus ajustes (`FormDashboardSettings`).
- Quien solo tiene `formrecords.read` encuentra los formularios publicados en `GET overview`, con su cantidad y la última respuesta.

## Carga web y respuestas propias

- `GET entry` lista lo que la persona puede cargar y `GET {id}/entry` trae la versión publicada; las opciones de catálogo se buscan paginadas y filtradas antes de paginar.
- Si se publica otra versión mientras se carga, la persona adopta la nueva con los valores compatibles. Repetir tras un corte conserva la clave de idempotencia.
- La barrera `forms-entry` (`FormsEntryUploadSlotAttribute`) limita el cuerpo con adjuntos. Los errores de la carga son `Forms.Entry.*` (`FormEntryErrors`).
- Un formulario solo para Clientes no se carga en la web: se responde por WhatsApp.
- **Respuestas propias:** las rutas `own-records` muestran solo las de la persona, también las que llegaron por WhatsApp con su identidad; el alcance propio protege detalle, navegación, archivos, PDF e historial. Las de un formulario dado de baja siguen disponibles.
- **Ubicación:** se toma a pedido, con latitud, longitud y precisión redondeadas (`StructuredRecordLocation`); no entra en bloques, condiciones ni fórmulas. Por WhatsApp se pide antes del Flow ([WhatsApp](/features/whatsapp)).

## Archivos de una respuesta

- Las preguntas Foto y Documento guardan cada archivo en la pieza común (`StoredFiles`, [Archivos](/rules/archivos), [ADR 0075](/decisions/0075-archivos-en-el-nucleo)); la respuesta guarda solo el vínculo en `FormRecordFiles`. Los usos son `forms:record` (adjuntos), `forms:pdf` (comprobante) y `forms:document` (documento recibido).
- Los topes por respuesta están en `StructuredRecordFileLimits` y los tipos admitidos en `StructuredAnswerRules`. El tope por archivo lo fija la organización dentro del máximo de Plataforma (`FormFileLimits`), rige el menor, y publicar lo sella en la versión.
- Las rutas `records/{recordId}/files/{fileId}/content` y `thumbnail` piden `formrecords.read` (o el alcance propio en `own-records`) y responden 404 si falta el vínculo dentro del formulario.
- La planilla y el detalle agrupan los adjuntos por pregunta, sin filtrar ni ordenar por ellos. La captura por WhatsApp baja los medios antes de guardar ([WhatsApp](/features/whatsapp)).
- **Configuración:** `GET`/`PUT settings` (organización) y `/api/platform/forms/settings`, con versión. Los límites que Plataforma puede acotar los declara `FormsModuleLimitContributor`.

## Corregir y anular

**Cómo se corrige y cómo se anula una respuesta:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Respuesta vigente"] -->|"Corregir"| B["Revisión nueva, con el mismo número"]
  A -->|"Anular"| D["Anulada: se cierra su aprobación pendiente"]
  A -->|"Es propia y ya está aprobada"| X["Quien la cargó no la puede corregir"]
  B --> C["Se vuelven a aplicar las reglas"]
```

- Corregir crea una revisión con el mismo número (el índice único filtra `SupersededAtUtc IS NULL`) y vuelve a aplicar las reglas sobre los valores guardados; nunca sobre una reemplazada o anulada.
- Con `formrecords.correct` se corrige o anula cualquier respuesta. Las rutas propias (`own-records/.../corrections` y `void`) se limitan al autor con `formrecords.create` y a estados que admiten cambio; el autor no corrige una aprobada. `FormRecordMutationGuard` aplica esas reglas.
- Anular cierra la aprobación pendiente. La planilla y el Excel muestran las vigentes por defecto.
- «Actividad» (`records/{recordId}/workflow` y `history`) conserva la aprobación y el PDF de la revisión anterior, y pagina los reintentos con fecha y autor. «Mis respuestas» muestra la decisión sin identificar a quien decidió.
- La pregunta «Correo» guarda una dirección canónica para validar, filtrar y usar en un aviso ([Correos](/rules/emails)).

---

*Revisado el 17/12/2026.*
