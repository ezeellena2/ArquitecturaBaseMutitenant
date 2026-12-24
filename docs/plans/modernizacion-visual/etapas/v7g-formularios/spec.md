# V7G · Formularios

_Fecha de origen · 2026-12-24_

**Estado:** en curso · diseño aprobado por la decisión 334. Se programa en dos bloques a la vez. [Plan y verificación](plan.md).

## Qué leer

[Decisión y límites](../v7a-modernizacion-visual/spec.md#cierre-visual-de-v7g), [Formularios](../../../../features/formularios.md), [catálogos](../../../../features/formularios-catalogos.md), [personas](../../../../features/formularios-personas.md), [diseño](../../../../features/formularios-diseno.md), [respuestas](../../../../features/formularios-respuestas.md), [reglas](../../../../features/formularios-reglas.md) y [documentos](../../../../features/formularios-documentos.md). En el front, `docs/rules/pantallas-y-ui.md`, `paginado-y-listados.md` y `responsive.md`.

## Qué se construye

La adopción de las 97 parejas en las pantallas actuales. Casi todo es visual y usa dos piezas que ya tienen Usuarios y WhatsApp:

- **Banda.** `Page` con `cover`: ícono de la sección, título, resumen y la acción principal.
- **Lista compacta.** `CompactIdentity`, `CompactPhoneRow` y `QuickDetail`: ícono, nombre y un dato. El nombre abre una consulta breve y ⋮ tiene las acciones. El ejemplo es `ContactsPage.tsx` de WhatsApp.

Hay seis cosas nuevas para la persona:

- importar opciones desde el celular;
- probar un cálculo con valores de ejemplo;
- copiar o dar de baja un formulario desde su editor;
- dar de baja o reactivar un catálogo desde la lista;
- filtrar la biblioteca por categoría;
- publicar, retirar y administrar categorías oficiales desde el celular.

## Pantallas

Las fuentes están en la tabla G de `docs/design/estudio/V7A/README.md` del front. Si una pareja tiene dos, LC4 rige la lista compacta y V4 los demás estados.

| Estado en el código | Parejas | Cantidad |
|---|---|---|
| Cumplen | G010–G012, G014–G016, G019, G025–G027, G029–G031, G034, G037–G040, G042, G044, G046, G049, G050, G054, G055, G057–G059, G062–G064, G066–G068, G070–G073, G076–G078, G082–G087, G097 | 48 |
| Tienen trabajo | G001, G008, G009, G013, G017, G018, G020–G024, G028, G032, G036, G043, G045, G047, G048, G060, G061, G065, G069, G074, G075, G079–G081, G088, G089, G091–G093 | 32 |
| Bloqueadas | G002–G007, G033, G035, G041, G051–G053, G056, G090, G094–G096 | 17 |

«Cumplen» quiere decir que la tarea, los datos y los avisos están en el código. Se leyó, sin levantar la app.

### Lo que manda sobre el dibujo

- **Formularios (G001).** El lienzo muestra la carpeta. Hasta E26 va el estado, y la versión en uso queda en la consulta.
- **Editor (G024).** Banda con Vista oficial y Publicar. Salir y Guardar van al pie. Arriba, preguntas, obligatorias y prefijo. Las preguntas pasan a una lista numerada. A un lado, Configuración, Después de responder y Más acciones.
- **Pestañas de un formulario.** Diseño, Respuestas, Tablero, Reglas y Sugerencias llevan la misma banda.
- **Respuestas en el celular (G069).** Número y estado arriba, cliente e importe abajo. El importe es el primer cálculo visible. Si no hay, no se muestra nada. La tabla de escritorio queda igual.
- **Sugerencias (G032).** La conversación de ejemplo es una ilustración y no se programa.

### Diferencias con el lienzo

Se programan así y se avisan al usuario:

- **Tres cifras arriba de Respuestas.** Ya están en el Tablero y la planilla no las recibe. No se duplican.
- **⋮ en la fila de Respuestas, en el celular.** Sus dos opciones llevarían a la misma pantalla. Tocar la fila la abre.

## Contrato

Sin rutas, cuerpos, códigos ni permisos nuevos. El back no cambia.

- La baja de un catálogo usa el `PUT` que ya existe. La fila no trae la versión: se lee el catálogo antes de confirmar y se manda esa.
- El filtro de la biblioteca usa `CategoryId` y la ruta de categorías de la organización.
- Los temas, los datos de las personas y las categorías oficiales no tienen lectura individual. La consulta vuelve a leer la página de la lista y busca el elemento.
- Un caso del Asistente es parte del borrador. Su consulta muestra lo que está en pantalla.
- Publicar, retirar y cambiar categorías ya piden motivo e identidad reciente. El celular usa los mismos diálogos.
- «Probar cálculo» usa `evaluateFormula`, que ya existe, y no guarda nada.

## Matriz por operación

| Acción y acceso | Autoridad | Control | Aceptación |
|---|---|---|---|
| Ver y administrar formularios | `forms.read`, `forms.manage` y `forms.publish` según la acción | La consulta breve sale solo con `forms.read`. Las otras tres vistas conservan su enlace directo | Quien solo carga o solo ve respuestas no pide el diseño |
| Copiar y dar de baja desde el editor | Copiar, `forms.manage`. Dar de baja, `forms.publish` | Con cambios sin guardar, Copiar dice el motivo. Usa los diálogos actuales | Permiso retirado con el diálogo abierto |
| Administrar catálogos | `formcatalogs.read` y `formcatalogs.manage`. «Ver usos», `forms.read` | Leer la versión antes de la baja. Importar pide guardar primero | Otra persona cambió el catálogo |
| Datos de las personas | `formpersondata.manage`. Personas suma `users.read` y la ficha del usuario, `users.manage` | La pestaña Personas aparece solo con lectura de usuarios | Dato en uso y límite alcanzado |
| Reglas, comprobante y sugerencias | `formrules.manage` y `formsuggestions.manage` | Una regla armada desde texto entra abierta y sin guardar | Salir con cambios y conflicto de edición |
| Usar la biblioteca y ver qué falta | `forms.manage`. Lo que falta suma el módulo Asistente | Plantilla retirada y tema ya revisado | Filtrar, consultar, volver y conservar el filtro |
| Ver, cargar y aprobar respuestas | `formrecords.read`, `formrecords.create` y `formapprovals.decide` | En Mis respuestas no se muestra quién cargó ni quién decidió | Todo lo que sale de la fila sigue en la respuesta |
| Leer documentos | `formrecords.read` | La consulta es el panel actual | Lectura fallida, descartada y vuelta a abrir |
| Límites de archivos y lectura | Organización, `forms.read` y `forms.manage`. Plataforma, `platform.settings.manage` | Mostrar valor propio, máximo y efectivo. Al bajar un máximo, revisar antes y después | Valor fuera de rango y cambio de otra persona |
| Biblioteca oficial | `platform.formtemplates.manage` | Motivo e identidad en ambos tamaños | Cancelar la identidad conserva lo escrito |
| Asistentes, casos y preguntas | `whatsapp.manage` | El asistente principal no se da de baja | Asistente con equipos y tema descartado |

## Datos

Sin tablas ni columnas nuevas. Lo que sale de una fila queda en la consulta o en la ficha. Distinguir cero de «sin dato». Al sacar columnas, «Ordenar por» conserva la lista completa.

## Pasos

El reparto por archivos está en el [plan](plan.md#front). En cada tarea:

1. Entrar con su permiso. Comprobar banda, pestañas y acción principal.
2. Buscar, filtrar, abrir desde el nombre y volver con el mismo foco y los mismos filtros.
3. En los editores, escribir, cambiar de pestaña, salir sin guardar y resolver un conflicto.
4. Probar vacío, error, texto largo, permiso retirado y doble toque.

## Aceptación de contrato

### V7G-01 · Baja de un catálogo desde la lista

**Cambio.** Agregado

**Prueba.** Con la lista abierta, cambiar el catálogo desde otra sesión y darlo de baja desde ⋮.

**Resultado exigido.** La baja usa la versión recién leída. Si el catálogo cambia entre esa lectura y la confirmación, avisa, no pisa nada y la lista se relee.

### V7G-02 · Editor sin pérdida de cambios

**Cambio.** Modificado

**Prueba.** En el editor de un catálogo y en el de un formulario, escribir, pasar por las pestañas de esa pantalla y volver.

**Resultado exigido.** Lo escrito sigue. Al salir sin guardar aparece el aviso.

### V7G-03 · Importar desde el celular

**Cambio.** Agregado

**Prueba.** A 390 px, importar opciones con altas, bajas y un error.

**Resultado exigido.** Se revisa antes de aplicar, igual que en escritorio.

### V7G-04 · Probar un cálculo

**Cambio.** Agregado

**Prueba.** Cargar valores de ejemplo, dejar uno vacío y cambiar la fórmula.

**Resultado exigido.** El resultado coincide con el de la carga real y el borrador no cambia.

### V7G-05 · Publicar una plantilla oficial desde el celular

**Cambio.** Modificado

**Prueba.** A 390 px, publicar, cancelar la identidad y repetir.

**Resultado exigido.** El motivo escrito se conserva, se publica una sola vez y el borrador sigue sin poder editarse.

### V7G-06 · Ancho de 768 px

**Cambio.** Modificado

**Prueba.** Abrir el editor y el Tablero a 768 px, con el menú desplegado y el panel abierto y cerrado.

**Resultado exigido.** Nada queda cortado y la página no se desplaza de costado.

## Acciones del asistente

Sin acciones, reportes ni herramientas MCP nuevas. Las propuestas actuales abren los mismos diálogos y piden confirmación.

## Qué verificar al arrancar

- Que nadie tenga reservados los archivos del bloque.
- La causa del corte del editor a 768 px. Pide 597 px y hay 392 con el panel abierto. La causa probable es la fila de botones de la cabecera, sin confirmar en pantalla.
- El corte del Tablero a 768 px, que sale de leer las clases.
- V7F nombra «Preguntas sin respuesta» en su F5. La toma V7G.

## Fuera de esta etapa

| Parejas | Motivo |
|---|---|
| G002–G007 | Las carpetas esperan [E26](../../../formularios/etapas/26-carpetas/spec.md). La API no tiene rutas de carpetas |
| G041, G051–G053 | La modalidad y la carga conversacional de la decisión 317 no están programadas |
| G035, G056 | En el celular son pantallas de WhatsApp. La parte interna ya cumple |
| G090, G094–G096 | Solo en el celular: crear y guardar el borrador oficial todavía no reciben el motivo. En escritorio funcionan |
| G033 | «Probar lectura» con un documento de muestra necesita back y consume IA. El resto ya está. Se recomienda un ticket aparte, salvo que el usuario la pida ahora |

G016 y G083 eran parciales en V7A y ya están resueltas en el código.

## Cómo se cierra

Las tareas integradas, el manual al día y una sola verificación visual completa al final.
