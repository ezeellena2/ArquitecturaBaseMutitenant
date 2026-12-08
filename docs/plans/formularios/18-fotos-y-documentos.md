# E18 · Fotos y documentos (spec)

**Estado:** pendiente · spec de la etapa 18 del bloque (decisiones 34, 48 y 78), con el [formato](plantilla.md) de las etapas. Corresponde a la etapa 2B de ArquitecturaBase, cerrada con Meta y Azure reales, más los archivos del chat, que allá no existen. Contrastada con el código el 2026-12-07, en su [plan](../2026-11-08-etapa-18-fotos-y-documentos.md), que suma B16 (300). **Rediseñada el 2026-12-07** sobre la pieza de archivos del núcleo ([0075](../../decisions/0075-archivos-en-el-nucleo.md)), y espera la base de mensajería y trabajos programados, con Wolverine y Hangfire (310; ver Requisitos previos).

**Partes.** Esta spec no entra en un solo archivo, así que sigue en otro, con las mismas secciones. Lo que no está en la tabla está acá.

| Secciones | Archivo |
| --- | --- |
| Contrato, Datos y Pasos | [contrato, datos y pasos](18-parte-contrato-datos-y-pasos.md) |

## Qué leer

Antes de empezar, en este orden:

1. **Lo anterior:** la [spec de la E14](14-formularios.md): T5, T21, la §6, puntos 6 a 8, la §14 y la §16; la [E15](15-respuestas.md): columnas, filtros, Excel y detalle, y [cómo se lee una respuesta](15-parte-datos-y-contrato.md#cómo-se-lee-una-respuesta-263-266-y-269); y la [E17](17-ciclo-de-vida.md): copiar.
2. **Decisiones** de la hoja de ruta: 23, 35, 42, 43, 48, 78, 133, 262 (una sola pieza para elegir), 263 (nada debajo de otro dato), 264 (el orden de las tablas), 266 (la respuesta se lee como el formulario), 269 (los principios del traspaso 17), 270 (ninguna regla de negocio fija en el código) y 272 (los chats de WhatsApp, a 90 días). De [WhatsApp](../../features/whatsapp.md#decisiones-del-usuario-e11): D7.
3. **Fichas:**

   | Ficha | Por qué acá |
   | --- | --- |
   | [archivos](../../rules/archivos.md) y [0075](../../decisions/0075-archivos-en-el-nucleo.md) | un archivo vive solo en `StoredFiles`: cada módulo declara su uso, entra por un solo camino, guarda el vínculo y libera |
   | [guardado](../../rules/guardado.md) | subir y bajar van fuera de la UoW; confirmar, después del commit |
   | [concurrencia](../../rules/concurrencia.md) | la Configuración de Formularios, con su revisión y el 409 (270), y la red de seguridad, una vez entre copias |
   | [modulos](../../rules/modulos.md) | Forms y WhatsApp, por puertos neutrales |
   | [idempotencia](../../rules/idempotencia.md) | adjuntar es un archivo: modo durable |
   | [persistencia-ef](../../rules/persistencia-ef.md) y [multitenancy](../../rules/multitenancy.md) | las tablas nuevas, y las claves de los archivos sin organización |
   | [api-http](../../rules/api-http.md) y [cuotas](../../rules/cuotas.md) | descargas por la Api; cuentan en las cuotas generales, y adjuntar toma su lugar antes de leer el archivo |
   | [logs](../../rules/logs.md) y [datos-personales](../../rules/datos-personales.md) | nombres y contenidos nunca van a logs, a la lista de chats ni a los avisos |
   | [textos-libres](../../rules/textos-libres.md) y [textos-y-traducciones](../../rules/textos-y-traducciones.md) | los nombres se guardan como llegan |
   | [tests](../../rules/tests.md) | qué lleva test y dónde va |
   | [0068](../../decisions/0068-acciones-del-asistente.md) y su [receta](../../guides/agregar-una-accion-al-asistente.md) | las acciones del asistente de la Configuración de Formularios |

4. **Código para copiar:** la columna «Copia de» de los [pasos](18-parte-contrato-datos-y-pasos.md#pasos).
5. **Referencia de producto,** solo para leer: en el traspaso del 17/10, retirado el 2026-11-08 (`git show e9f1a599:docs/plans/2026-10-17-formularios-traspaso/`), el anexo C, «Etapa 2B» y §3.6, el anexo B, «Etapa 2B», y el anexo D (F1 a F5).

## Qué se construye

**Las preguntas:**
- **Foto:** «Cámara o galería» o «Solo cámara», en la pieza (262). **Documento:** PDF, Excel, Word, JPEG y PNG, sin elegir (133);
- mínimo y máximo por pregunta. Obligatoria quiere decir mínimo 1;
- el borrador se guarda igual, y no se publica si la suma de los máximos pasa de 10 o no hay almacenamiento. Sin almacenamiento, los tipos se ven grisados, con el motivo en su tooltip;
- **tope por archivo** (270): «Tamaño máximo de un archivo», de la Configuración de Formularios (abajo). Publicar lo sella en la versión, y la versión publicada conserva el suyo aunque la configuración cambie. La (i) de «Cuántas fotos» y «Cuántos documentos» dice el vigente, con el número como parámetro. Hasta 10 archivos y 100 MiB por respuesta, por el tope de Meta, que queda en el código;
- copiar un formulario copia estas preguntas como cualquier otra.

**La Configuración de Formularios** (270) nace acá, como la del Asistente: una página del módulo para la organización, que lee quien tiene `forms.read` y cambia quien tiene `forms.manage` (286), y otra para la plataforma, con `platform.settings.manage`. Por ahora tiene un solo valor, «Tamaño máximo de un archivo», en MB, con su (i): en la organización, de 1 a 25 y 25 por defecto, nunca más que el tope de la organización, que la página dice. Ese tope lo da el resolvedor de topes de las Costuras de módulos ([0069](../../decisions/0069-modulos-y-suscripciones.md)): Formularios lo declara con su máximo de la plataforma (de 1 a 25, 25 por defecto) y lo lee por él. Cada una con su revisión y el 409, y se lee de la base en cada uso. Si la plataforma baja su máximo, vale el menor de los dos, sin tocar lo guardado.

**El Flow:** `PhotoPicker` y `DocumentPicker`, una pregunta de archivo por pantalla, con un perfil nuevo. Su etiqueta admite 80 caracteres, y su ayuda, 300. Los IDs de pantalla son solo letras y guiones bajos. Cada selector lleva el tope por archivo sellado en la versión (`max-file-size-kb`), así el celular lo dice al elegir (270). Las opciones de catálogo que viajan en `data` llegan a la pantalla que las usa, aunque el Flow tenga varias **[Meta]**.

**El tope de la respuesta** sube de 16 a 64 KiB en un formulario con una pregunta de archivo, como `MaxMediaResponseJsonBytes` de allá. Al publicar, cada pregunta de archivo suma al peor caso 2 bytes más 2048 por archivo de su máximo; al recibir, una respuesta que trae archivos se acepta hasta 64 KiB, y el mensaje entrante la guarda cifrada hasta 96 KiB. Sin archivos, todo sigue como en la E14.

**Responder con archivos:**
- WhatsApp baja cada archivo de la API de medios con el token de la organización, solo por HTTPS, desde hosts de Meta y sin redirecciones;
- pasa cada archivo por el camino de entrada de la pieza de archivos (abajo), que verifica hash, tamaño y tipo real, con las dimensiones antes de decodificar, lo guarda y arma la miniatura de una foto, sin tocar la base;
- le pasa a Forms los archivos verificados en la captura. Forms los agrega a `StoredFiles` con su vínculo, en la misma transacción que la respuesta, y se confirman después del commit. **Nada queda a medias:** si algo falla, no hay respuesta ni número;
- tiene 90 s por captura y aguanta un día de caída de Meta (H11 de ArquitecturaBase): reintenta con esperas que crecen, desde 30 s y el doble cada vez, hasta una hora, y abandona solo con cinco fallas y el día cumplido. La captura sigue en la cola de entrada de hoy, extendida; lo que llega al chat con un archivo, en un mensaje de Wolverine, con la misma política. Si sigue fallando, o si no coinciden hash, tamaño o tipo, queda rechazada y visible, nombrando la pregunta, y se puede mandar de nuevo;
- cada intento sube de nuevo: lo que no quedó confirmado se borra enseguida o lo borra la red de seguridad de la pieza;
- **la respuesta que Meta no entrega** (300): un estado `failed` 131052 del wamid de un mensaje entrante se guarda como recibo y, en la misma transacción, encola el pedido. La app le reenvía a la persona cada formulario abierto que pide un archivo, del mismo remitente, con «No me llegó tu respuesta al formulario «X». Completalo de nuevo, por favor.», si ese remitente todavía puede mandarlo y la ventana de 24 horas sigue abierta. El reenvío no toma el chat y se ve como «Respuesta automática».

**La pieza de archivos** es del núcleo y la usan los dos módulos ([0075](../../decisions/0075-archivos-en-el-nucleo.md)):
- **un solo registro:** cada archivo es una fila de `StoredFiles`, o de `PlatformStoredFiles` en Plataforma, con su clave, su miniatura, su nombre cifrado como el contenido del chat ([0065](../../decisions/0065-contenido-del-chat-cifrado.md)), su tipo, su tamaño, su SHA-256 y sus medidas. El módulo guarda solo el vínculo, con su `FileId`;
- **cada uso se declara** con `IFileUseContributor`: sus tipos, de dónde sale su tope, si lleva miniatura y quién lo lee. Las respuestas de Formularios sellan el tope en la versión (270); el chat usa los topes de Meta para cada tipo;
- **un solo camino de entrada,** fuera de la UoW: cuenta los bytes y corta en el tope, verifica el contenido, deja el lugar del antivirus, guarda en streaming y arma la miniatura. El dueño lo agrega en su transacción y se confirma después del commit;
- **liberar es borrar:** quien quita el vínculo marca el archivo liberado y, en la misma transacción, encola su borrado por el outbox de Wolverine. El consumidor borra el original, la miniatura y la fila. Un trabajo recurrente de Hangfire, cada hora y una vez entre copias, es la red de seguridad: borra lo subido sin confirmar y vuelve a encolar lo liberado sin borrar.

**Verificar un archivo:**
- el tipo sale del contenido, nunca de la extensión ni de lo que declara Meta;
- se reconocen JPEG, PNG y WebP; PDF; Word, Excel y PowerPoint, viejos y OOXML; texto plano, en UTF-8 válido y sin NUL, y los audios y videos de Meta. Cada uso admite los suyos: una pregunta de documento, los de la 133, y el chat, los de abajo;
- **una foto se rechaza por su encabezado, antes de decodificar:** hasta 16.384 píxeles de lado y 32 Mi píxeles de área;
- un documento dañado o cifrado se rechaza. No se ejecuta ni se renderiza nada;
- **el nombre de descarga** lleva la extensión del tipo verificado y sin caracteres de formato, como U+202E;
- del proveedor no se confía en los tipos: el id de medio puede llegar como número, y se conserva como texto. Una opcional vacía llega omitida.

**Ver los archivos de una respuesta:**
- miniatura y original solo por la Api, por la pieza del núcleo y desde las rutas de siempre del módulo, con `formrecords.read` y pertenencia, con `no-store` y `nosniff`. El permiso se revisa antes y después de abrir el archivo. Perder el permiso cierra el visor;
- las fotos se ven en línea y el original se baja solo al abrir el visor. Los documentos siempre se descargan;
- si falta el archivo guardado, 404. Las miniaturas se piden solo si están a la vista.

**Lo que suma a las pantallas que ya existen:**
- **la planilla:** una columna por pregunta de archivo, con la primera miniatura y la cantidad, que abre el visor. Un documento dice su cantidad, «2 documentos», sin los tipos: una celda no resume (206). No ordena, porque tiene varios valores (264). No tienen filtro en la planilla (143); para las condiciones de las reglas, `answered` también cuenta un archivo;
- **la respuesta, como el formulario** (266): la vista rápida y la pantalla completa suman al final la zona «Fotos y documentos», sin una pestaña aparte. Cada pregunta de archivo es su control de solo lectura, a todo el renglón y con su etiqueta arriba: las miniaturas, que abren el visor, y cada documento con su nombre, que lo descarga, y su tamaño al lado, nunca debajo (263). Plegada, su banda dice cuántas se respondieron, como las demás. La actividad no suma renglones: los archivos llegan con la respuesta (267);
- **la pantalla completa** suma «Descargar ▾», con los documentos;
- **el Excel:** la cantidad y los nombres en la celda, sin los archivos;
- **la tarjeta del chat:** «Bajando los archivos» o «Reintentando», guardada, con miniaturas y «+N», o rechazada, con «Mandar de nuevo»;
- **el visor:** anterior, siguiente, tira de miniaturas y Descargar, y al pie la fecha de cada foto: la del mensaje en el chat y la de la respuesta en Formularios (O21 de ArquitecturaBase).

**Los archivos del chat** (48), en todos los chats de atención, de una organización y de Plataforma:
- **recibir:** las fotos, los audios, los documentos y los videos que llegan se bajan, se verifican igual y se ven y se descargan desde el chat. Es lo que la D7 de la E11 dejó para esta etapa. Un audio o un video dicen su tipo y su tamaño, y la duración la da el reproductor al cargarlo (312). Un sticker o una ubicación siguen diciendo solo su tipo;
- **un documento** se guarda si es de los que admite Meta: PDF, Word, Excel, PowerPoint o texto. Otro tipo queda como «Mandó un documento», sin descarga;
- **mandar:** el operador adjunta una foto, un documento, un audio o un video desde el compositor, con los topes de Meta para cada tipo y un texto opcional. Entra por el camino de la pieza, y la cola de salida de hoy lo sube a Meta y después lo manda. Solo dentro de las 24 horas, como el texto libre; fuera, siguen las plantillas;
- pide el mismo permiso que responder en esa bandeja. El archivo sigue la retención de los mensajes del chat (272): la purga del mensaje libera su archivo, y la cola lo borra;
- **no se confunde con un formulario:** los archivos de una respuesta siguen a la respuesta (23), no al chat.

**La pieza de archivos no cambia pantallas ni contrato:** cambian los datos, los trabajos de fondo y las piezas por dentro. Aparte, Diseño ajusta `FRM-Config-Plat` sin «Sin permiso» (311), `WA-Chats-Adjuntos` y su teléfono con la duración del reproductor (312) y «Vos: Documento» en la lista de chats, y dibuja `FilesUnavailable` en `FRM-Publicar-18` y «No pudimos bajar la foto» en los tableros de adjuntos.

## Pantallas

Aprobados y publicados en el lienzo v152, con el armado de ArquitecturaBase (133) y sus dos recorridos guiados, `fotos-y-documentos` y `archivos-en-el-chat`. Los archivos del chat no existen allá. Muestran solo lo que existe hasta acá (78). Con el traspaso 5, redibujados, aprobados y publicados en el lienzo v163: `FRM-Respuestas-18`, con su teléfono, con un solo «Filtros» en el que las fotos y los documentos no entran (143), y `FRM-Respuesta-18`, con su teléfono, y `FRM-Respuesta-Completa-18`, con el detalle alineado y la actividad en columnas fijas (139). Con el traspaso 10, redibujados, aprobados y publicados en el lienzo v168: `FRM-Respuesta-Completa-18` y `M-FRM-Respuesta-18`, con «Respuesta» y «Actividad» abiertas, sin plegar (163 y 164). Con el traspaso 18 se redibujaron los de la lista de abajo de la tabla, con su decisión.

| Tablero | Qué muestra |
| --- | --- |
| `FRM-Editor-18` y `M-FRM-Editor-18` | las preguntas de foto y documento, «Cuántas fotos» o «Cuántos documentos» con su (i), y «Sin almacenamiento» |
| `FRM-Config-Org`, `M-FRM-Config-Org` y `FRM-Config-Plat`, nuevos | la Configuración de Formularios de la organización, con «Tamaño máximo de un archivo», su (i) y el máximo de la plataforma, y la de la plataforma, con ese máximo (270) |
| `FRM-Publicar-18` | «Más de 10 archivos» |
| `WA-Chats-Respuesta-18` y `M-WA-Conversacion-Respuesta-18` | la tarjeta: bajando, reintentando, con fotos y un documento, muchas fotos y los dos rechazos |
| `WA-Chats-Visor` y `M-WA-Chats-Visor` | el visor: el título, en qué foto va, la tira de miniaturas y, al pie, el nombre, el tamaño y «Descargar», igual que en la planilla (194). Se redibuja: suma la fecha de la foto al pie (O21) |
| `FRM-Respuestas-18` y `M-FRM-Respuestas-18` | la planilla con la columna de archivos, que no ordena (264), el visor y la (i) de exportar, sin filtro de archivos (143) |
| `FRM-Respuesta-18` y `M-FRM-Respuesta-18` | la respuesta, con la zona «Fotos y documentos» al final y el visor (266) |
| `FRM-Respuesta-Completa-18` | la pantalla completa, con la zona «Fotos y documentos» y «Descargar ▾» |
| `FRM-Dar-De-Baja-18` | «Se conserva» suma las fotos y los documentos |
| `WA-Chats-Adjuntos` y `M-WA-Chats-Adjuntos` | los archivos del chat: lo que llega, antes de mandar, demasiado grande, enviando, enviado, no se pudo y fuera de las 24 horas |

**Se redibujaron con el traspaso 18, tanda 3** (262 a 264, 266 y 270):
- `FRM-Respuesta-18`, `M-FRM-Respuesta-18` y `FRM-Respuesta-Completa-18`: la respuesta como el formulario, con la zona «Fotos y documentos» al final y sin la pestaña «Fotos»; cada foto y cada documento en su control de solo lectura, el documento con su nombre y su tamaño al lado (263 y 266);
- `FRM-Respuestas-18` y `M-FRM-Respuestas-18`: la columna de archivos no ordena (264), y en el teléfono las fotos no van debajo de otro dato (263);
- `FRM-Editor-18` y `M-FRM-Editor-18`: el origen de la foto en la pieza (262), y la (i) de «Cuántas fotos» con el tope de la configuración (270);
- `WA-Chats-Visor` y `M-WA-Chats-Visor`: la fecha de cada foto al pie (O21);
- `WA-Chats-Adjuntos` y `M-WA-Chats-Adjuntos`: un archivo mandado «Sin confirmar», con su (i) y «Marcar como revisado», y «No se pudo mandar» con su motivo debajo (0066);
- `FRM-Config-Org`, su teléfono y `FRM-Config-Plat`, nuevos (270).

**Redibujados y aprobados el 2026-11-26** (lienzo v187; decisión 286). Los nuevos son `FRM-Config-Org`, `M-FRM-Config-Org` y `FRM-Config-Plat`.

**La planilla:** la foto dice su miniatura y «2 fotos», y el documento, «1 documento» (206). «Sin respuesta» si no se respondió y «—» si la pregunta no existía en esa versión. En el teléfono, la fila no la junta con otros datos: las fotos y los documentos se ven al abrir la respuesta (263). Las preguntas de archivo no aparecen en «Filtros» (143).

**El chat:** el clip va al lado de la nota interna. Abre «Mandar un archivo a …», con la vista del archivo, su nombre, su tamaño y «Texto», opcional. Si pasa el tope, lo dice debajo del archivo y «Enviar» queda grisado.

**Mandan sobre esta spec en:**
- **«Sin almacenamiento»:** Foto y Documento aparecen grisados, con el motivo en su tooltip (43), no ocultos, porque se resuelve conectando el almacenamiento.
- **«Más de 10 archivos»** es un problema de la comprobación al publicar, con el botón grisado.
- **«Un archivo no es lo que dice»** es el rechazo por tipo real, y «No se pudo bajar un archivo», el rechazo después de los reintentos. Los dos nombran la pregunta y ofrecen «Mandar de nuevo».
- **«Reintentando»** se ve mientras corren los reintentos, sin acción del operador.
- **Fuera de las 24 horas,** adjuntar queda grisado, con el motivo en su tooltip.
- **Un archivo que manda el operador** sigue la [0066](../../decisions/0066-lo-que-no-se-sabe-si-salio.md), como el texto: lo que no salió se reintenta solo, lo dudoso queda «Sin confirmar» hasta que lo revisa alguien que puede enviar en esa bandeja, y lo definitivo queda «No se pudo mandar», con su motivo debajo. Una falla al subirlo a Meta no llega al cliente: se reintenta como lo que no salió.
- **Valen las de toda la app** (160 a 164, 173 a 175, 180, 261 a 264 y 269): lo que carga no salta, decidir a propósito, ninguna elección se descarta en silencio, mucho texto con jerarquía, sin parecer plantilla y con la escala de ArquitecturaBase, el texto largo entero, el estado dicho una vez, lo que se elige en la pieza, toda columna con un dato ordena y ninguna fila lleva un botón con texto.

## Qué verificar al arrancar

| Marca | Qué hay que confirmar | Qué asume esta spec |
| --- | --- | --- |
| [E10] | El adaptador de nube de `IFileStore` y de `IFileStoreMaintenance`. | En desarrollo alcanza `LocalFileStore`; las claves son del almacenamiento y opacas, y el diario anota el dueño, con una sola categoría para todos los usos. |
| [Wolverine y Hangfire] | Cómo dejó la base un mensaje de Wolverine con su consumidor y su política de reintentos, el outbox en la UoW y un trabajo recurrente de Hangfire. | La E18 suma `DownloadChatMedia`, el borrado de archivos y la red de seguridad sobre esa base, sin `PeriodicWorker` nuevos ni columnas de turno o de reintento; la captura y la salida del chat siguen por donde van hoy. |
| [E10] | Cómo se sabe que no hay almacenamiento. | La capacidad `form-files` se apaga sin adaptador configurado. |
| [E14] | La fase de captura, la sesión, el presupuesto de 16 KiB y lo que guarda el mensaje entrante. | Se pueden sumar `Receiving` y el tope de 64 KiB con archivos, al publicar y al recibir, y la reserva de la cola, de 120 s, alcanza para los 90 s de una captura. |
| [E15] | Los nombres de las piezas de lectura y de la forma de solo lectura de una respuesta. | Los de la columna «Archivos», y `lib/recordForm.ts` admite una zona al final, después de las del autor. |
| [E11] | El mensaje `Media` del chat y el payload de `WhatsAppOutboundMessage`. | La entrada guarda el id de medio de Meta, que hoy descarta; el mensaje de salida lleva el `FileId`. |
| [Meta] | `PhotoPicker`, `DocumentPicker` y varias pantallas con `data`, sin endpoint. | Lo de la §14 de la E14, `${data.x}` llega a cada pantalla y `max-file-size-kb` admite de 1 a 25 MB. |
| [Meta] | Los topes de cada tipo y `POST {número}/media`, contra la documentación vigente. | Foto 5 MB, audio y video 16 MB, documento 100 MB. |
| Costuras | `ModuleLimitResolver` e `IModuleLimitContributor` ([0069](../../decisions/0069-modulos-y-suscripciones.md) §4): cada módulo declara sus topes y el resolvedor da el de cada organización. | El tamaño máximo de un archivo (`forms.maxFileMiB`) se declara en `FormsModuleLimitContributor`, que nace acá, y se lee por el resolvedor, nunca directo de la configuración de Plataforma; el valor de la organización se valida contra el tope que da. |

## Lo que ya se pagó allá (no repetir)

Cada punto lleva su test, escrito durante la etapa:
1. **Meta exige IDs de pantalla de solo letras y guiones bajos.**
2. **El id de medio puede llegar como número JSON,** y se conserva su texto, sin convertirlo.
3. **Meta omite la propiedad de una opcional vacía:** no manda `null`, `""` ni una lista vacía.
4. **Limpieza cuadrática:** consultar por página, nunca una consulta por archivo.
5. **Las dimensiones se miran antes de decodificar.**
6. **Una respuesta con archivo desde WhatsApp Web puede no llegar nunca** (O49): Meta manda en su lugar un `failed` 131052 con el wamid del mensaje entrante, algo que su documentación no cuenta. Sus logs duran menos que el recibo guardado.

## Decisiones tomadas (no se vuelven a preguntar)

- **Formatos de una pregunta:** sin CSV (Meta no lo admite), video ni comprimidos.
- **Nada a medias:** si un archivo no baja, o no coincide, la respuesta queda rechazada y visible.
- **Reintentos simples:** bajar de Meta y subir se pueden repetir, sin protocolo durable: la captura, con la cola de entrada de hoy, y lo que llega al chat, con la política de Wolverine, sin columnas propias de turno ni de reintento. Meta guarda los archivos hasta 20 días.
- **Los archivos siguen a la respuesta,** sin plazo mientras exista la organización (23).
- **Sin clave determinística:** el almacenamiento elige la clave, y la red de seguridad, con el diario de `IFileStoreMaintenance`, cierra lo que quedó sin confirmar.
- **Un solo archivo por mensaje** en el chat, como en Meta.
- **Del traspaso 18:** la respuesta se lee como el formulario, con «Fotos y documentos» al final (266), y el tope por archivo sale de la Configuración de Formularios (270).
- **Del traspaso 19:** la respuesta que Meta no entrega se vuelve a pedir (300).
- **Del 2026-12-07:** un archivo vive solo en `StoredFiles` y cada módulo guarda su vínculo ([0075](../../decisions/0075-archivos-en-el-nucleo.md)), y la etapa nace sobre la base de Wolverine y Hangfire (310). Diseño ajusta los tableros de la 311 y la 312.

## Acciones del asistente

`forms.settings.edit@1`, la Configuración de Formularios de la organización (B15 de la parte; [0068](../../decisions/0068-acciones-del-asistente.md)). La de Plataforma no se declara, porque Plataforma todavía no tiene acciones. Mandar un archivo no es una acción: la lista cerrada de campos no tiene archivos, y las preguntas de Foto y Documento son parte del formulario (0057).

## Fuera de esta etapa

- Exportar los archivos y descargar todas las fotos juntas.
- El antivirus, en la lista de lanzamiento: es requisito antes de producción.
- La copia de «Mensajes» sigue diciendo el tipo, sin el archivo.
- Video, comprimidos y CSV en una pregunta.
- Los adjuntos del Asistente pasan a la pieza después, en el [backlog](../../backlog.md#de-la-pieza-de-archivos-adr-0075).
- Subir directo a la nube con un enlace temporal y por partes, y el espacio usado por organización: quedan abiertos en la 0075.

## Cómo se cierra

La revisión, con su lista de control; el recorrido, en la prueba integral; y una **prueba real con Meta y el almacenamiento de la E10**, que queda pendiente hasta la E10 (123):
1. una respuesta con cámara, un PDF y una pregunta de archivo opcional vacía;
2. las descargas íntegras, con el tamaño y el SHA-256 iguales a los guardados;
3. un rechazo y el reenvío manual, sin saltos de numeración;
4. en un chat de Clientes, ver y bajar una foto que mandó el contacto, y mandarle un PDF y una foto desde el compositor, abriéndolos en el celular;
5. un formulario con una pregunta de catálogo y dos de archivo, cada una en su pantalla: las opciones llegan a su pantalla y la respuesta vuelve completa.

## Requisitos previos

- La E17 cerrada.
- **La base de mensajería y trabajos programados** (310): su ADR, Wolverine con despertar por `LISTEN/NOTIFY` y el outbox en la transacción de la UoW, y Hangfire sobre PostgreSQL, con su tablero `/ops/hangfire`. La E18 no suma ningún `PeriodicWorker`.
- **La migración de los 23 `PeriodicWorker`** (314), con la épica KAN-398: la E18 se contrasta con el código después de ella.
- **De la E10:** el adaptador de nube de `IFileStore`. En desarrollo alcanza con `LocalFileStore`.

## En el multitenant

- **Datos de la organización:** `StoredFiles`, `FormRecordFiles`, `WhatsAppChatFiles` y `FormOrganizationSettings` son `ITenantOwned`, con RLS. Plataforma, en su esquema global, con `PlatformStoredFiles`, `PlatformWhatsAppChatFiles` y `FormPlatformSettings`.
- **Almacenamiento:** un solo contenedor privado, sin prefijo por organización: de quién es cada archivo lo dice su metadata.
- **Trabajos de fondo:** la captura con archivos es la fase de la E14, en la cola de entrada de hoy, sin `ExecutionActor`. `DownloadChatMedia` y el borrado entran a la organización del mensaje. La red de seguridad recorre por página y entra con `TenantJobRunner` solo a las organizaciones que tienen algo.
- **Feature `forms`:** las rutas de los archivos de las respuestas la llevan. Las del chat son de WhatsApp: van sin ella y valen también en Plataforma.
- **Permisos:** ninguno nuevo.
- **WhatsApp (E11):** la API de medios se llama con el token de la WABA de la organización.
- **Cuotas:** las lecturas cuentan en las cuotas generales.
