# E15 · Respuestas: guía por tarea (front)

La parte del front de la [guía por tarea](15-parte-guia-por-tarea.md). El alcance está en el [plan](../2026-11-08-etapa-15-respuestas.md) («Front»), la [spec](15-respuestas.md) («Pantallas») y la [parte de datos y contrato](15-parte-datos-y-contrato.md) («Cómo se lee una respuesta»). Se trabaja en `../ArquitecturaBaseMutitenantFront`, con su `AGENTS.md` y las fichas de `docs/rules/`. Lo de «Lo que vale para todas» y «Cómo se trabaja cada tarea» de la guía del back vale igual.

**Abreviaturas:** `F/` es `../ArquitecturaBaseMutitenantFront/`; las rutas sin prefijo son de `F/src/modules/forms/`; `[E14]` marca lo que deja esa etapa.

## Para todas

- **Dónde:** todo en `src/modules/forms/`, salvo las piezas comunes que nombra la tarea (`SidePanel`, `ColumnsMenu`, `DataTable`), que van en `src/shared/ui/` con su test y axe. Una feature no importa de otra.
- **Datos:** solo los tipos generados de `src/shared/api/generated/schema.d.ts` (`npm run contracts` después de K1), con TanStack Query y `httpClient`. Ningún tipo a mano; los alias del módulo, en `api/types.ts`.
- **Lo privado** (búsqueda, personas y condiciones) vive solo en memoria: nunca en la URL, el storage ni una caché persistente. Por eso no pasa por `useFilters` ni `usePagedQuery`, que escriben la URL.
- **La URL** lleva el orden, las versiones, «Columnas» (lo que difiere del valor por defecto de cada columna) y la vista rápida (`?respuesta=<recordId>`). La página y los filtros van en un estado del módulo por formulario, que comparten «Respuestas» y «Tablero» y que «Volver» recupera.
- **Formatos:** fechas, números, porcentajes y vacíos con `shared/ui/format` (`PercentText`, `formatMonth` y la hora con coma, 205); nada de `Intl.`, `toLocaleString` ni `new Date(` fuera de `shared/format` y `shared/time`. El front no calcula porcentajes ni sumas.
- **Textos:** i18n en es y en, en los `locales` del módulo; «Tenant» nunca en pantalla.
- **Pantallas:** cada una copia su tablero aprobado del [lienzo](../../../../ArquitecturaBaseMutitenantFront/docs/design/lienzo/README.md) (v192) y sigue [pantallas-y-ui](../../../../ArquitecturaBaseMutitenantFront/docs/rules/pantallas-y-ui.md); si a un tablero le falta un estado, se sigue con lo demás y se avisa.
- **Errores:** se deciden por `code`; un 403 retira de la pantalla lo que había.
- **Mientras el back no conecta una ruta,** el test la simula con MSW a partir de los ejemplos de `docs/contracts/examples/forms.json`.
- **Cada tarea corre:** `node scripts/verificar.mjs --archivos <tests>`, `npx tsc -b` y `npx oxlint <archivos tocados>`. Si tocó `src/shared/ui`, además sus escenas. La suite entera, `npm run build`, `npm run lint` y `contracts:check`, una vez, en «Código listo».
- **Con la app levantada,** nadie edita `src`.

## Qué se comprobó el 2026-12-04

Contra `main` del front `3bc0e51` y la rama `e14/front-piezas` (`505a794`).

| Qué | Qué se encontró | Qué cambia |
| --- | --- | --- |
| E14 del front | No hay nada en `main`: ni `api/forms.ts`, ni `FormsPage.tsx`, `FormPage.tsx` o `lib/formTabs.ts`. La rama `e14/front-piezas` trae P1 (sin permiso dentro de la pantalla), P2 (`DetailGrid` como la única pieza de etiqueta y valor, 291) y P3 (el menú que se contrae) | F1 y F2 esperan F1 y F2 de la E14; F7 espera P2 |
| La pieza de etiqueta y valor | P2 no la reemplaza: la deja como `DetailGrid`, «la única pieza de datos de etiqueta y valor» | F7 usa `DetailGrid` de P2 (el ticket KAN-363 dice «la pieza que reemplaza a `DetailGrid`») |
| N° fijo | `pinned` existe en las primitivas de `src/shared/ui/table.tsx`, pero `DataTable.tsx` no lo expone | F3 lo suma a `DataTable` (pieza común: escenas de `DataTable`) |
| `ColumnsMenu` | No tiene un valor por defecto por columna | F3 lo suma |
| El panel al costado | No existe; `Sheet.tsx` es una hoja desde abajo | F5 crea `src/shared/ui/SidePanel.tsx` |
| `knownItems` | En `src/areas/business/companies/components/AddMemberDialog.tsx` y en `AuditPage.tsx` | F4 copia el de `AddMemberDialog` |
| `Picker`, `FilterBar`, `PercentText`, `formatMonth`, `useFilters`, `usePagedQuery` | Existen | nada |
| Scripts | `scripts/verificar.mjs`, `test-e2e-real-forms.mjs` y `recorrido-usuario-forms.mjs` existen; `scripts/capturas/etapa-15.json` no | la crea la verificación de la etapa |
| Tableros | Están todos en la v192. Los que la spec marca «Se redibuja» ya muestran «Ordenar por» y «N de M respondidas» | supuesto: se toman como redibujados |

## Orden y dependencias

| Tarea | Jira | Espera (E15) | Espera (E14) | Tableros |
| --- | --- | --- | --- | --- |
| F1 · Tipos y llamadas | KAN-357 | K1 commiteado | F1 (`api/forms.ts`) | — |
| F2 · La lista y las pestañas | KAN-358 | F1 | F2 (`FormsPage`, `FormPage`, `formTabs`, `registration.ts`) y P1 | `FRM-Formularios-15`, `M-FRM-Formularios-15` |
| F3 · La planilla | KAN-359 | F2 | F2 | `FRM-Respuestas`, `M-FRM-Respuestas` |
| F4 · «Filtros» y los chips | KAN-360 | F3 | — | `FRM-Respuestas-Filtros`, «Filtros» de `M-FRM-Respuestas` |
| F5 · La respuesta como el formulario y la vista rápida | KAN-361 | F4 (B7 con MSW) | — | `FRM-Respuesta`, `M-FRM-Respuesta` |
| F6 · La pantalla completa | KAN-362 | F5 | — | `FRM-Respuesta-Completa`, `M-FRM-Respuesta` |
| F7 · Exportar | KAN-363 | F6 (B8 con MSW) | P2 | `FRM-Respuestas-Exportar`, su estado en `M-FRM-Respuestas` |
| F8 · El tablero | KAN-364 | F7 (B9 con MSW) | — | `FRM-Tablero`, `M-FRM-Tablero` |

## Las tareas

### F1 · Tipos y llamadas (KAN-357)

- **Archivos:** `api/records.ts` (columnas, búsqueda, facetas, navegación, detalle, Excel, tablero y sus ajustes); `api/forms.ts` [E14] suma la lista nueva y `overview`. Copia la API de la E14.
- **Hacer:** `npm run contracts` y solo los tipos generados; el Excel baja como `Blob`, con el nombre de `Content-Disposition`.
- **No hacer:** tipos a mano, o filtros en la query.
- **Se comprueba:** zod estricto con los ejemplos exportados de `docs/contracts/examples/forms.json`.

### F2 · La lista y las pestañas (KAN-358)

- **Archivos:** `pages/FormsPage.tsx`, `pages/FormPage.tsx` y `lib/formTabs.ts` [E14]; `registration.ts` suma `formrecords.export` y las rutas `/org/formularios/:id/respuestas`, `/org/formularios/:id/respuestas/:recordId/completa` y `/org/formularios/:id/tablero`.
- **Hacer:** «Respuestas», con su cantidad, y «Tablero» antes de «Diseño», con la barra desde dos pestañas (193); el nombre abre «Diseño» y el número, la planilla (275), y sin `forms.read` el nombre abre «Respuestas»; las columnas Respuestas, Última respuesta y Recibida ordenan desde el encabezado (264), con los formularios sin respuestas al final; sin `forms.read`, la lista sale de `overview`; en el teléfono, sin datos juntados con «·» debajo del nombre (263).
- **No hacer:** tocar el panel, que sigue «Gestión de formularios», con Formularios y Catálogos, sin «Respuestas».
- **Se comprueba:** las tres combinaciones de permisos; adónde abren el nombre y el número; los órdenes; la lista sin `forms.read`; `registration.test.ts` y `navigation.test.ts`.

### F3 · La planilla (KAN-359)

- **Archivos:** `pages/FormRecordsPage.tsx`, `lib/recordFilters.ts` y `lib/values.ts`; `src/shared/ui/DataTable.tsx` expone `pinned` para el N° fijo; `src/shared/ui/ColumnsMenu.tsx` suma el valor por defecto de cada columna.
- **Hacer:** las columnas fijas (N°, Recibida, Cargó, Canal y Empresas), una por pregunta y las subcolumnas «pregunta · campo», un dato por celda (263); «Es cliente» después de Cargó, solo si alguna fila de la página es de un cliente, sin marca al lado del nombre (206); «—» si la pregunta no existía y «Sin respuesta» si quedó vacía; cero y `false` se distinguen; «elegir varias» en su orden, con coma; el orden desde el encabezado y desde «Ordenar por», último en la barra, que lo dice con palabras; el primer toque ordena en el sentido útil y vuelve a la página 1; «Limpiar todo» conserva el orden; la relectura atenúa las filas (115).
- **No hacer:** pasar lo privado por `useFilters` o `usePagedQuery`.
- **Se comprueba:** «—», «Sin respuesta», cero y `false`; «elegir varias» y las subcolumnas; «Es cliente»; el orden (primer toque, página 1, «Limpiar todo»); lo privado fuera de la URL y del storage; un 403 retira todo; la relectura atenúa; axe; las escenas de `DataTable` y `ColumnsMenu`.

### F4 · «Filtros» y los chips (KAN-360)

- **Archivos:** `components/records/RecordFiltersMenu.tsx` y `RecordFacetControl.tsx`, sobre `FilterBar` y `Picker` (262). Copia `knownItems` de `AddMemberDialog.tsx`.
- **Hacer:** «Filtros» se despliega como «Columnas»: a la izquierda Recibida, cada pregunta en orden, Cargó y Versión; a la derecha, lo que se elige en la marcada. Cada cambio se aplica enseguida; en el teléfono el menú ocupa la pantalla. La pieza de una opción no muestra cantidades y, con más de diez opciones o si vienen del servidor, lleva el buscador adentro y «Mostrar N más». El chip nombra lo elegido aunque no esté en la página.
- **No hacer:** que una faceta que falla frene un filtro válido.
- **Se comprueba:** cada cambio se aplica enseguida; la pieza sin cantidades, con el buscador y «Mostrar N más»; el chip con `knownItems`; «Limpiar todo»; una faceta que falla.

### F5 · La respuesta como el formulario y la vista rápida (KAN-361)

- **Archivos:** `src/shared/ui/SidePanel.tsx` (pieza nueva, con test y axe); `components/records/RecordForm.tsx`, `RecordValues.tsx` y `lib/recordForm.ts`; `QuickView.tsx` y `RecordActivity.tsx`.
- **Hacer:** las zonas plegables con «N de M respondidas»; tres columnas desde 46 rem de ancho de la zona, dos desde 30 y una por debajo, medidas con `ResizeObserver`; cada dato del catálogo en su campo, en gris y en el renglón de su pregunta; lo que no aporta no va. La lectura de `Picker` muestra varias enteras, sin «y N más» ni «…», y el campo baja de renglón (174 y 266): es la excepción escrita en las fichas de pantallas y de formatos. La vista rápida: el número y las acciones como íconos con tooltip («Abrir en pantalla completa» y «Abrir conversación»), ↑ ↓ también con el teclado, ✕ y Esc, «2 de 4» al pie. La actividad (267) en recuadros. «Abrir conversación» lleva `?inbox=` y aparece solo con la conversación.
- **No hacer:** poner lo que no es un dato de la respuesta debajo de un control, o reordenar las preguntas del autor.
- **Se comprueba:** los dos anchos y las tres, dos y una columna; una pregunta con sus datos en un renglón; «N de M respondidas»; la actividad en recuadros; el teclado, Esc y el foco útil; una respuesta tardía se descarta; «Abrir conversación».

### F6 · La pantalla completa (KAN-362)

- **Archivos:** `pages/RecordFullPage.tsx`, con `RecordForm` y `RecordActivity` de F5.
- **Hacer:** arriba el número, la línea gris, ↑ ↓ y «Abrir conversación»; las zonas a todo el ancho y debajo «Actividad», abierta, en ocho columnas con «—» y su banda (267); el formulario en las migas.
- **No hacer:** traer filtros privados en una entrada directa.
- **Se comprueba:** una entrada directa arranca sin filtros privados; «Volver» regresa a la misma fila, página, filtros y orden; la actividad en ocho columnas; el teléfono.

### F7 · Exportar (KAN-363)

- **Archivos:** `components/records/ExportDialog.tsx`.
- **Hacer:** «Respuestas», con la cantidad, y «Filtros» en `DetailGrid` de P2 (291), con los chips de la planilla sin la ✕ o «Ninguno» (226); «Columnas» en la pieza (262), con «Todas las preguntas» y «Solo las visibles», que sin columnas ocultas queda apagada con «Se ven todas las columnas.»; con más de 10.000, «Exportar a Excel» apagado con su motivo en el tooltip (211), sin esperar el 409; «Exportando…» con el diálogo abierto hasta la respuesta; en el teléfono no hay «Columnas» y exporta todas las preguntas.
- **No hacer:** mostrar el botón sin `formrecords.export`; sin respuestas queda grisado con su motivo (43).
- **Se comprueba:** los chips y «Ninguno»; «Solo las visibles» apagada; más de 10.000; `Busy`; «Exportando…»; sin permiso y sin respuestas; el teléfono.

### F8 · El tablero (KAN-364)

- **Archivos:** `components/records/FormDashboard.tsx`, sin biblioteca de gráficos.
- **Hacer:** arriba «Respuestas» y el total, el promedio, el mínimo y el máximo, ninguno debajo de otro (263); cada tarjeta se quita o se ve como tabla, que ordena en el navegador (264) con «Otras» al final, y cuenta cantidad o el total de un número; «Agregar gráfico» devuelve lo quitado y «Volver al automático» lo deja como al principio; el eje por día con la fecha completa en cada marca y en el cartel, con menos marcas, y por semana y por mes el primer día en la marca y el rango en el cartel (205); los porcentajes con `PercentText` sobre `share`; usa los filtros de la planilla.
- **No hacer:** calcular porcentajes o sumas, o comparar con el período anterior.
- **Se comprueba:** quitar, agregar, contar y volver al automático; ver como tabla, que ordena; ningún número debajo de otro; los filtros de la planilla; los vacíos; los ejes por día, semana y mes; axe.
