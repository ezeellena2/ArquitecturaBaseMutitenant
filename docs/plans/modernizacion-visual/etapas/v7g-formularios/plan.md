# V7G · Formularios

_Fecha de origen · 2026-12-24_

**Estado:** en curso · dos bloques a la vez, solo en el front, con el manual en el back.

**Spec:** [Alcance, matriz y pruebas](spec.md)

## Forma de trabajo

Dos chats programan a la vez, con archivos distintos. Cada uno puede dar sus cuatro tareas a subagentes: ninguna comparte pantallas, y los [archivos comunes](#archivos-con-un-solo-dueño) tienen dueño. La única dependencia es F0, que entra primero con la base común del cierre y la hace la coordinación. No se modifican la API ni los archivos generados.

| Tarea | Bloque | Parejas | Tamaño | Estado |
|---|---|---|---|---|
| K1 · Contrato | Los dos | Sin cambios | Chico | Hecha |
| F0 · Piezas comunes | Coordinación | Ninguna | Chico | En curso |
| F1 · Listas y biblioteca | Formularios 1 | G001, G008, G017, G018 | Mediano | En curso |
| F2 · Personas, reglas y sugerencias | Formularios 1 | G021, G032, G036. G022, con V7F | Mediano | En curso |
| F3 · Editor de catálogo | Formularios 1 | G009, G013 | Mediano | En curso |
| F4 · Editor de formularios | Formularios 1 | G024, G028, G043 | Grande | En curso |
| F5 · Respuestas | Formularios 2 | G069, G074, G075 | Mediano | En curso |
| F6 · Tablero, carga y comprobante | Formularios 2 | G045, G047, G048, G079, G080 | Mediano | En curso |
| F7 · Documentos, límites y Plataforma | Formularios 2 | G023, G081, G088, G089, G091–G093 | Mediano | En curso |
| F8 · Asistentes y temas | Formularios 2 | G020, G060, G061, G065 | Mediano | En curso |
| B1 · Manual | Los dos | Las de cada tarea | Mediano | En curso |

## Contrato

### K1 · Operaciones autorizadas (R)

Usar la [matriz](spec.md#matriz-por-operación). Si una tarea parece necesitar un dato nuevo de la API, se frena esa parte y se anota.

| Caso | Tareas responsables |
|---|---|
| [V7G-01](spec.md#aceptación-de-contrato) | F1 |
| [V7G-02](spec.md#aceptación-de-contrato) | F3, F4 |
| [V7G-03](spec.md#aceptación-de-contrato) | F3 |
| [V7G-04](spec.md#aceptación-de-contrato) | F4 |
| [V7G-05](spec.md#aceptación-de-contrato) | F7 |
| [V7G-06](spec.md#aceptación-de-contrato) | F4, F6 |

## Back

### B1 · Manual (R)

Cada tarea actualiza su guía: texto, «Para probar» y captura con datos ficticios. El control de CI pide las tres cosas en una página del área y una prueba del front. El commit del front lleva `Manual-QA` con un commit del back que no se haya usado antes, así que cada entrega tiene el suyo.

| Guía en `docs/manual` | La cierra | Quién más le pasa texto |
|---|---|---|
| `formularios/index.mdx`, `formularios/biblioteca.mdx` | F1 | — |
| `formularios/datos-de-las-personas.mdx` | F2 | — |
| `organizacion/usuarios.mdx` | V7F, con las propuestas del Asistente | — |
| `formularios/sugerencias.mdx` | F2 | F8, por G020 |
| `formularios/catalogos.mdx` | F3 | F1, por la lista |
| `formularios/publicar.mdx`, `formularios/condiciones-y-calculos.mdx`, `formularios/dar-de-baja-y-copiar.mdx` | F4 | — |
| `formularios/respuestas.mdx`, `formularios/aprobar.mdx` | F5 | F6, por Tablero y PDF. F2, por reglas |
| `formularios/cargar.mdx` | F6 | — |
| `formularios/documentos.mdx`, `formularios/configuracion.mdx`, `plataforma/biblioteca-de-formularios.mdx` | F7 | — |
| `whatsapp/asistentes.mdx`, `whatsapp/preguntas-sin-respuesta.mdx` | F8 | — |

La guía de la biblioteca oficial dice que en el celular solo se puede ver. F7 la corrige.

## Front

Rutas desde `src/modules/forms/`, salvo que digan otra cosa.

### F0 · Piezas comunes (R)

Entra sola y antes que las demás. No cambia lo que se ve, así que va con `QA-interno` y su motivo.

- `src/shared/ui/Page.tsx`: con el pie en uso, la banda admite hoy un solo botón. Sumar lugar para dos y dejar que bajen de renglón. Los demás usos quedan igual. Prueba: `Page.test.tsx`.
- `columns.tsx`: pasar las columnas y la fila de respuestas a `components/records/recordColumns.tsx`, y ajustar `FormRecordsSheet.tsx` y `FormRecordsPage.tsx`. Desde ahí, `columns.tsx` es de F1 y el archivo nuevo, de F5.
- `components/icons.tsx`: el ícono de la banda que comparten las pestañas de un formulario.

### F1 · Listas y biblioteca (R)

`FormsPage`, `CatalogsPage`, `TemplateLibraryPage` y `TemplatePage`, en `pages/`, y `columns.tsx`. Copiar `ContactsPage.tsx` de WhatsApp. En Catálogos sumar Ver usos, Editar y Dar de baja o Reactivar. Al borrar, el foco busca hoy el enlace de la fila: adaptarlo si pasa a ser botón. La plantilla se reparte en Ficha, Preguntas, Reglas y Vista de carga. Pruebas: las de Formularios, Catálogos y Biblioteca. Falta una propia de `TemplatePage`: sumarla.

### F2 · Personas, reglas y sugerencias (R)

`PersonDataPage`, `FormRulesPage` y `FormSuggestionsPage`, en `pages/`, `PersonDataColumns`, `RulesSection`, `RuleSummary` y `FormSuggestionsSection`. Las reglas pasan a una lista numerada con ⋮, como `BotConfiguration.tsx` de WhatsApp. `RuleSummary` también se usa en `TemplatePage`: conservar sus propiedades. G022 pide que la ficha del usuario mantenga la banda al entrar a Datos: la programa V7F, que ya cambia `UserDetailPage.tsx` y `MemberDataTab`. Pruebas: las de datos de las personas, reglas y sugerencias.

### F3 · Editor de catálogo (R)

`CatalogEditorPage`, `useOptionsActions`, `OptionsSection`, `ImportDialog`, `ImportOrigin` e `ImportReview`. Pestañas Resumen, Campos, Opciones, Destinatario, Lo usan y WhatsApp, con `keepMounted`, y Guardar al pie. Importar va al ⋮ del celular. Pruebas: `CatalogEditorPage`, `CatalogEditorFields`, `CatalogEditorUsedBy`, `CatalogProposal` e `ImportDialog`.

### F4 · Editor de formularios (R)

`FormEditorPage`, `QuestionEditor`, `PublicationBand` y `CalculationEditor`. Primero reproducir el corte a 768 px. Abrir desde las tarjetas los diálogos de copiar, publicar y baja que ya existen. La vista previa se ve al editar una pregunta y el ojo la abre entera. `QuestionEditor` también lo usa la biblioteca oficial: correr `PlatformTemplatesPage.test.tsx`, sin editarlo. Actualizar `docs/rules/paginado-y-listados.md` del front, que fija la tabla de preguntas. Pruebas: las de los tres primeros archivos y `formula.test.ts`.

### F5 · Respuestas (R)

`recordColumns`, `FormRecordsSheet`, `ApprovalQueue`, `FormRecordsPage` y `RecordFullPage`. Filas de dos líneas en el celular para respuestas, propias y por aprobar. Las tres páginas llevan la banda. `RecordFullPage` entra solo por eso (G072). Las pruebas que fijan la tarjeta anterior se cambian a propósito. Pruebas: `FormRecordsPage`, `FormApprovalQueue` y `RecordFullPage`.

### F6 · Tablero, carga y comprobante (R)

`FormDashboard`, `LoadResponsePage`, `EntryFiles`, `EntrySent` y `PdfDesignPage`. Primero el Tablero: decidir las columnas por el ancho disponible, con `@container` como `SettingsPage`. Después la banda en la carga y la entrega, el tamaño de cada archivo recién elegido y, en el celular, alternar Editar y Vista previa del PDF sin perder lo escrito. Pruebas: `FormDashboard`, `LoadResponsePage`, `EntryFiles` y `PdfDesignPage`.

### F7 · Documentos, límites y Plataforma (R)

`DocumentsPage`, `FormSettingsPage`, `PlatformTemplatesPage`, `PlatformTemplatePage` y `PlatformTemplateCategoriesPage`. En Documentos la consulta es `DocumentPanel`. La pantalla de límites sirve a los dos accesos: Organización ve el valor propio, el máximo y el efectivo, y Plataforma revisa antes y después. En la plantilla oficial, separar «no puede editar en el celular» de «no puede publicar». Pruebas: `DocumentsPage`, `FormSettingsPage` y `PlatformTemplatesPage`, que hoy exige categorías de solo lectura en el celular.

### F8 · Asistentes y temas (R)

En `src/modules/whatsapp/assistant`, `AssistantsPage`, `AgentCaseFields` y, solo por la banda, `AssistantPage`. En `src/shared/ui`, `ConversationTopicsPage`, que sirve a dos pantallas: Formularios que faltan lleva Sin revisar y Revisados, y Preguntas sin respuesta, Todos y Sin revisar. Lo descartado sigue en el filtro. Pruebas: `AssistantsPage`, `AssistantPage` y `UnansweredTopicsPage`. Falta una propia de `MissingFormsPage`: sumarla.

## Archivos con un solo dueño

| Archivo | Dueño | Cómo lo usan los demás |
|---|---|---|
| `Page.tsx` | F0 | Un cambio posterior se le pide a la coordinación |
| `forms.json`, es y en | Cada bloque, sus claves | El segundo en entregar integra `main` |
| `formsLibrary.json`, es y en | F7 | Nadie más |
| `formsTopics.json`, `common.json` y los textos de Asistentes, es y en | F8 | Quien necesite una clave común se la pasa |
| `PlatformTemplatesPage.test.tsx` | F7 | F4 solo la corre |
| `scripts/capturas/etapa-*.json` y `scripts/recorrido-usuario-*.mjs` | Cada bloque, los que buscan lo que cambió | El segundo en entregar integra `main` |
| `UserDetailPage.tsx` y `MemberDataTab` | V7F | F2 no los toca |
| `registration.ts`, `ListRow`, `QuickDetail` y `DataTable` | Nadie | No hace falta cambiarlos |

## Orden de integración

1. F0, con la base común del cierre.
2. Cada bloque programa sus cuatro tareas y entrega un PR del manual y otro del front.
3. El segundo en entregar integra `main` antes de abrir los suyos. Si `QuestionEditor` cambió en F4, F7 vuelve a correr sus pruebas.

## IA, reportes y MCP de la etapa

Sin capacidades nuevas. Las propuestas del Asistente siguen abriendo los diálogos actuales. Si un diálogo cambia de lugar, probar su propuesta.

## Revisión y cierre

Cada tarea termina con sus pruebas dirigidas, `tsc -b` y lint de lo tocado. Cada bloque hace una sola revisión de conjunto antes de su PR y las suites completas las corre GitHub.

## Verificación de la etapa v7g-formularios

Va una sola vez, al cerrar la etapa y no por pantalla.

- **Galería.** Las 32 parejas con trabajo contra su lienzo y una pasada por las 48 que ya cumplían.
- **Tamaños y marcas.** 320, 390, 767, 768 y 1440, en Genérico, Nexobyte, Tower Travel y Del Sud, en español e inglés.
- **Recorrido.** Con servidor local, en ambos tamaños: crear un catálogo, armar y publicar un formulario para la app, cargar, aprobar, ver el Tablero y publicar una plantilla oficial. Incluye entradas inválidas, doble toque, permiso retirado y dos pestañas.
- **Fuera.** Meta real, proveedores de IA y teléfono físico.

## Parejas bloqueadas

El motivo de cada una está en la [spec](spec.md#fuera-de-esta-etapa). G002–G007 esperan E26. G041 y G051–G053, la decisión 317. G035 y G056 son pantallas de WhatsApp. G090 y G094–G096 esperan el motivo en el contrato, solo para el celular. De G033 falta «Probar lectura».

## Relación con otras etapas

Usa las listas compactas que V7F ya integró en WhatsApp y toma de su plan «Preguntas sin respuesta». Lo pendiente de V7F no la frena. E26 suma las carpetas sobre las listas de F1. V7H revisa el conjunto.

## Cambios al contrato

Ninguno.
