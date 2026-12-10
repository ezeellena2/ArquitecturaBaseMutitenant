# E18 · Fotos y documentos (spec)

**Estado:** cerrado · código listo el 2026-12-10 · spec de la etapa 18 del bloque (decisiones 34, 48 y 78), con el [formato](plantilla.md) de las etapas. Corresponde a la etapa 2B de ArquitecturaBase, cerrada con Meta y Azure reales, más los archivos del chat, que allá no existen. **Rediseñada el 2026-12-07 y realineada el 2026-12-08** en su plan ejecutable sobre la pieza de archivos del núcleo ([0075](../../decisions/0075-archivos-en-el-nucleo.md)), la mensajería y trabajos programados con Wolverine y Hangfire ([0076](../../decisions/0076-mensajeria-y-trabajos-programados.md), decisión 310 y migración `KAN-398`, decisión 314) y las costuras transversales previas a la E18 ([0077](../../decisions/0077-patrones-transversales-pre-e18.md)).

**Partes.** Esta spec sigue en otro archivo con las secciones técnicas restantes:

| Secciones | Archivo |
| --- | --- |
| Contrato, Datos y Pasos | [contrato, datos y pasos](18-parte-contrato-datos-y-pasos.md) |

## Qué leer

Antes de empezar, en este orden:

1. **Lo anterior:** la [spec de la E14](14-formularios.md) (T5, T21, §6.6–6.8, §14 y §16); la [E15](15-respuestas.md) (columnas, filtros, Excel, detalle y [cómo se lee una respuesta](15-parte-datos-y-contrato.md#cómo-se-lee-una-respuesta-263-266-y-269)); y la [E17](17-ciclo-de-vida.md) (copiar y ciclo de vida).
2. **Decisiones** de la hoja de ruta: 23, 35, 42, 43, 48, 78, 133, 262 a 264, 266, 269, 270 (ninguna regla de negocio fija en código), 272 (chats a 90 días), 286, 300 (respuesta perdida 131052), 310 a 312 y 314. De [WhatsApp](../../features/whatsapp.md#decisiones-del-usuario-e11): D7.
3. **Fichas:**

   | Ficha | Por qué acá |
   | --- | --- |
   | [archivos](../../rules/archivos.md) y [0075](../../decisions/0075-archivos-en-el-nucleo.md) | un archivo vive solo en `StoredFiles`: cada módulo declara su uso, pasa por `IFileIntake`, guarda el vínculo y libera |
   | [trabajos-de-fondo](../../rules/trabajos-de-fondo.md), [0076](../../decisions/0076-mensajeria-y-trabajos-programados.md) y [0077](../../decisions/0077-patrones-transversales-pre-e18.md) | sin `PeriodicWorker` ni barridos ciegos: `WhatsAppInboundDrain`, `OutboxDrain`, cola dedicada `whatsapp` para bajar medios, `allowsSystemRouting` desde el webhook y red de seguridad en Hangfire con consulta previa `SECURITY DEFINER` |
   | [guardado](../../rules/guardado.md) y [concurrencia](../../rules/concurrencia.md) | subir y bajar fuera de la UoW; confirmar tras el commit; Configuración con revisión y 409 |
   | [modulos](../../rules/modulos.md) y [capas-y-flujo](../../rules/capas-y-flujo.md) | Forms y WhatsApp solo por puertos neutrales; tope de 8 dependencias de negocio en servicios y helpers |
   | [idempotencia](../../rules/idempotencia.md) | adjuntar en el chat usa `DurableIdempotencyBindings` (`whatsapp:chat-file`, `KAN-457`) |
   | [persistencia-ef](../../rules/persistencia-ef.md) y [multitenancy](../../rules/multitenancy.md) | tablas nuevas en `tenant` con RLS y sus pares en `platform` |
   | [api-http](../../rules/api-http.md) y [cuotas](../../rules/cuotas.md) | descargas por `StoredFileResults` (`KAN-451`); cuotas generales y barrera común `Api/Uploads/` (`KAN-460`) antes de leer el cuerpo |
   | [logs](../../rules/logs.md) y [datos-personales](../../rules/datos-personales.md) | nombres y contenidos nunca en logs, lista de chats, avisos ni mensajes de Wolverine |
   | [textos-libres](../../rules/textos-libres.md) y [textos-y-traducciones](../../rules/textos-y-traducciones.md) | los nombres se guardan cifrados como llegan y salen saneados al descargar |
   | [tests](../../rules/tests.md) | qué lleva test y dónde va |
   | [0068](../../decisions/0068-acciones-del-asistente.md) y su [receta](../../guides/agregar-una-accion-al-asistente.md) | la acción `forms.settings.edit@1` de la Configuración de Formularios |

4. **Código para copiar:** la columna «Copia de» de los [pasos](18-parte-contrato-datos-y-pasos.md#pasos).
5. **Referencia de producto,** solo para leer: `git show e9f1a599:docs/plans/2026-10-17-formularios-traspaso/` (anexo C «Etapa 2B» y §3.6, anexo B «Etapa 2B» y anexo D F1–F5).

## Qué se construye

**Las preguntas:**
- **Foto:** «Cámara o galería» o «Solo cámara», en la pieza (262). **Documento:** PDF, Excel, Word, JPEG y PNG, sin elegir (133).
- Mínimo y máximo por pregunta; obligatoria equivale a mínimo 1.
- El borrador se guarda igual, y no se publica si la suma de los máximos pasa de 10 o no hay almacenamiento. Sin almacenamiento, Foto y Documento se ven grisados con el motivo en su tooltip (43).
- **Tope por archivo** (270): «Tamaño máximo de un archivo», de la Configuración de Formularios (abajo). Publicar lo sella en la versión, y la versión publicada conserva el suyo aunque la configuración cambie. La (i) de «Cuántas fotos» y «Cuántos documentos» dice el vigente con el número como parámetro. Hasta 10 archivos y 100 MiB por respuesta (tope de Meta, fijo en código).
- Copiar un formulario [E17] copia estas preguntas como cualquier otra.

**La Configuración de Formularios** (270) nace acá, como la del Asistente: una página del módulo para la organización (`forms.read` lee y `forms.manage` guarda, 286) y otra para Plataforma (`platform.settings.manage`). Tiene «Tamaño máximo de un archivo», en MB, con su (i): en la organización, de 1 a 25 (25 por defecto), nunca mayor que el tope efectivo que da `ModuleLimitResolver` ([0069](../../decisions/0069-modulos-y-suscripciones.md)), donde Formularios declara su máximo de Plataforma (1 a 25, 25 por defecto). Cada una lleva revisión y 409, y se lee de la base en cada uso. Si Plataforma baja su máximo, vale el menor de los dos sin tocar lo guardado.

**El Flow:** `PhotoPicker` y `DocumentPicker`, una pregunta de archivo por pantalla, con el perfil `flow-static-7.3-r10`. Etiqueta hasta 80 caracteres y ayuda hasta 300; IDs de pantalla de solo letras y guiones bajos. Cada selector lleva `max-file-size-kb` del tope sellado en la versión (270). Las opciones de catálogo que viajan en `data` llegan a la pantalla que las usa aunque el Flow tenga varias **[Meta]**.

**El tope de la respuesta** sube de 16 a 64 KiB cuando el formulario tiene una pregunta de archivo: al publicar, cada una suma 2 bytes más 2.048 por archivo de su máximo; al recibir, una respuesta con archivos se acepta hasta 64 KiB y `WhatsAppMessages.ProtectedFlowResponse` guarda cifrado hasta 96 KiB. Sin archivos sigue como en la E14.
El mapa sellado del Flow con archivos conserva el mismo `MaxFileBytes` de la versión para verificar la captura cuando llega. Las sesiones r9 siguen leyendo su mapa sin esa propiedad y aceptan respuestas de hasta 16 KiB.

**Responder con archivos:**
- WhatsApp baja cada archivo de la API de medios con el token de la WABA de la organización, solo por HTTPS, desde hosts de Meta y sin redirecciones (`ExternalHttpClientExtensions`, `KAN-458`).
- Pasa cada archivo por `IFileIntake` fuera de toda UoW: verifica hash, tamaño y tipo real con dimensiones medidas antes de decodificar, guarda en streaming y arma la miniatura de una foto, sin tocar la base.
- Entrega a Forms los archivos verificados en la captura: Forms los registra en `StoredFiles` con su vínculo `FormRecordFiles` en la misma transacción de la respuesta, y los confirma tras el commit. **Nada queda a medias:** si algo falla, no hay respuesta ni número.
- Tiene 90 s por captura y aguanta un día de caída de Meta (H11 de ArquitecturaBase): esperas desde 30 s, duplicando hasta 1 hora, y rechazo recién con cinco fallas y el día cumplido. La captura corre en `WhatsAppInboundDrain` (`KAN-398`: reclamo de 120 s en `WhatsAppMessages` y `WhatsAppFlowReplySchedule`; `DrainGate` corta a los 30 s entre mensajes sin cancelar una captura de 90 s en vuelo). Lo que llega al chat con un archivo se procesa por `DownloadChatMedia` en la cola dedicada `whatsapp` de Wolverine, con la misma curva de esperas, sin tapar los 4 lugares de `work`.
- **Si no se sabe si bajó:** bajar de Meta es una lectura sin efecto externo (Meta retiene el archivo hasta 20 días), por lo que un corte o vencimiento de plazo nunca deja «Sin confirmar» ([0066](../../decisions/0066-lo-que-no-se-sabe-si-salio.md)): descarta lo no confirmado y reintenta desde cero. Si no coinciden hash, tamaño o tipo real, o se agotan los reintentos del día, la respuesta queda rechazada y visible nombrando la pregunta, con «Mandar de nuevo».
- **La respuesta que Meta no entrega** (300): un callback `failed` 131052 sobre un wamid sin envío propio se guarda como recibo con su canal y contacto y, en esa misma UoW del webhook (sin alcance de organización activo), encola `ResendLostFlowReply(TenantId, ReceiptMessageId)` en `work` con `allowsSystemRouting: true` y espera mayor que el plazo de envío a Meta. El consumidor reenvía en la organización cada formulario abierto que pide un archivo en ese chat, con «No me llegó tu respuesta al formulario «X». Completalo de nuevo, por favor.», si quien lo mandó todavía puede atender esa bandeja y la ventana de 24 h sigue abierta, sin autor («Respuesta automática») y sin tomar el chat.

**La pieza de archivos** es del núcleo y la usan ambos módulos ([0075](../../decisions/0075-archivos-en-el-nucleo.md)):
- **Un solo registro:** `StoredFiles` (`tenant`, con RLS) y `PlatformStoredFiles` (`platform`), con clave opaca, miniatura opcional, `FileName` cifrado ([0065](../../decisions/0065-contenido-del-chat-cifrado.md)), tipo, tamaño, SHA-256 y dimensiones. El módulo guarda solo el vínculo con `FileId`.
- **Cada uso se declara** con `IFileUseContributor` (tipos admitidos, tope, miniatura, autorización, 404 propio y modo de entrega).
- **Un solo camino de entrada** (`IFileIntake`, fuera de la UoW) y **una sola escritura/liberación** (`StoredFileWriter`, dentro de la UoW del dueño, que al liberar encola `DeleteStoredFiles` en `work`).
- **Red de seguridad** (`StoredFileSafetyNetJob`, recurrente horario en Hangfire): confirma o borra del diario lo subido hace más de 24 h agrupado por dueño y reencola lo liberado hace más de 1 h descubriendo primero las organizaciones con una función `SECURITY DEFINER` (`KAN-456`, sin `RunBusinessesAsync`), siempre por página.

**Verificar y ver un archivo:**
- El tipo sale del contenido, nunca de la extensión ni de Meta: JPEG, PNG, WebP, PDF, Word/Excel/PowerPoint (OLE y OOXML), texto UTF-8 sin NUL y audios/videos de Meta. Una foto se mide por encabezado antes de decodificar (hasta 16.384 px de lado y 32 Mi px de área); un documento dañado o cifrado se rechaza; el nombre de descarga lleva la extensión del tipo verificado y sin caracteres de formato como `U+202E`. El id de medio de Meta puede llegar como número JSON y se conserva como texto; una opcional vacía llega omitida.
- Miniatura y original salen solo por la Api (`IStoredFileService` + `StoredFileResults`), revisando el permiso antes y después de abrir, con `no-store` y `nosniff`, 404 si falta el archivo y carga perezosa de miniaturas visibles. Perder el permiso cierra el visor. Fotos en línea (original solo al abrir el visor); documentos como adjunto.

**Lo que suma a las pantallas que ya existen:**
- **Planilla:** columna por pregunta de archivo (primera miniatura y cantidad, o «2 documentos» sin tipos, 206), sin orden (264) ni filtro en la planilla (143); para condiciones de búsqueda/reglas, `answered`, `unanswered` y `notAsked` sí cuentan archivos.
- **Respuesta** (266): vista rápida y pantalla completa suman al final la zona «Fotos y documentos», sin pestaña aparte; cada pregunta a todo el renglón con miniaturas o documento con nombre y tamaño al lado (263); plegada dice cuántas se respondieron; actividad sin renglones nuevos (267); pantalla completa suma «Descargar ▾».
- **Excel:** cantidad y nombres en la celda, sin archivos. **Tarjeta del chat:** «Bajando los archivos», «Reintentando», guardada con miniaturas y «+N», o rechazada con «Mandar de nuevo». **Visor:** navegación, tira de miniaturas, Descargar y al pie nombre, tamaño y fecha (del mensaje en el chat; de la respuesta en Formularios, O21).

**Los archivos del chat** (48), en bandejas de organización y de Plataforma:
- **Recibir:** fotos, audios, documentos (PDF, Word, Excel, PowerPoint o texto; otro tipo queda `Skipped`, «Mandó un documento» sin descarga) y videos se bajan por `DownloadChatMedia`, se verifican con `IFileIntake` y se ven o descargan en el chat (D7). Audio y video muestran su tipo y tamaño, y la duración la da el reproductor al cargarlo (312). Sticker y ubicación siguen diciendo solo su tipo.
- **Mandar:** clip al lado de nota interna, solo dentro de las 24 h y con el permiso de esa bandeja, hasta los topes de Meta por tipo y con texto opcional. Pasa por la barrera común de `Api/Uploads/` (`KAN-460`), `IFileIntake` e idempotencia durable común (`whatsapp:chat-file`, `KAN-457`). `OutboxDrain` sube primero a `POST /{phone}/media` (una falla o corte ahí es «no salió» y se reintenta) y después manda a `POST /{phone}/messages` (donde lo incierto queda «Sin confirmar», [0066](../../decisions/0066-lo-que-no-se-sabe-si-salio.md); en un audio, el texto sale en un segundo mensaje solo si el audio fue aceptado).
- Sigue la retención de 90 días del chat (272): `WhatsAppMessageRetentionJob` libera el archivo al vaciar el mensaje vencido, y `DeleteStoredFiles` lo borra. Los archivos de una respuesta siguen a la respuesta (23), no al chat.

## Pantallas

Tableros redibujados con el traspaso 18 y aprobados el 2026-11-26 (lienzo v187, decisión 286), con los recorridos `fotos-y-documentos` y `archivos-en-el-chat`. Antes de F2 y F6, Diseño aplica cuatro retoques acotados: sacar «Sin permiso» de `FRM-Config-Plat` (311), sumar `FilesUnavailable` en `FRM-Publicar-18`, y en `WA-Chats-Adjuntos` / `M-WA-Chats-Adjuntos` dejar la duración al reproductor mostrando tipo y tamaño (312), poner «Vos: Documento» sin nombre en la lista de chats y dibujar «No pudimos bajar la foto».

| Tablero | Qué muestra |
| --- | --- |
| `FRM-Editor-18` y `M-FRM-Editor-18` | preguntas de foto y documento, origen en la pieza (262), «Cuántas fotos/documentos» con el tope de configuración en su (i) (270) y «Sin almacenamiento» |
| `FRM-Config-Org`, `M-FRM-Config-Org` y `FRM-Config-Plat` | Configuración de Formularios de la organización (con máximo de plataforma y modo «Solo lectura») y de Plataforma (270, 286 y 311) |
| `FRM-Publicar-18` | «Más de 10 archivos» y `FilesUnavailable` («Sin almacenamiento») |
| `WA-Chats-Respuesta-18` y `M-WA-Conversacion-Respuesta-18` | tarjeta en el chat: bajando, reintentando, guardada con miniaturas/documentos, muchas fotos y los dos rechazos con «Mandar de nuevo» |
| `WA-Chats-Visor` y `M-WA-Chats-Visor` | visor con título, contador, tira de miniaturas y pie con nombre, tamaño, fecha (O21) y «Descargar» (194) |
| `FRM-Respuestas-18` y `M-FRM-Respuestas-18` | planilla con columnas de archivo sin orden (264), sin filtro (143) ni datos apilados en teléfono (263), visor y (i) de exportar |
| `FRM-Respuesta-18`, `M-FRM-Respuesta-18` y `FRM-Respuesta-Completa-18` | respuesta como el formulario con zona «Fotos y documentos» al final (266), tamaño al lado del nombre (263) y «Descargar ▾» en pantalla completa |
| `FRM-Dar-De-Baja-18` | «Se conserva» suma las fotos y los documentos |
| `WA-Chats-Adjuntos` y `M-WA-Chats-Adjuntos` | archivos del chat: recibidos (y fallo de descarga), diálogo «Mandar un archivo a …», tope superado, enviando, enviado, «Sin confirmar» con revisión y «No se pudo mandar» con motivo (0066), y fuera de 24 h |

**Mandan sobre esta spec en:**
- **«Sin almacenamiento»:** Foto y Documento aparecen grisados con el motivo en su tooltip (43), no ocultos.
- **«Más de 10 archivos»** y **`FilesUnavailable`:** problemas de comprobación al publicar, con el botón grisado.
- **Rechazos de captura:** «Un archivo no es lo que dice» (tipo/hash/tamaño) y «No se pudo bajar un archivo» (tras reintentos) nombran la pregunta y ofrecen «Mandar de nuevo»; mientras reintenta dice «Reintentando».
- **Chat:** fuera de las 24 h, el clip queda grisado con su motivo; lo que manda el operador sigue la [0066](../../decisions/0066-lo-que-no-se-sabe-si-salio.md) (falla en `/media` se reintenta como «no salió»; duda en `/messages` queda «Sin confirmar»). En teléfono la fila de la planilla no apila archivos debajo de otro dato (263). Valen las reglas generales (160–164, 173–175, 180, 261–264 y 269).

## Qué verificar al arrancar

| Marca | Qué hay que confirmar | Qué asume esta spec |
| --- | --- | --- |
| [E10] | Adaptador de `IFileStore` / `IFileStoreMaintenance` y detección de almacenamiento. | En desarrollo alcanza `LocalFileStore` (claves opacas y diario con una sola categoría y dueño anotado); sin adaptador en producción, `IFileStorageStatus.IsConfigured` apaga `form-files`. |
| [0076 y `KAN-398`] | `IMessageQueue`, colas dedicadas, `IScheduledJob`, `WhatsAppInboundDrain` y `OutboxDrain`. | Sin `PeriodicWorker`: `DownloadChatMedia` corre en una cola dedicada `whatsapp`; `DeleteStoredFiles` y `ResendLostFlowReply` (`allowsSystemRouting: true`) en `work`; `StoredFileSafetyNetJob` en Hangfire con descubrimiento `SECURITY DEFINER`; la captura corre en `WhatsAppInboundDrain` (lease de 120 s) y el envío en `OutboxDrain`. |
| [0077] | `ExternalHttpClientExtensions`, `IDurableIdempotencyWriter` + `IDurableIdempotencyContributor` y guardas de `ArchitectureTests`. | B4 registra `WhatsAppMediaClient` en `Infrastructure/Http/`; B11 usa `DurableIdempotencyBindings` (`whatsapp:chat-file`) y extrae `Api/Uploads/` (`KAN-460`). |
| [E14 y E15] | Captura de Flow (16 KiB → 64 KiB / 96 KiB cifrados) y lectura de respuestas. | Se suma `Receiving` en `WhatsAppFlowSessions`, y `lib/recordForm.ts` agrega la zona «Fotos y documentos» al final. |
| [E11] | `WhatsAppMessages` entrante y `WhatsAppOutboundMessage`. | La entrada conserva `MediaId`, `MediaMimeType`, `MediaSha256` y `EncryptedFileName`; la salida lleva `OrganizationId?` y `FileId` para abrir `StoredFiles` bajo RLS en `OutboxDrain`. |
| [Meta] | `PhotoPicker`, `DocumentPicker` (`flow-static-7.3-r10`), `data` entre pantallas y topes de `/media`. | `${screen.<primera>.data.<x>}` llega a cada pantalla; `max-file-size-kb` de 1 a 25 MB; chat: foto 5 MB, audio/video 16 MB, documento 100 MB. |
| Costuras | `ModuleLimitResolver` e `IModuleLimitContributor` ([0069](../../decisions/0069-modulos-y-suscripciones.md) §4). | `FormsModuleLimitContributor` declara `forms.maxFileMiB` y el servicio valida y sella siempre por el resolvedor. |

## Lo que ya se pagó allá (no repetir)

Cada punto lleva su test durante la etapa:
1. **Meta exige IDs de pantalla de solo letras y guiones bajos.**
2. **El id de medio puede llegar como número JSON** y se conserva como texto.
3. **Meta omite la propiedad de una opcional vacía** (no manda `null`, `""` ni `[]`).
4. **Limpieza cuadrática:** consultar siempre por página y con descubrimiento previo, nunca una consulta por archivo ni por organización vacía.
5. **Las dimensiones se miran con `SKCodec` antes de decodificar.**
6. **Respuesta con archivo desde WhatsApp Web que Meta pierde** (O49, 300): llega un `failed` 131052 con el wamid entrante; se guarda el recibo y se reenvía el formulario abierto.

## Decisiones tomadas (no se vuelven a preguntar)

- **Formatos de una pregunta:** sin CSV, video ni comprimidos (133). **En el chat:** un archivo por mensaje, como en Meta.
- **Nada a medias y reintentos simples:** si un archivo no baja o no coincide, la respuesta queda rechazada y visible. Bajar de Meta y subir a `/media` son repetibles sin «Sin confirmar»; la captura reintenta en `WhatsAppInboundDrain` y los medios del chat en la cola `whatsapp` de Wolverine, sin columnas propias de lease o intento.
- **Retención y claves:** los archivos de una respuesta siguen a la respuesta (23); los del chat, los 90 días del mensaje (272). Claves opacas sin organización, cerradas por el diario de `IFileStoreMaintenance` y `StoredFileSafetyNetJob` ([0075](../../decisions/0075-archivos-en-el-nucleo.md)).
- **Traspasos 18 y 19, y 2026-12-07/08:** zona «Fotos y documentos» al final (266), tope en Configuración de Formularios (270), reenvío ante 131052 (300), `StoredFiles` en el núcleo (0075), Wolverine y Hangfire (310, 314), costuras previas (0077) y ajustes de tableros (311 y 312).

## Acciones del asistente

`forms.settings.edit@1`, sobre la Configuración de Formularios de la organización (B15; [0068](../../decisions/0068-acciones-del-asistente.md)). La de Plataforma no se declara (Plataforma no tiene acciones). Mandar un archivo no es una acción y las preguntas de Foto y Documento son parte del formulario (0057).

## Fuera de esta etapa

- Exportar los archivos en lote o descargar todas las fotos juntas.
- El antivirus real (queda el gancho en `IFileIntake`; requisito de la lista de lanzamiento antes de producción).
- La copia en «Mensajes» (acceso personal), que sigue diciendo solo el tipo sin el archivo.
- Video, comprimidos y CSV en preguntas de formulario.
- Pasar a `StoredFiles` el logo de la página pública y los adjuntos del Asistente (`KAN-453`, [backlog](../../backlog.md#de-la-pieza-de-archivos-adr-0075)) y unificar los cinco `<input type="file">` previos del front (`KAN-454`).
- Subida directa a la nube por partes y espacio usado por organización (abiertos en la 0075).

## Cómo se cierra

### Código listo el 2026-12-10

| Comprobación | Resultado |
|---|---|
| Contrato | 15 operaciones activas, cero `501` y 376 ejemplos validados. |
| Back | Build con cero advertencias. Dominio 690/690 y Aplicación 1.725/1.725 en la suite, más las pruebas dirigidas de los arreglos. Las 69 guardas seleccionadas pasaron después de corregir los casos de arquitectura que habían fallado. |
| Integración | 3.333 de 3.349 en la pasada general. Pasaron después las 15 comprobaciones dirigidas. Sigue abierta la guarda de telemetría de Wolverine (`tenant.id=*DEFAULT*`) [registrada antes de E18](../../backlog.md#verificación-de-kan-341). |
| Front | Build, TypeScript y lint en verde. La pasada general aprobó 5.031 de 5.042 pruebas y las comprobaciones dirigidas resolvieron las 11 restantes. |
| Revisión | Uso, permisos, aislamiento, archivos, Meta, concurrencia, rendimiento y spec revisados. Las pruebas con el navegador y los dos retiros se controlan en la [verificación operativa](../../backlog.md#verificación-de-la-etapa-18-fotos-y-documentos). |

Revisión y cierre con el conductor ([conducir una etapa](../../guides/conducir-una-etapa.md)), verificación sobre copia del corte (`verificar-etapa.js`) y, en la E10 (123), la **prueba real con Meta y el almacenamiento en la nube**:
1. respuesta con cámara, un PDF y una pregunta de archivo opcional vacía;
2. descargas íntegras con tamaño y SHA-256 iguales a los guardados;
3. rechazo y reenvío sin saltos de numeración, más una pérdida 131052 desde WhatsApp Web (300);
4. en Clientes, ver y bajar una foto recibida, y mandar un PDF y una foto abriéndolos en el celular;
5. formulario con catálogo y dos preguntas de archivo en pantallas separadas: las opciones llegan y la respuesta vuelve completa.

## Requisitos previos

- La E17 cerrada.
- **Base de Wolverine y Hangfire** (310, [0076](../../decisions/0076-mensajeria-y-trabajos-programados.md)) y **migración de los 23 `PeriodicWorker`** (314, `KAN-398`, [cierre](../../decisions/0076-mensajeria-y-trabajos-programados.md#el-código-listo-de-la-migración-kan-398)).
- **Costuras transversales previas a la E18:** [Parte 1 · Núcleo, cuotas y Redis](patrones-transversales-pre-e18.md) ([plan](../2026-12-08-patrones-transversales-pre-e18.md), `KAN-440`, `KAN-455` a `KAN-459` y `KAN-470`), [Parte 2 · Outbox y despertadores](outbox-vigencia-y-despertadores.md) (`KAN-471` y `KAN-472`) y [Parte 3 · Rendimiento y SSE](rendimiento-y-avisos-sse.md) (`KAN-473` y `KAN-474`). Los retoques de Diseño de los tableros aprobados son de `KAN-468`.
- **De la E10:** el adaptador de nube de `IFileStore`; en desarrollo alcanza `LocalFileStore`.

## En el multitenant

- **Datos:** `StoredFiles`, `FormRecordFiles`, `WhatsAppChatFiles` y `FormOrganizationSettings` son `ITenantOwned` en `tenant` con `FORCE RLS`; Plataforma usa `PlatformStoredFiles`, `PlatformWhatsAppChatFiles` y `FormPlatformSettings` en `platform`. Un solo contenedor privado sin prefijo por organización.
- **Trabajos de fondo:** la captura corre en `WhatsAppInboundDrain` con `SetFromAccess` y sin `ExecutionActor`; `DownloadChatMedia` corre en la cola dedicada `whatsapp` entrando a `TenantId` (o en Plataforma si es `null`); `DeleteStoredFiles` y `ResendLostFlowReply` (`allowsSystemRouting: true`) corren en `work`; `StoredFileSafetyNetJob` descubre primero alcances con pendientes (diario y función `SECURITY DEFINER`) y entra con `TenantJobRunner.RunAsync(tenantIds, ...)` solo a ellos.
- **Módulos, permisos y cuotas:** las rutas de archivos de respuestas llevan `[FeatureGate("forms")]`; las del chat son de WhatsApp (organización y Plataforma); `/api/platform/forms/settings` usa `InstalledModuleRoute`. Sin permisos nuevos; las lecturas cuentan en las cuotas generales y las llamadas a Meta usan el token de la WABA del canal.
