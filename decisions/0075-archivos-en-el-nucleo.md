---
title: "ADR 0075 · Los archivos, una sola pieza del núcleo"
sidebarTitle: "Archivos"
icon: "circle-check"
---

<Info>
**Estado:** enmendada · **Programada:** sí · **Aceptada:** 2026-12-07
</Info>

## Contexto

- Subir fotos, documentos o videos va a pasar en muchos lugares: los archivos de una respuesta y los del chat (E18), la carga desde la web (E20), los documentos (E25) y, más adelante, el logo de una organización o las fotos de un producto. No puede ser algo armado para un solo caso.
- El plan de la E18 repetía el registro del archivo en cada módulo: `FormRecordFiles` con su clave, su nombre, su tamaño y su hash; `WhatsAppChatFiles` y `PlatformWhatsAppChatFiles` con lo mismo, más sus columnas de reserva y reintento; `WhatsAppChatFileCleanups` y su par de Plataforma; dos workers de limpieza y una descarga por módulo. El Asistente ya tiene lo suyo: `AssistantAttachment`, `AssistantFileCleanup` y su worker de retención. Cada uso nuevo sumaba otra tabla, otra limpieza, otra categoría del diario y otra descarga, y cada copia era un lugar más donde olvidar el permiso antes y después de abrir, `nosniff` o el nombre sin caracteres de formato.
- ArquitecturaBase lo resolvió con una sola tabla en el núcleo, `StoredFile` (`../ArquitecturaBase/src/ArquitecturaBase.Domain/Files/StoredFile.cs`). Sus módulos guardan solo el vínculo, con el `FileId` y una clave foránea (`BusinessFormRecordFileConfiguration.cs`, `HelpdeskRequestAttachment.cs`), y una limpieza común borra lo que nadie referencia (`PrivateFileCleanupService.cs`).
- El mismo día el usuario decidió (310) que, antes de la E18, va la base de la mensajería, con Wolverine (colas sobre PostgreSQL, despertar por `LISTEN/NOTIFY` y outbox en la transacción de la unidad de trabajo), y la de los trabajos programados, con Hangfire sobre PostgreSQL, que corre cada trabajo recurrente una sola vez entre las copias. Los 23 `PeriodicWorker` que ya existen se migran después, con la épica KAN-398, y la E18 no suma ninguno. La pieza de archivos nace sobre esa base, sin colas ni reservas propias.

## Decisión

### 1. Un archivo vive en `StoredFiles`; el módulo guarda solo el vínculo

En `Domain/Files/`, `StoredFileBase` con dos lados, como el par `AssistantAttachment` y `PlatformAssistantAttachment`: `StoredFile` (`ITenantOwned`, esquema `tenant`, con RLS) y `PlatformStoredFile` (esquema `platform`). Columnas:

| Columna | Qué guarda |
| --- | --- |
| `Id` | el identificador que usan los vínculos |
| `Use` | el uso declarado, por ejemplo `forms:record` o `whatsapp:chat` |
| `StorageKey`, `ThumbnailKey?` | las claves del almacenamiento, opacas y sin la organización (decisión de la E10) |
| `FileName` | cifrado en todos los usos, porque un nombre puede traer datos personales: la mecánica del conversor de la 0065, con un propósito propio de archivos atado a la organización, o el de Plataforma |
| `MediaType`, `ByteLength`, `Sha256` | los verificados, nunca los declarados |
| `Width?`, `Height?` | las medidas de una foto |
| `CreatedAtUtc`, `ReleasedAtUtc?` | cuándo se guardó y cuándo lo liberó su dueño |

- **No hay fila «pendiente».** Lo que se subió y nadie confirmó lo cubre el diario de `IFileStoreMaintenance`, que ya existe. El diario usa una sola categoría para todos los usos, porque toda copia conoce `StoredFiles` y un uso nuevo no puede hacer que una copia vieja borre lo ajeno ([Dos personas a la vez](/rules/concurrencia)), y anota de quién es cada archivo: la organización o Plataforma.
- **El vínculo es del módulo:** su tabla lleva el `FileId` con una clave foránea a `StoredFiles` (o a `PlatformStoredFiles`), y nunca una clave del almacenamiento ni el nombre.
- `StoredFiles` no tiene auditoría propia: la lleva su dueño.

### 2. Cada módulo declara sus usos

Un módulo declara sus usos con `IFileUseContributor`, un contribuidor del núcleo en `Application/Interfaces/Integrations/Files/`, como `IModuleLimitContributor`: el núcleo nunca referencia `*.Modules.*`. Cada uso dice:

- **los tipos que admite**, de la lista que reconoce `IFileContentInspector`;
- **de dónde sale su tope por archivo,** con lo que le pasa quien sube: en Formularios, el sellado en la versión desde la Configuración de Formularios (decisión 270); en el chat, los topes de Meta por tipo;
- **si lleva miniatura**;
- **quién lo puede leer:** el contribuidor lo resuelve con lo que dice la ruta. Formularios pide `formrecords.read` y que el archivo sea de esa respuesta; el chat, el permiso de responder en esa bandeja y que el archivo sea de esa conversación;
- **su error de «no encontrado» y cómo se entrega** (en línea o adjunto, y con rangos o sin ellos), así el contrato de cada ruta queda como estaba.

### 3. Un solo camino de entrada

Venga el archivo de Meta, del navegador o de un documento que arma la app, entra por `IFileIntake`, en Infrastructure:
1. cuenta los bytes mientras lee y corta en cuanto pasa el tope del uso;
2. verifica con `IFileContentInspector` el tipo real, que sale del contenido y nunca de la extensión ni de lo que declara el proveedor, y las medidas de una foto antes de decodificarla;
3. deja un lugar para el antivirus, que todavía no hace nada; uno real es requisito de la [lista de lanzamiento](/despliegue/azure#al-lanzar-un-producto);
4. guarda con `IFileStore`, en streaming, sin tener el archivo entero en memoria;
5. arma la miniatura, si el uso la pide.

Devuelve el archivo verificado o el motivo neutral del rechazo (tope, tipo, hash o dañado), que el módulo traduce a su error de siempre. No toca la base.

### 4. El dueño lo agrega en su unidad de trabajo

El dueño agrega el archivo verificado a `StoredFiles` en su propia unidad de trabajo, en la misma transacción que su vínculo: la respuesta con su número, el mensaje del chat. Lo hace con una sola pieza del núcleo, que también lo libera (§6). Después del commit, el archivo se confirma en el diario. Si la transacción no se confirma, lo subido se descarta enseguida; si eso tampoco llega a pasar, lo limpia la red de seguridad (§7). Nada queda a medias.

### 5. Una sola forma de ver y descargar

Las rutas siguen siendo de cada módulo, con su `[HasPermission]` y su feature, y **la pieza no cambia el contrato ni las pantallas**. Por dentro, todas delegan en una sola pieza del núcleo y en unos `FileResults` compartidos de la Api, que:
- revisan el permiso con el contribuidor del uso, antes y después de abrir;
- mandan `no-store` y `nosniff`;
- arman el nombre de descarga con la extensión del tipo verificado y sin caracteres de formato, como U+202E;
- responden 404 con el error del uso si falta el archivo, la fila o el vínculo.

### 6. Borrar: lo decide el dueño, lo hace la cola

La retención es del dueño. Al borrar una respuesta o purgar un mensaje (decisión 272), su unidad de trabajo quita el vínculo, libera los archivos (`ReleasedAtUtc`) y, en la misma transacción, encola por el outbox de Wolverine el comando «borrá estos archivos», con la organización (ninguna en Plataforma) y los ids. Su consumidor borra del almacenamiento el original y la miniatura, después la fila, y es idempotente: lo que ya no está no falla, y una fila que no está liberada no se toca. Desaparecen todas las tablas de limpieza por módulo.

### 7. Lo recurrente, en Hangfire, como red de seguridad

Un trabajo recurrente de Hangfire, cada hora y una sola vez entre las copias, revisa dos cosas:
- **lo subido sin confirmar:** las claves del diario con más de 24 horas. Las agrupa por dueño, entra con `TenantJobRunner` solo a las organizaciones que tienen alguna y pregunta en una consulta por página cuáles son el `StorageKey` o el `ThumbnailKey` de una fila: esas se confirman y las demás se borran;
- **lo liberado que quedó sin borrar,** porque el comando agotó sus intentos: una función de la base, `SECURITY DEFINER` como `platform.purge_outbox_messages`, devuelve solo los ids de las organizaciones con algo liberado hace más de una hora, sin ningún dato del archivo; el trabajo entra a cada una y vuelve a encolar el comando por página.

Las dos recorren por página, nunca un archivo por consulta.

### 8. Los usos de la E18

- **`forms:record`:** `FormRecordFiles` queda en `TenantId`, `RecordId`, `FieldId`, `Position` y `FileId`, con la clave foránea a `StoredFiles`.
- **`whatsapp:chat`:** cada mensaje con un archivo tiene una fila chica en `WhatsAppChatFiles` (o `PlatformWhatsAppChatFiles`), una por mensaje, con `FileId?`, `MetaMediaId` (como texto), el nombre que declaró Meta mientras no se guardó y el estado `Pending`, `Retrying`, `Stored`, `Failed` o `Skipped`, que muestra la tarjeta. No lleva `LeaseId`, `LeaseUntilUtc`, `Attempts` ni `NextAttemptAtUtc`: los reintentos son de Wolverine. Lo que el operador manda conserva la clave del modo durable (`IdempotencyKey`), con su autor y el hash del cuerpo, como `AssistantDurableOperationBase`.
- **Bajar lo que llega al chat:** la entrada de WhatsApp guarda el mensaje y, en la misma transacción, encola `DownloadChatMedia` con la organización y el mensaje. El consumidor baja de Meta (HTTPS, solo hosts de Meta, sin redirecciones) y pasa por el camino de entrada. Reintenta con la política de Wolverine: desde 30 s, el doble cada vez, hasta una hora, y se rinde solo con cinco fallas y el día cumplido. Antes de cada reintento deja el estado en `Retrying` y, al rendirse, en `Failed`; si el mensaje ya no está, termina sin error.
- **La respuesta de un formulario con archivos** sigue en la captura de la E14, en la cola de entrada de hoy, extendida con las mismas esperas y 90 s por captura, hasta que KAN-398 la migre: no suma un trabajo nuevo.
- **Mandar un archivo desde el chat:** por la cola de salida de hoy, extendida. Primero sube a Meta y después manda, con la 0066 de siempre.
- **El reenvío de la respuesta que Meta pierde** (decisión 300) va en un mensaje de Wolverine que el webhook encola en la transacción de su recibo, sin un trabajo nuevo.
- **El front:** una sola miniatura, el visor, el enlace de descarga y un `useFileUpload`, en `src/shared/`.

## Lo que deja abierto

La pieza deja lugar para crecer sin tocar los módulos. Nada de esto se hace en la E18:
- **la subida directa a la nube** con un enlace temporal y por partes, para videos grandes: el camino de entrada verifica después lo que ya subió el navegador;
- **el antivirus,** en el lugar del paso 3;
- **el espacio usado por cada organización,** que sale de una sola consulta sobre `StoredFiles` y alimenta un tope por plan con el resolvedor de la [0069](/decisions/0069-modulos-y-suscripciones).

Los adjuntos del Asistente pasan a la pieza después de la E18, como tarea aparte ([backlog](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/backlog.md#lo-demás)).

## Alternativas descartadas

- **Una tabla de archivos por módulo,** como decía el plan de la E18: repite el registro, la limpieza, la descarga y sus reglas en cada uso.
- **Una fila «pendiente» antes de subir:** suma una escritura y un estado, y el diario ya cubre lo que nadie confirmó.
- **Que cada módulo responda qué claves usa,** como `IPrivateFileRetentionSource` en ArquitecturaBase: con una sola tabla, la pregunta tiene una sola respuesta.
- **Workers y columnas propias de reserva y reintento:** lo nuevo nace sobre la base de Wolverine y Hangfire, y KAN-398 migra lo que ya existe.

## Consecuencias

- La E18 cambia sus datos y sus tareas de archivos ([ficha](/features/formularios)); la pieza no cambia el contrato HTTP ni las pantallas. Espera la base de mensajería y trabajos programados.
- Las etapas que suben archivos después se alinean a la pieza al planificarse: hoy sus planes nombran limpiezas, categorías y servicios por módulo que la E18 ya no deja.
- Nace la ficha [Archivos](/rules/archivos), con su guarda de arquitectura, y el estándar P11 del [inventario](/architecture/estandares) pasa a definido.
- El registro que devuelve `IFileStore.PutAsync`, hoy `Application.Models.Files.StoredFile`, cambia de nombre para no chocar con la entidad.
- La mecánica del conversor de la 0065 sube al núcleo, y WhatsApp conserva sus propósitos.

## Verificación

- `StoredFileArchitectureTests` (E18): ninguna entidad fuera de `Domain/Files/` tiene `StorageKey` ni `ThumbnailKey`, salvo los adjuntos del Asistente, en su lista de excepción hasta que pasen a la pieza.
- Los tests de la pieza (E18): la entrada corta en el tope sin tocar la base; un archivo de otra organización da 404; el borrado es idempotente y no toca una fila sin liberar; la red de seguridad entra solo a las organizaciones que tienen algo y nunca consulta un archivo por vez; el nombre no se ve en el SQL crudo.

## Enmiendas

**2026-12-13.** La captura de una respuesta con archivos no se migró a un trabajo propio: KAN-398 decidió que la entrada de WhatsApp conserva su tabla y su reclamo por fila, y la drena una señal `DrainWhatsAppInbound` de Wolverine ([0076](/decisions/0076-mensajeria-y-trabajos-programados)). La captura sigue dentro de ese drenaje, con 90 s por captura para bajar los archivos (`WhatsAppFlowFileCapture`) y sus esperas propias: desde 30 s, el doble cada vez hasta 1 h, y el rechazo recién con 5 fallas y un día cumplido (`WhatsAppFlowReplySchedule`).

**2026-12-26.** El trabajo del punto 7 corre una vez por día en vez de cada hora. Cada borrado se reintenta solo por RabbitMQ durante un día, y al arrancar una copia, o en la pasada diaria, se vuelve a pedir lo que nadie está haciendo, incluido lo que se perdió con la cola. La conciliación de lo subido sin confirmar no cambia ([ficha](/rules/archivos)).
