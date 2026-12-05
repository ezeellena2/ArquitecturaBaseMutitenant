# E15 · Respuestas: guía por tarea del front (spec, parte)

**Estado:** cerrado · se cerró el 2026-12-05, con el código listo, con la [spec de la E15](15-respuestas.md), de la que es parte; ella dice cómo se cerró y qué falta verificar. Tiene las tareas del front del plan, que se retiró al cerrar y queda en la historia de git, con sus archivos, sus tableros, su test y lo que no se hace. Lo común está en la [guía del back](15-parte-guia-por-tarea.md#lo-que-vale-para-todas): cómo se trabaja, los bloques, el orden con lo que espera de la E14 y las premisas.

## Guía por tarea del front

**Para todas:**
- Todo va en `F/src/modules/forms/`, con i18n es y en, los tipos generados, `shared/format`, TanStack Query y axe.
- **Lo privado vive solo en memoria:** la búsqueda, las personas y las condiciones. Nunca va a la URL, al storage ni a una caché persistente.
- **La URL lleva** el orden, las versiones, «Columnas» (lo que difiere del valor por defecto de cada columna) y la vista rápida (`?respuesta=<recordId>`).
- **La página y los filtros** van en un estado del módulo por formulario, que comparten «Respuestas» y «Tablero» y que «Volver» recupera.
- **Cada pantalla copia su tablero aprobado** (`F/docs/design/lienzo/<Tablero>.dc.html`), con cada estado de «Estados que se dibujan» de la spec.
- Cada tarea corre `node scripts/verificar.mjs --archivos <tests>`, `npx tsc -b` y `npx oxlint` sobre lo que tocó.

#### F1 · Tipos y llamadas

**Qué pasa.** El front no tiene los tipos ni las llamadas de las respuestas. Prioridad alta. Espera a K1 commiteado y al F1 de la E14 (`api/forms.ts`).

**Cómo verlo.** No existe `api/records.ts`.

**Dónde está.** `api/records.ts`, con las columnas, la búsqueda, las facetas, la navegación, el detalle, el Excel, el tablero y sus ajustes; `api/forms.ts` [E14] suma la lista nueva y `overview`. Copia la API de la E14.

**Qué hacer.**
- Corré `npm run contracts` y usá solo los tipos generados.
- El Excel baja como `Blob`, con el nombre de `Content-Disposition`.

**Qué no hacer.** Ningún tipo a mano, y nada de filtros en la query.

**Cómo se comprueba.** zod estricto con los ejemplos exportados de `docs/contracts/examples/forms.json`.

#### F2 · La lista y las pestañas

**Qué pasa.** La lista no muestra respuestas, y un formulario no tiene «Respuestas» ni «Tablero». Prioridad alta. Espera al F2 y al P1 de la E14.

**Cómo verlo.** `registration.ts` no tiene `/respuestas`.

**Dónde está.**
- `pages/FormsPage.tsx`, `pages/FormPage.tsx` y `lib/formTabs.ts` [E14];
- `registration.ts`: `formrecords.export` en sus permisos, y las rutas `/org/formularios/:id/respuestas`, `/org/formularios/:id/respuestas/:recordId/completa` y `/org/formularios/:id/tablero`.

Tableros: `FRM-Formularios-15` y `M-FRM-Formularios-15`.

**Qué hacer.**
- «Respuestas», con su cantidad, y «Tablero» van antes de «Diseño». Con dos pestañas ya aparece la barra (193).
- El nombre abre «Diseño», y el número de respuestas, la planilla (275). Sin `forms.read`, el nombre abre «Respuestas».
- Las tres columnas nuevas (Respuestas, Última respuesta y Recibida) ordenan desde el encabezado (264), con los formularios sin respuestas al final.
- Sin `forms.read`, la lista sale de `overview`.
- En el teléfono, sin datos juntados con «·» debajo del nombre (263).

**Qué no hacer.** No toques el panel: dice «Gestión de formularios», con Formularios y Catálogos, sin «Respuestas».

**Cómo se comprueba.**
- las tres combinaciones de permisos;
- adónde abren el nombre y el número;
- los órdenes;
- la lista sin `forms.read`;
- `registration.test.ts` y `navigation.test.ts`.

#### F3 · La planilla

**Qué pasa.** No hay planilla de respuestas. Prioridad alta. Espera al F2 de la E14.

**Cómo verlo.** No existe `pages/FormRecordsPage.tsx`.

**Dónde está.**
- `pages/FormRecordsPage.tsx`, `lib/recordFilters.ts` y `lib/values.ts`;
- `DataTable`, con N° fijo por `pinned`;
- `F/src/shared/ui/ColumnsMenu.tsx` suma el valor por defecto de cada columna.

Tableros: `FRM-Respuestas` y `M-FRM-Respuestas`.

**Qué hacer.**
- **Las columnas:** las fijas (N°, Recibida, Cargó, Canal y Empresas), una por pregunta y las subcolumnas «pregunta · campo». Cada celda tiene un dato, sin nada debajo (263).
- **«Es cliente»** va después de Cargó, solo si alguna fila de la página es de un cliente, y no lleva marca al lado del nombre (206).
- **Los valores:** «—» si la pregunta no existía, «Sin respuesta» si quedó vacía. Cero y `false` se distinguen, y «elegir varias» va en su orden, con coma.
- **El orden (264):**
  - desde el encabezado y desde «Ordenar por», último en la barra, que dice el orden con palabras;
  - el primer toque ordena en el sentido útil, y vuelve a la página 1;
  - «Limpiar todo» conserva el orden.
- **La relectura** atenúa las filas (115).

**Qué no hacer.** Lo privado no pasa por `useFilters` ni por `usePagedQuery`, que escriben la URL.

**Cómo se comprueba.**
- «—», «Sin respuesta», cero y `false`;
- «elegir varias» en su orden, y las subcolumnas;
- «Es cliente»;
- el orden: el primer toque, la página 1 y «Limpiar todo»;
- lo privado, fuera de la URL y del storage;
- un 403 retira todo;
- la relectura atenúa;
- axe.

#### F4 · «Filtros» y los chips

**Qué pasa.** La planilla no se puede filtrar. Prioridad alta. No espera a la E14.

**Cómo verlo.** No existe `components/records/RecordFiltersMenu.tsx`.

**Dónde está.** `components/records/RecordFiltersMenu.tsx` y `RecordFacetControl.tsx`, sobre el `FilterBar` y el `Picker` de la base (262). Copia `knownItems` de `AddMemberDialog.tsx`.

Tableros: `FRM-Respuestas-Filtros` y la pantalla «Filtros» de `M-FRM-Respuestas`.

**Qué hacer.**
- «Filtros» se despliega como «Columnas»:
  - a la izquierda, Recibida, cada pregunta en orden, Cargó y Versión;
  - a la derecha, lo que se elige en la marcada.
- **Cada cambio se aplica enseguida.** En el teléfono, el menú ocupa la pantalla.
- **La pieza de una opción** no muestra cantidades. Con más de diez opciones, o si vienen del servidor, lleva el buscador adentro y «Mostrar N más».
- El chip nombra lo elegido («Proveedor: Aceros Rosario»), aunque no esté en la página.

**Qué no hacer.** Una faceta que falla no frena un filtro válido.

**Cómo se comprueba.**
- cada cambio se aplica enseguida;
- la pieza sin cantidades, con el buscador y «Mostrar N más»;
- el chip, con `knownItems`;
- «Limpiar todo»;
- una faceta que falla.

#### F5 · La respuesta como el formulario y la vista rápida

**Qué pasa.** No hay detalle ni panel al costado. Prioridad alta. No espera a la E14. Las rutas de B7 van con MSW mientras tanto.

**Cómo verlo.** No existe `F/src/shared/ui/SidePanel.tsx`.

**Dónde está.**
- `F/src/shared/ui/SidePanel.tsx`, el panel al costado (pieza nueva de la base, con su test y axe);
- `components/records/RecordForm.tsx`, `RecordValues.tsx` y `lib/recordForm.ts`: la forma de solo lectura de la [parte](15-parte-datos-y-contrato.md#cómo-se-lee-una-respuesta-263-266-y-269);
- `QuickView.tsx` y `RecordActivity.tsx`.

Tableros: `FRM-Respuesta` y `M-FRM-Respuesta`.

**Qué hacer.**
- **La forma:**
  - las zonas, plegables, con «N de M respondidas»;
  - tres columnas desde 46 rem del ancho de la zona, dos desde 30 y una por debajo, medidas con `ResizeObserver`;
  - cada dato de catálogo es su campo, en gris y en el mismo renglón que su pregunta;
  - lo que no aporta no va.
- **La lectura de `Picker`:** muestra varias enteras, sin «y N más» ni «…», y el campo baja de renglón (174 y 266). Es la excepción escrita en las fichas de pantallas y de formatos del front.
- **La vista rápida:**
  - en el renglón del título, el número y las acciones como íconos con tooltip: «Abrir en pantalla completa» y «Abrir conversación»;
  - ↑ ↓ también con el teclado, ✕ y Esc;
  - «2 de 4» al pie.
- **La actividad (267)** va en recuadros.
- **«Abrir conversación»** lleva `?inbox=` y aparece solo con la conversación.

**Qué no hacer.** Lo que no es un dato de la respuesta no va debajo de un control, y no se reordenan las preguntas del autor.

**Cómo se comprueba.**
- los dos anchos, y tres, dos y una columna según la zona;
- una pregunta con sus datos en un renglón;
- «N de M respondidas»;
- la actividad en recuadros;
- el teclado, Esc y el foco útil;
- una respuesta tardía se descarta;
- «Abrir conversación».

#### F6 · La pantalla completa

**Qué pasa.** Una respuesta no se puede abrir sola ni compartir. Prioridad media. No espera a la E14.

**Cómo verlo.** No existe `pages/RecordFullPage.tsx`.

**Dónde está.** `pages/RecordFullPage.tsx`, con `RecordForm` y `RecordActivity` de F5. Tableros: `FRM-Respuesta-Completa` y `M-FRM-Respuesta`.

**Qué hacer.**
- Arriba, el número, la línea gris, ↑ ↓ y «Abrir conversación».
- Las zonas van a todo el ancho y, debajo, «Actividad», abierta.
- La actividad va en ocho columnas, con «—» y su banda (267).
- El formulario queda en las migas.

**Qué no hacer.** Una entrada directa no trae filtros privados.

**Cómo se comprueba.**
- una entrada directa arranca sin filtros privados;
- «Volver» regresa a la misma fila, página, filtros y orden;
- la actividad, en ocho columnas;
- el teléfono.

#### F7 · Exportar

**Qué pasa.** No se puede bajar el Excel. Prioridad media. Espera al P2 de la E14. Las rutas de B8 van con MSW mientras tanto.

**Cómo verlo.** No existe `components/records/ExportDialog.tsx`.

**Dónde está.** `components/records/ExportDialog.tsx`. Tableros: `FRM-Respuestas-Exportar` y su estado en `M-FRM-Respuestas`.

**Qué hacer.**
- «Respuestas», con la cantidad, y «Filtros» van en la pieza de etiqueta y valor de la P2 de la E14, que reemplaza a `DetailGrid` (291). Los filtros son los chips de la planilla, sin la ✕, o «Ninguno» (226).
- «Columnas» va en la pieza (262):
  - «Todas las preguntas» y «Solo las visibles»;
  - sin columnas ocultas, «Solo las visibles» queda apagada, con «Se ven todas las columnas.».
- Con más de 10.000, «Exportar a Excel» queda apagado, con su motivo en el tooltip (211), sin esperar el 409.
- «Exportando…» deja el diálogo abierto hasta la respuesta.
- En el teléfono no hay «Columnas»: exporta todas las preguntas.

**Qué no hacer.** Sin `formrecords.export`, el botón no aparece. Sin respuestas, queda grisado con su motivo (43).

**Cómo se comprueba.**
- los chips y «Ninguno»;
- «Solo las visibles», apagada;
- más de 10.000;
- `Busy`;
- «Exportando…»;
- sin permiso, y sin respuestas;
- el teléfono.

#### F8 · El tablero

**Qué pasa.** No hay tablero. Prioridad media. No espera a la E14. Las rutas de B9 van con MSW mientras tanto.

**Cómo verlo.** No existe `components/records/FormDashboard.tsx`.

**Dónde está.** `components/records/FormDashboard.tsx`, sin biblioteca de gráficos. Tableros: `FRM-Tablero` y `M-FRM-Tablero`.

**Qué hacer.**
- **Arriba,** «Respuestas» y el total, el promedio, el mínimo y el máximo, ninguno debajo de otro (263).
- **Cada tarjeta:**
  - se quita o se ve como tabla, que ordena en el navegador (264), con «Otras» siempre al final;
  - cuenta cantidad o el total de un número.
- «Agregar gráfico» devuelve lo quitado, y «Volver al automático» lo deja como al principio.
- **El eje:**
  - por día, la fecha completa en cada marca y en el cartel, con menos marcas;
  - por semana y por mes, el primer día en la marca y el rango en el cartel (205).
- **Los porcentajes,** con `PercentText` sobre `share`, sin calcularlos.
- Usa los filtros de la planilla.

**Qué no hacer.** No calcules porcentajes ni sumas en el front, y no compares con el período anterior.

**Cómo se comprueba.**
- quitar, agregar, contar y volver al automático;
- ver como tabla, que ordena;
- ningún número debajo de otro;
- los filtros de la planilla;
- los vacíos;
- los ejes por día, por semana y por mes;
- axe.
