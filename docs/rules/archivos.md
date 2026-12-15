# Archivos: una sola pieza en el núcleo

**Regla:** un archivo vive solo en `StoredFiles` (o `PlatformStoredFiles`), y un módulo guarda solo el vínculo, con su `FileId`. Todo archivo entra por un solo camino, se ve por una sola pieza y lo borra la cola cuando su dueño lo libera ([ADR 0075](../decisions/0075-archivos-en-el-nucleo.md)).

## Cómo se hace
1. **Declarar el uso.** El módulo implementa `IFileUseContributor` en sus `Services` y lo registra en su composición: la clave (`forms:record`), los tipos que admite, de dónde sale su tope por archivo, si lleva miniatura, quién lo lee, su error de «no encontrado» y si se entrega en línea o adjunto.
2. Un uso nuevo no suma tabla, categoría del diario ni limpieza: todo archivo nuevo comparte las del núcleo.
3. **Entrar.** Fuera de toda unidad de trabajo, `IFileIntake` cuenta los bytes y corta en el tope, verifica el tipo real y las medidas con `IFileContentInspector`, deja el lugar del antivirus, guarda con `IFileStore` en streaming y arma la miniatura. Devuelve el archivo verificado o un motivo neutral, que el módulo traduce a su error.
4. **Agregarlo** dentro de la unidad de trabajo del dueño, con `StoredFileWriter`, junto con su vínculo. Después del commit, `IFileIntake.ConfirmAsync`; si no se guardó, `DiscardAsync`. Bajar de un proveedor y subir van siempre afuera de la transacción ([guardado](guardado.md)).
5. **Verlo y bajarlo.** La ruta es del módulo, con su permiso y su módulo habilitado, y delega en `IStoredFileService.OpenAsync` y en `StoredFileResults`: el permiso del uso antes y después de abrir, `no-store`, `nosniff`, el nombre con la extensión verificada y sin caracteres de formato, y el 404 del uso si falta.
6. **Liberarlo.** En la unidad de trabajo que quita el vínculo, `StoredFileWriter` marca `ReleasedAtUtc` y encola el borrado por el outbox. Su consumidor borra el original, la miniatura y la fila, y es idempotente.

### Detalles que importan

- Al encolar `DeleteStoredFiles`, usar siempre `IMessageQueue` dentro de la liberación. La base selecciona el transporte por lote y arranca en Wolverine. Tras un cambio de ruta, un archivo ya asignado se recupera por su transporte original. Una reserva pendiente, en revisión o diferida no gasta rescates. En la ruta RabbitMQ, conservar el vínculo entre cada ID, revisión y lote en la transacción de negocio. Cada reintento consulta los archivos que siguen liberados. El borrado es repetible por clave inmutable. Si vence la reserva, la siguiente entrega contabiliza el intento interrumpido al reemplazar el token. Si vence el plazo de ejecución, aplicar la misma política de reintentos. Mantener en revisión los efectos que ya requieran conciliación. Una vez agotado el lote, rescatar solo los pendientes por su ruta original. Conservar la asignación mientras exista el archivo liberado ([ADR 0083](../decisions/0083-transporte-rabbitmq.md)).
- **Medidas de una foto:** se leen del encabezado antes de decodificar; hasta 16.384 px de lado y 32 Mi px de área (`FileContentInspector`).
- **Quién lee:** lo decide la política del uso. En Formularios (`FormsFileUseContributor`), quien entra como empresa con el módulo prendido y `formrecords.read`, o quien cargó la respuesta, con `formrecords.create`, solo sobre la suya; y siempre que el archivo sea de ese vínculo.
- **La red de seguridad:** un trabajo recurrente, cada hora y una vez entre copias, confirma o borra lo subido sin confirmar (el diario, con una sola categoría y el dueño anotado) y vuelve a encolar lo liberado sin borrar. Cada archivo cuenta sus rescates (`CleanupAttempts`) y espera el doble entre uno y otro, hasta un día; después de `MaxRescueAttempts` (unos cinco días) no vuelve a la cola, queda la fila y sale un Warning con su id. Es una excepción acotada a la regla de no sumar columnas de reintento: sin ella, un borrado que falla siempre vuelve a la cola cada hora (KAN-707). Para reintentarlo, poné `CleanupAttempts` en 0 y `CleanupDueAtUtc` en null. Un archivo que falla no retiene a los demás de su lote. Recorre por página y entra solo a las organizaciones que tienen algo ([concurrencia](concurrencia.md)).
- **El nombre** se guarda cifrado en todos los usos, con la mecánica del [ADR 0065](../decisions/0065-contenido-del-chat-cifrado.md): no se busca ni se ordena en SQL.
- **En el front:** una sola miniatura, el visor, el enlace de descarga y `useFileUpload`, en `src/shared/`.
- **La inspección PDF.** La entrada y la lectura de Formularios abren los PDF en un proceso del propio ejecutable de la Api. Sólo `PdfInspectionWorker` llama al parser de `FileDocumentInspection`. El proceso recibe sólo bytes, devuelve la clase de PDF y las páginas, y termina al superar el plazo, el tope del heap administrado o el presupuesto acumulado de asignaciones. El archivo temporal se libera aunque se corte ese proceso. Los demás usos conservan el rechazo de PDF cifrados. La revisión privada de WhatsApp conserva el que pide contraseña y puede leer el que sólo restringe permisos.

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| Una entidad con `StorageKey` o `ThumbnailKey` fuera de `Domain/Files/` | el archivo se registra una sola vez | `StoredFileArchitectureTests` |
| Una limpieza propia (un worker, una tabla de pendientes o una categoría del diario por módulo) | borra la cola cuando el dueño libera | la revisión (ningún test) |
| Una descarga propia, sin `StoredFileResults` | se pierde el permiso después de abrir, `nosniff` o el nombre limpio | la revisión (ningún test) |
| Leer el tipo de la extensión, del nombre o de lo que declara el proveedor | sale del contenido | `FileContentInspectorTests` |
| Quitar un vínculo sin liberar su archivo, o borrar del almacenamiento sin la cola | quedarían archivos huérfanos | `StoredFileLifecycleTests` |
| Una URL firmada o pública | el archivo sale solo por la Api, con el permiso de su uso | la revisión (ningún test) |

| Excepción | Dónde | Motivo |
|---|---|---|
| `StorageKey` fuera de `Domain/Files/` | los adjuntos del Asistente (`AssistantAttachmentBase` y sus limpiezas) | anteriores a la pieza común; los declara `StoredFileArchitectureTests` hasta que pasen a ella |

## Copiá de
- `Domain/Files/StoredFile.cs`: la entidad y su par de Plataforma.
- `Infrastructure/Files/FileIntake.cs`: el camino de entrada.
- `Application/Modules/Forms/Services/FormsFileUseContributor.cs`: un uso declarado, con su tope y quién lo lee.
- `StoredFileSafetyNetJob.cs` en `Infrastructure/Files/`: la red de seguridad.

## Lo verifica

- `FileTransportCutoverTests` (E10) comprueba elección de transporte, reversión, competencia entre copias, validación de miembros y rescate con varios fallos.
- `DispatchOutboxMigrationTests` (E10) comprueba la protección del historial de rutas.
- `StoredFileArchitectureTests` (E18): ninguna entidad fuera de `Domain/Files/` tiene `StorageKey` ni `ThumbnailKey`, salvo las excepciones declaradas.
- `FileContentInspectorTests` (E18): el tipo por el contenido, las medidas antes de decodificar, lo dañado o cifrado y el nombre sin U+202E.
- `StoredFileLifecycleTests` (E18): la entrada corta en el tope sin tocar la base, otra organización da 404, el borrado es idempotente y la red de seguridad recorre por página.

## Detalle
[ADR 0075](../decisions/0075-archivos-en-el-nucleo.md) · [concurrencia](concurrencia.md) (varias copias) · [antivirus, en la lista de lanzamiento](../despliegue/azure.md#al-lanzar-un-producto)
