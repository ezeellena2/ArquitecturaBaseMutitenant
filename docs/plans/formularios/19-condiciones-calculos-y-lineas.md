# E19 · Condiciones, cálculos y líneas (spec)

**Estado:** cerrado · verificada · spec de la etapa 19 del bloque (decisiones 53, 54, 78, 146, 168, 177, 178, 204, 206, 227, 232, 233, 235, 287 y 315), con el [formato](plantilla.md) de las etapas. De ArquitecturaBase se toman el cálculo en el bloque y su redondeo, no sus operaciones fijas (232 y 233). El bloque es lo que allá llaman «Renglones en los formularios». K2 validó y publicó siete Flows estáticos con la cuenta de prueba de Meta.

**Partes.** Esta spec no entra en un solo archivo, así que sigue en otro, con las mismas secciones. Lo que no está en la tabla está acá.

| Secciones | Archivo |
| --- | --- |
| Contrato, Datos, Pasos, los textos del bloque y «Lo que puede salir mal» | [contrato, datos y pasos](19-parte-contrato-datos-y-pasos.md) |

## Qué leer

Antes de empezar, en este orden:

1. **Lo anterior:** la [spec de la E14](14-formularios.md): T9, T11, T13, T24, §3, §6.7 y §14; la [E15](15-respuestas.md): filtros, valores, Excel, tablero y [cómo se lee una respuesta](15-parte-datos-y-contrato.md#cómo-se-lee-una-respuesta-263-266-y-269); la [E16](16-datos-de-las-personas.md): filtros por destinatario y avisos; la [E18](18-fotos-y-documentos.md): `Photo` y `Document` y su pantalla propia; la [E12](12-catalogos.md): C5, y la [E13](13-campos.md): tipos de campo.
2. **Decisiones** de la hoja de ruta: 35, 43, 53, 54, 78, 146, 157, 162, 168, 174, 177, 178, 204, 206, 207 (el número que se escribe), 226, 227, 229, 232, 233, 235, 262 (una sola pieza para elegir), 263 (nada debajo de otro dato), 264 (el orden de las tablas), 266 (la respuesta se lee como el formulario), 269 (los principios del traspaso 17), 287 (los tableros v189) y 315 («Mostrar si» sobre Foto o Documento).
3. **Fichas:**

   | Ficha | Por qué acá |
   | --- | --- |
   | [numeros-y-moneda](../../rules/numeros-y-moneda.md) | `decimal`, `Money`, los decimales de cada moneda y la excepción de los cálculos, que redondean al par (232) |
   | [datos-de-referencia](../../rules/datos-de-referencia.md) | la moneda de un cálculo, nunca una lista en el código |
   | [validacion](../../rules/validacion.md) y [result-y-errores](../../rules/result-y-errores.md) | los errores de cada pregunta |
   | [persistencia-ef](../../rules/persistencia-ef.md) y [multitenancy](../../rules/multitenancy.md) | la tabla nueva y las columnas |
   | [api-http](../../rules/api-http.md) | las rutas que cambian y sus ejemplos |
   | [logs](../../rules/logs.md) | ni fórmulas con datos ni valores en los logs |
   | [textos-y-traducciones](../../rules/textos-y-traducciones.md) | «No se mostró», «ítem» y las palabras del editor, en es y en |
   | [tests](../../rules/tests.md) | qué lleva test y dónde va |

4. **Código para copiar:** la columna «Copia de» de los [pasos](19-parte-contrato-datos-y-pasos.md#pasos).
5. **Referencia de producto,** solo para leer: en ArquitecturaBase, el traspaso 12 (`git show 022f3686:docs/plans/2026-11-11-traspaso-multitenant-renglones.md`) y, en `docs/features/formularios.md`, que manda sobre él, las tres secciones «El bloque de renglones…» y «Cálculos»; en `ArquitecturaBaseFront`, `docs/design/renglones-en-formularios.md`. Mandan esta spec y las reglas y los diseños de este proyecto (108). La referencia de los Flows es la §14 de la E14.

## Qué se construye

**Preguntas condicionales:**
- una pregunta puede tener «Mostrar si», con hasta 10 condiciones unidas con «y», sobre preguntas anteriores: sí/no y elegir una (`in`), elegir varias (`anyOf`), número y fecha (`equals`, `gte`, `lte`), y respondida o no (`answered`, `unanswered`, también sobre Foto y Documento, 315). Es la gramática C5 de la E12 con la regla de la E15;
- en WhatsApp, la pregunta aparece o se oculta en vivo con el componente `If` **[Meta]**, armado según la [parte](19-parte-contrato-datos-y-pasos.md#contrato). Un título de sección se oculta con sus preguntas si todas comparten condición; si no, se ve siempre;
- **lo que el canal no pueda mostrar no se publica:** `Check` lo marca en su pregunta y nunca se manda sin la condición (un número, una fecha `gte`/`lte`, elegir varias, una condición sobre Foto o Documento 315, varias opciones de un catálogo o más de tres condiciones en cadena). **«Mostrar si» no se achica por eso** (235 y 315): si el formulario va por WhatsApp, el editor avisa debajo de la condición con su motivo y publicar frena igual;
- **el servidor reevalúa al capturar y nunca confía en lo recibido:** evalúa en orden; una pregunta oculta cuenta como sin respuesta para las siguientes (solo cumple `unanswered`, y con otro operador las dependientes se ocultan en cadena), no guarda valor y «obligatoria» rige solo si se mostró;
- **«No se mostró»:** la respuesta guarda qué preguntas quedaron ocultas. En la planilla dice «No se mostró» (distinto de «Sin respuesta» y de «—»); en el detalle no se dibuja, como en WhatsApp (266): una zona vacía no se ve y «N de M respondidas» no la cuenta. Las condiciones suman `notShown` y `unanswered` lo incluye; la planilla no lo filtra aparte (143);
- una pregunta condicional de catálogo con un problema de oferta frena el envío igual, porque no se sabe antes si se va a mostrar.

**Cálculos:**
- un tipo «Cálculo», invisible en WhatsApp y fuera de sus topes;
- su fórmula combina números fijos, un número o cálculo anterior de la misma respuesta, un campo numérico de la opción elegida en un catálogo y la suma de una pregunta del bloque (también un cálculo del ítem);
- **puede ir dentro del bloque** (233): usa solo datos de su propio ítem (incluido el campo del catálogo elegido en él) y se evalúa por ítem («Importe = Cantidad × Precio»); afuera puede sumar esa pregunta («Total = suma de Importe»);
- **solo las cuatro operaciones** y paréntesis, con piezas en el editor y sin código;
- se calcula **al llegar la respuesta** con los valores sellados, en `decimal`, y **redondea al par** (`MidpointRounding.ToEven`, 232) a sus decimales (si es monto, fija moneda de los datos de referencia y usa sus decimales);
- **división por cero, dato faltante u oculto o desborde dejan el cálculo «Sin respuesta»,** sin frenar la captura. En una suma del bloque, un ítem sin dato no suma. Cada cálculo redondea por su lado y la suma acumula lo ya redondeado (2,205 → 2,20, y el total suma 2,20);
- el resultado queda guardado: editar después el catálogo o el formulario no lo altera;
- aparece en la tarjeta del chat, la planilla, el detalle, el Excel y el tablero como número filtrable y ordenable (264). En el detalle va en gris, de solo lectura, con la fórmula legible en su (i) («Cantidad × Producto · Precio», 266); un monto lleva su moneda y el tablero lo totaliza en ella.

**El bloque** (146, 177 y 178, que cambian la 54). Los textos, con su inglés, están en la [parte](19-parte-contrato-datos-y-pasos.md#los-textos-del-bloque):
- **«Agregar bloque»** va en la banda «Preguntas», al lado de «Agregar pregunta». Suma el bloque al final de la lista, abierto y con «Bloque» de nombre, con su ayuda, el mínimo y el máximo de ítems y su propio «Agregar pregunta». El mínimo va de 0 al máximo y el máximo llega hasta 100; uno nuevo arranca con 1 y 20, y con mínimo 0 es opcional. Con un bloque armado, el botón se apaga con «Ya hay un bloque.» en su tooltip, y «Tipo de respuesta» no lo ofrece;
- **en la lista,** el bloque es una pregunta más, con ↑ ↓ ✎ 🗑, con «Bloque» en su Tipo y «Sí» en Obligatoria si pide al menos un ítem; el rango, solo en Mínimo y Máximo de su ✎ (263 y 287). Debajo va el recuadro «Preguntas de cada ítem», con las suyas numeradas 5.1, 5.2… Quitarlo pide confirmar, porque se lleva sus preguntas: «¿Quitar el bloque?» (162);
- **«Se carga varias veces»,** una casilla debajo de «Obligatoria», con su (i), junta las preguntas marcadas en el bloque; si no hay uno, lo crea en el lugar de la primera, con «Bloque» de nombre. Desmarcar una la saca, y queda justo después del bloque. Una pregunta que ya existía pasa como pregunta nueva, con otra identidad: lo cargado antes conserva su columna, y publicar lo dice en «Pasan al bloque». En Foto, Documento y Elegir varias, que no entran, la casilla no aparece. En una pregunta con «Mostrar si» o con «Permitir elegir varias», sigue activa, y marcarla pregunta antes «¿Pasar «Monto» al bloque?», con «Se quitan sus condiciones.» o «Pasa a elegir una sola opción.», «Cancelar» y «Pasar al bloque» (162 y 195);
- **qué entra:** un bloque por formulario, sin bloques adentro, con texto corto y largo, número, fecha, sí o no, elegir una, propia o de un catálogo, y cálculo, con los datos de su ítem (233). En una pregunta del bloque, «Elegir varias», «Foto» y «Documento» aparecen apagadas en «Tipo de respuesta», y «Permitir elegir varias», en su casilla, cada una con su motivo en su tooltip (43). Sus preguntas cuentan para el tope del formulario, y el bloque mismo no; un bloque sin preguntas se guarda pero no se publica;
- **un catálogo del bloque filtra por quien lo recibe** (168), como una pregunta suelta de la E16: lleva sus filtros fijos y por destinatario, los avisos al publicar (157) y su oferta, una sola para todos los ítems y con el mismo tope;
- **en WhatsApp, una pantalla por ítem,** hasta 10 o el máximo si es menor, con el número en el título («Productos · ítem 2»). Con mínimo 0 abre una pantalla con el nombre del bloque y «¿Agregás un ítem?»; con 1 o más, no. Desde el mínimo, cada ítem termina con «¿Agregás otro ítem?» (sí/no); el último no pregunta y la flecha vuelve al anterior. El «No» y el último ítem llevan a lo que sigue; **si el bloque es lo último, llevan a una pantalla de cierre** (204) con el nombre del formulario, «Tocá «Enviar» para mandar el formulario.» (con el texto del botón final) y ese botón **[Meta]**;
- **el `routing_model`:** el Flow con bloque declara cada `navigate` con las dos ramas de cada `If`; sin bloque, sale como en la E18;
- **los topes de WhatsApp** (178): un mínimo > 10 frena al publicar («En WhatsApp se cargan hasta 10 ítems; el mínimo es 15.» e «Ir a la pregunta»); un máximo > 10 avisa sin frenar y la (i) del máximo indica el tope;
- **el tope de la respuesta:** al publicar se suma el peor caso de cada pregunta, una vez por ítem de WhatsApp con su clave `_r<n>` (hasta 4 bytes más). Con bloque rige el tope de 64 KiB (E18) al publicar y al recibir **[Meta]**;
- **lo que llega** de cada ítem, con sus claves, está en la [parte](19-parte-contrato-datos-y-pasos.md#contrato);
- **la captura entiende el bloque desde el primer día:** valida la cantidad contra mínimo, máximo y tope de WhatsApp, y cada ítem como preguntas sueltas (obligatorias, tipos, largos y oferta); luego evalúa los cálculos de cada ítem y los de afuera. Un ítem vacío cuenta y se guarda (cantidad en la fila del bloque y posición por valor). Los catálogos se sellan igual que afuera. En la tarjeta del chat, ítems ilegibles quedan «no se pudo guardar» con motivo, y «no reconocida» queda solo para lo ajeno a un envío;
- **en la tarjeta del chat,** el nombre del bloque y un ítem numerado por línea con valores separados por « · » sin los vacíos («1. Caño de 1/2 pulgada · 10»);
- **en la planilla,** una fila por respuesta: la columna del bloque dice «3 ítems» o «1 ítem», sin valores ni subtítulos (se ven en el detalle, 206 y 263), no ordena (264) y antes del bloque muestra «—»;
- **en «Filtros»,** el bloque encabeza sus preguntas con sangría y «En algún ítem de Productos» en gris: varias del mismo bloque exigen un mismo ítem que las cumpla todas, también en conteos. La búsqueda incluye textos largos de ítems y el total cuenta respuestas;
- **en la respuesta** (266), el bloque ocupa todo el renglón de su zona con su tabla (número sin encabezado, una columna por pregunta, datos de catálogo «Pregunta · Dato» y cálculos del ítem en gris), sin ordenar (264) y «Sin respuesta» sin ítems; en vista rápida y teléfono, un recuadro por ítem («Ítem 2», 263) sin scroll horizontal;
- **en el Excel** (227), una sola hoja «Respuestas» con una fila por ítem (repite la respuesta y ubica «Ítem» y sus preguntas en el lugar del bloque; sin ítems deja «Ítem» vacío y sin bloque en esa versión, «—»);
- **el diálogo de exportar** (226) suma «Filas» en la pieza (262): «Una por ítem de Productos» o «Una por respuesta» (sin columnas de ítem), y el chip dice «Estado: Dañado (en algún ítem de Productos)»;
- **el tope del Excel:** 10.000 respuestas y 100.000 filas contadas antes de escribir (`TooManyRows`).

**Copiar un formulario** copia las condiciones, los cálculos y el bloque: el borrador va con sus identidades, y no hay nada que traducir.

**Al editar:**
- el borrador se guarda incompleto, como siempre. **Una referencia rota,** a una pregunta quitada, que ahora va después o que cambió de tipo, se guarda y frena al publicar, con «Ir a la pregunta»;
- la pieza para elegir (262) de cada condición y de cada dato de la fórmula ofrece solo las preguntas anteriores que sirven;
- el front avisa lo que ve, pero no tapa al servidor: la comprobación que vale es la de publicar.

## Pantallas

Redibujados y aprobados en el lienzo v189 (vigente v192, decisión 287), con el recorrido guiado `un-pedido-con-renglones`. El ejemplo es «Pedido de materiales», con el bloque «Productos». Muestran solo lo que existe hasta acá (78).

| Tablero | Qué muestra |
| --- | --- |
| `FRM-Editor-Condiciones` y `M-FRM-Editor-Condiciones` | «Mostrar si» en una pregunta, con el aviso de lo que WhatsApp no muestra, y el teléfono al costado, con la pregunta que aparece |
| `FRM-Editor-Calculo` y `M-FRM-Editor-Calculo` | la pregunta «Cálculo»: las piezas de la fórmula, la moneda, los decimales y el cálculo de un ítem |
| `FRM-Editor-Lineas` y `M-FRM-Editor-Lineas` | el bloque: «Agregar bloque», «Se carga varias veces», el mínimo y el máximo, un catálogo con sus filtros, quitarlo y, en el teléfono, una pantalla por ítem y la de cierre |
| `FRM-Respuestas-19` y `M-FRM-Respuestas-19` | la planilla, con «No se mostró», el cálculo, que ordena, y «3 ítems», que no (264), y en «Filtros» las preguntas del bloque |
| `FRM-Respuestas-Exportar-19` | el diálogo de exportar, con «Filas» y el chip de una pregunta del bloque |
| `FRM-Respuesta-19` y `M-FRM-Respuesta-19` | la respuesta como el formulario (266): sin lo oculto, los cálculos en gris y el bloque en su tabla, y en el teléfono, un recuadro por ítem |
| `WA-Chats-Respuesta-19` y `M-WA-Conversacion-Respuesta-19` | la tarjeta, con un ítem por línea y el total |
| `FRM-Tablero-19` y `M-FRM-Tablero-19` | el tablero, con un monto y su moneda |
| `FRM-Publicar-19` | una condición que WhatsApp no puede mostrar, más de 50 componentes, «Pasan al bloque», el bloque sin preguntas, un máximo de más de 10 que avisa y un mínimo de más de 10 que frena |

**Estados que se dibujan:**
- **Editor:** una condición con cada tipo de pregunta; una fórmula incompleta, con el motivo debajo de su pregunta; una referencia rota; el contador de componentes cerca de 50; sin preguntas anteriores que sirvan; el bloque recién agregado, uno con mínimo 0 y «Agregar bloque» apagado;
- **Publicar:** problemas por pregunta, con «Ir a la pregunta»;
- **Planilla y detalle:** una respuesta con una pregunta oculta, un cálculo que quedó «Sin respuesta» y una respuesta de antes del bloque.

**«Mostrar si»:** va en la pregunta abierta, en su caja: Pregunta, Condición y Valor, en la pieza (262) salvo un número o una fecha, que se escriben; el tacho, y «Agregar condición». Sin preguntas anteriores que sirvan, «Agregar condición» queda grisado, con el motivo en su tooltip. Una referencia rota queda en rojo, con el motivo debajo, y la pregunta dice «Corregir».

**La fórmula:** piezas en una caja, con «Agregar dato ▾» (un número, una pregunta, un campo del catálogo o la suma de una pregunta del bloque) y + − × ÷ ( ). La pregunta, el campo, la suma y la moneda se eligen en la pieza (262), sin diálogo. En un cálculo del bloque, «Agregar dato ▾» ofrece solo lo de su ítem, sin la suma. «Es un monto», una casilla, pide la moneda, y los decimales salen de ella. Un número que se escribe, acá o en una condición, se lee con `parseDecimalText` (E12 y 207), con los dígitos de su pregunta (T9): «1.500» marca `numberAmbiguous` en su campo.

**El bloque en el editor:** un recuadro en la lista de preguntas, con las suyas adentro, ↑ ↓ ✎ 🗑 en cada una y su propio «Agregar pregunta» en la banda «Preguntas de cada ítem». El ✎ del bloque edita el nombre, la ayuda y, bajo «Ítems», el mínimo y el máximo, y con el bloque abierto el teléfono al costado muestra la pantalla de un ítem. Cerca de 50 componentes en una pantalla, se lee «46 de 50 componentes».

**Mandan sobre esta spec en:** las fichas del front: un dato por celda, y un monto con su moneda.

**Valen las de toda la app** (160 a 164, 173 a 175, 180, 261 a 264 y 269).

## Qué verificar al arrancar

| Marca | Qué hay que confirmar | Qué asume esta spec |
| --- | --- | --- |
| [Meta] | `If` y su expresión, antes de B4: comparar un `Dropdown`, `CheckboxGroup`, un número en `TextInput` y una fecha, entre pantallas, y dónde se admite. Allá (2026-11-11): una comparación por `If`, sin `&&` ni `\|\|`; hasta tres `If` anidados, y un control nunca en dos ramas. `PhotoPicker` y `DocumentPicker` entregan arreglos, no texto. | Lo que no se pueda, `Check` lo frena al publicar (también `answered`/`unanswered` sobre Foto o Documento: `ConditionNotSupported`, `file`, 315). |
| [Meta] | Una pregunta de archivo con «Mostrar si» sobre una pregunta anterior soportada, en su propia pantalla. | La pantalla anterior la saltea con un `If` de un `Footer` por rama (K2); si esa anterior ya ramifica, frena con `ConditionNotSupported` (`file`). |
| [Meta] | Una pantalla por ítem. Allá Meta aceptó con `routing_model` el bloque con preguntas después (6 y 7/11), pero rechazó el bloque al final (`INVALID_PROPERTY_VALUE`) hasta sumar la pantalla de cierre (9/11, traspaso 12 §4). | Se prueba acá en K2, y la respuesta grande con el número de una organización en la I1 (123). Alcanzan 10 ítems estáticos con un `Footer` por rama y el mismo `name`; **una pantalla que manda no navega en otra rama** (204). |
| Allá | Renglones, programado entero y probado con Meta el 9/11: el Excel en una hoja, con su tope; «En algún ítem de…», con todas las condiciones en el mismo ítem; el cálculo del ítem, y el PDF con el bloque, que suma la E21. | Se contrasta con el código de allá, y lo que allá cambió se adopta si no choca con las reglas de acá (126). |
| [E14] | El orden de la captura y `FormRecordValues`. | Se pueden sumar los pasos, y el texto sellado existe. |
| [E15] | La función de filtros, la lectura en memoria de qué versiones tienen cada pregunta y `Number`. | `notShown` entra en la misma función. |
| [E16] | Los filtros por destinatario y sus avisos. | Sirven igual para una pregunta del bloque (168). |
| [E18] | El perfil del Flow. | Este suma el siguiente. |
| Datos de referencia | Cómo se valida una moneda y sus decimales. | `ICurrencyCatalog` da los decimales. |

## Decisiones tomadas (no se vuelven a preguntar)

- **Un monto calculado se guarda en `NumberValue`,** con su `Currency`, y se lee como `Money`: es la columna de todos los números, y así se filtra y se ordena con la misma regla. Se redondea a los decimales de la moneda, y un monto de más de 13 dígitos enteros, el tope de un importe, cuenta como demasiado grande.
- **Las de la hoja de ruta que esta spec desarrolla:** una etapa propia, y los cálculos al llegar la respuesta, sin el total en WhatsApp (54); el bloque (146, 177 y 178) y su pantalla de cierre (204); su catálogo, por quien lo recibe (168); «3 ítems» (206); las de los traspasos 15 (227, 232, 233 y 235) y 17 (262 a 264 y 266), y «Mostrar si» sobre Foto o Documento (315).
- **«Ítem» en todo texto que ve el usuario** (177): el código y los documentos siguen diciendo `rows`.
- **Genérico:** ninguna fórmula ni bloque va escrito en el código.

## Acciones del asistente

**Ninguna** (268 y [ADR 0068](../../decisions/0068-acciones-del-asistente.md)): el editor arma una definición entera, que sigue con su propuesta ([0057](../../decisions/0057-la-ia-propone-y-una-persona-crea.md)), y lo demás solo lee.

## Fuera de esta etapa

- Más de un bloque, bloques dentro de un bloque y condiciones dentro de un bloque.
- Fotos o documentos en un ítem, ordenar por el bloque, condiciones sobre todos los ítems o su cantidad, duplicar un ítem, importar ítems desde un Excel y la lista de lo cargado antes de enviar por WhatsApp.
- Mostrar el total en WhatsApp antes de enviar.
- Funciones más allá de las cuatro operaciones y la suma de una pregunta del bloque.
- Lo que suman las etapas siguientes: la carga del bloque desde la web, con «Agregar ítem»; la (i) del máximo con lo que hace la app, y «Pasar a «Solo en la app»» como salida del freno de un mínimo de más de 10 en un formulario para empleados o para los dos (E20 y 229); el PDF con el bloque entero y «Algún ítem de…» en las reglas (E21).
- Una lista dependiente dentro del bloque y elegir primero por un campo: quedan para después de la E25 (191).

## Cómo se cierra

### Código listo el 2026-12-10

| Comprobación | Resultado |
|---|---|
| Contrato | El OpenAPI regenerado y el publicado coinciden. El front valida 404 ejemplos. Los siete Flows de K2 se publicaron con la cuenta de prueba de Meta. |
| Back | Build sin advertencias. Dominio 715/715. Se resolvieron los fallos de Aplicación (1.772/1.774 en la pasada general) y Arquitectura (733/736). Pasaron 28 comprobaciones dirigidas de contrato, errores, moneda, retiro de módulos y transacciones. |
| Integración | 3.377/3.383 en la pasada general. La repetición aislada pasó los cinco casos de tiempo y señal. Dos pruebas dirigidas de PostgreSQL verifican publicación con fórmulas de catálogo y condiciones sobre opciones. Sigue abierta la [guarda histórica de etiquetas de Wolverine](../../backlog.md#verificación-de-kan-341). |
| Front | Build, TypeScript y lint aprobados. Pasaron 5.048 de 5.085 en la pasada general. Se repitieron con éxito los 33 casos funcionales y se corrigieron las cuatro guardas restantes con pruebas dirigidas. |
| Revisión | Incluyó visibilidad, cálculo, edición concurrente, captura, rendimiento, permisos vigentes, reportes, exportación y compatibilidad de despliegue. |

### Verificación operativa del 2026-12-10

| Comprobación | Resultado |
|---|---|
| Build y contrato | Back sin advertencias, OpenAPI idéntico al publicado, 404 ejemplos validados y 38 comprobaciones de etapas cerradas. |
| E2E | API, PostgreSQL y Chromium con Meta simulado. Publicación, recepción con tres ítems, monto oculto, total de 110 ARS, una fila por ítem en el Excel, copia del borrador y las tres salidas del bloque al final. |
| Galería | 86 comparaciones de escritorio y teléfono contra los tableros aprobados. Detalle y chat comprobados a 320 px, sin desplazamiento horizontal. WhatsApp abre las respuestas completas en una hoja móvil y omite la pregunta oculta, como indica la spec. Los selectores de pregunta y de suma muestran la etiqueta de cada opción en una línea. |
| Recorrido | 14/14 pasos aprobados a 1440 y 390 px, con el entorno apagado al terminar. |

En la I1 de la E10 se abre cada variante en un celular con Meta y el número de una organización de prueba:
1. «Monto» aparece solo si «¿Se concretó la venta?» es Sí; con No, la respuesta llega sin monto.
2. Un pedido con 3 ítems (producto del catálogo y cantidad), con el «Importe» de cada ítem, Cantidad × el precio del catálogo, y el «Total» que suma los importes, en la tarjeta del chat.
3. Un pedido con un ítem y «No» en «¿Agregás otro ítem?», y un bloque con mínimo 0 y «No» en «¿Agregás un ítem?»: los dos llegan enteros, sin cortar el formulario.
4. Un formulario con el bloque al final se publica sin `validation_errors`, y con «No» y con el último ítem pasa a la pantalla de cierre y llega entero.
5. Las respuestas en la planilla, el detalle y el Excel: «No se mostró», «3 ítems», el importe de cada ítem, una fila por ítem en el Excel y el total.

## Requisitos previos

- La E18 cerrada.
- La validación con Meta en el Flow Builder del componente `If`, de una pantalla por ítem, del bloque al final con su pantalla de cierre y del salto condicional de una pantalla de archivo (K2, antes de B4); la respuesta real de unos 40 KB desde un teléfono queda para la I1 (123).

## En el multitenant

- **Datos de la organización:** `FormRecordRowValues` y las columnas nuevas son `ITenantOwned`, con RLS.
- **Workers:** no hay; el cálculo corre en la captura.
- **Feature `forms`:** las rutas llevan `[FeatureGate("forms")]`.
- **Permisos:** los de la E14 y `formrecords.export` de la E15, sin permisos nuevos.
- **Topes:** los de esta etapa (10 condiciones, 100 ítems, 10 por WhatsApp y 100.000 filas) son de capacidad o de Meta y quedan en el código (270).
- **Cuotas:** las rutas cuentan en las cuotas generales.
