# Archivos: una sola pieza en el núcleo

**Regla:** un archivo vive solo en `StoredFiles` (o `PlatformStoredFiles`), y un módulo guarda solo el vínculo, con su `FileId` (E18). Todo archivo entra por un solo camino, se ve por una sola pieza y lo borra la cola cuando su dueño lo libera ([ADR 0075](../decisions/0075-archivos-en-el-nucleo.md)).

## Cómo se hace
1. **Declarar el uso (E18).** El módulo implementa `IFileUseContributor` en sus `Services` y lo registra en su composición: la clave (`forms:record`), los tipos que admite, de dónde sale su tope por archivo, si lleva miniatura, quién lo lee (el permiso y que el archivo sea de ese vínculo), su error de «no encontrado» y si se entrega en línea o adjunto. Un uso nuevo no suma tabla, categoría del diario ni limpieza.
2. **Pasar por el camino de entrada (E18).** Fuera de toda unidad de trabajo, `IFileIntake` cuenta los bytes y corta en el tope, verifica el tipo real y las medidas con `IFileContentInspector`, deja el lugar del antivirus, guarda con `IFileStore` en streaming y arma la miniatura. Devuelve el archivo verificado o el motivo neutral, que el módulo traduce a su error de siempre.
3. **Agregarlo en la UoW del dueño (E18).** Dentro de su transacción, con `StoredFileWriter`, junto con su vínculo. Después del commit, `IFileIntake.ConfirmAsync`; si no se guardó, `DiscardAsync`. Bajar de un proveedor y subir van siempre afuera de la transacción ([guardado](guardado.md)).
4. **Verlo y bajarlo (E18).** La ruta sigue siendo del módulo, con su `[HasPermission]` y su feature, y delega en `IStoredFileService.OpenAsync` y en `StoredFileResults`: el permiso del uso antes y después de abrir, `no-store`, `nosniff`, el nombre con la extensión verificada y sin caracteres de formato, y el 404 del uso si falta.
5. **Liberarlo (E18).** En la UoW que quita el vínculo, `StoredFileWriter` marca `ReleasedAtUtc` y encola el borrado por el outbox de Wolverine. Su consumidor borra el original, la miniatura y la fila, y es idempotente.
- **La inspección PDF.** La entrada y la lectura de Formularios abren los PDF en un proceso del propio ejecutable de la Api. Sólo `PdfInspectionWorker` llama al parser de `FileDocumentInspection`. El proceso recibe sólo bytes, devuelve la clase de PDF y las páginas, y termina al superar el plazo, el tope del heap administrado o el presupuesto acumulado de asignaciones. El archivo temporal se libera aunque se corte ese proceso. Los demás usos conservan el rechazo de PDF cifrados. La revisión privada de WhatsApp conserva el que pide contraseña y puede leer el que sólo restringe permisos.
- **La red de seguridad (E18):** un trabajo recurrente de Hangfire, cada hora y una vez entre copias, confirma o borra lo subido sin confirmar (el diario, con una sola categoría y el dueño anotado) y vuelve a encolar lo liberado sin borrar. Confirma tanto el `StorageKey` como el `ThumbnailKey` de una fila, recorre por página y entra solo a las organizaciones que tienen algo ([concurrencia](concurrencia.md)).
- **El nombre** se guarda cifrado en todos los usos, con la mecánica de la [0065](../decisions/0065-contenido-del-chat-cifrado.md): no se busca ni se ordena en SQL.
- **En el front (E18):** una sola miniatura, el visor, el enlace de descarga y `useFileUpload`, en `src/shared/`.

## Prohibido
- Una entidad con `StorageKey` o `ThumbnailKey` fuera de `Domain/Files/` (E18): el archivo se registra una sola vez.
- Una limpieza propia (un worker, una tabla de pendientes o una categoría del diario por módulo): borra la cola cuando el dueño libera.
- Una descarga propia, sin `StoredFileResults` (E18): se pierde el permiso después de abrir, `nosniff` o el nombre limpio.
- Leer el tipo de la extensión, del nombre o de lo que declara el proveedor: sale del contenido.
- Quitar un vínculo sin liberar su archivo, o borrar del almacenamiento sin pasar por la cola.
- Una URL firmada o pública: el archivo sale solo por la Api, con el permiso de su uso.

## Copiá de
- `Domain/Files/StoredFile.cs` (E18): la entidad y su par de Plataforma.
- `Infrastructure/Files/FileIntake.cs` (E18): el camino de entrada.
- `Application/Modules/Forms/Services/FormsFileUseContributor.cs` (E18): un uso declarado, con su tope y quién lo lee.
- `StoredFileSafetyNetJob.cs` en `Infrastructure/Files/`: respaldo para los archivos liberados y el diario de cargas sin confirmar.

## Lo verifica
- `StoredFileArchitectureTests` (E18): ninguna entidad fuera de `Domain/Files/` tiene `StorageKey` ni `ThumbnailKey`, salvo los adjuntos del Asistente (`AssistantAttachmentBase`, `AssistantFileCleanup` y su par de Plataforma), en su lista de excepción hasta que pasen a la pieza.
- `FileContentInspectorTests` (E18): el tipo por el contenido, las medidas antes de decodificar, lo dañado o cifrado y el nombre sin U+202E.
- `StoredFileLifecycleTests` (E18): la entrada corta en el tope sin tocar la base, otra organización da 404, el borrado es idempotente y la red de seguridad recorre por página solo a quien tiene algo.

## Detalle
[ADR 0075](../decisions/0075-archivos-en-el-nucleo.md) · [concurrencia](concurrencia.md) (varias copias) · [antivirus, en la lista de lanzamiento](../operations/runbook.md#al-lanzar-un-producto)
