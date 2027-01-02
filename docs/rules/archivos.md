# Archivos: una sola pieza en el núcleo

**Regla:** el núcleo registra los metadatos de cada archivo persistido en `StoredFiles` o `PlatformStoredFiles` y guarda su contenido con `IFileStore`. El módulo conserva el vínculo por `FileId`. La cola puede borrar el archivo cuando terminan el uso original y los vínculos que lo retienen ([ADR 0075](../decisions/0075-archivos-en-el-nucleo.md)).

**La vida de un archivo, de la subida al borrado:**

```mermaid
flowchart TD
  A["Llega el archivo: se mide y se mira qué es"]
  A -->|"No se admite"| B["Se rechaza"]
  A -->|"Se admite"| C["Guardado, sin confirmar"]
  C -->|"Se guardó su vínculo"| D["En uso"]
  C -->|"No se guardó"| F["Se borra"]
  D -->|"Se suelta el último uso"| E["Liberado, a la espera del borrado"]
  E -->|"Lo toma la cola"| F
```

## Cómo se hace
1. **Declarar el uso.** El módulo implementa `IFileUseContributor` en sus `Services` y lo registra en su composición: la clave (`forms:record`), los tipos que admite, de dónde sale su tope por archivo, si lleva miniatura, si pide limpiar imágenes (`ImageSanitization`, con medidas máximas opcionales), quién lo lee, su error de «no encontrado» y si se entrega en línea o adjunto.
2. Un uso nuevo no suma tabla, categoría del diario ni limpieza: todo archivo nuevo comparte las del núcleo.
3. **Entrar.** Fuera de la transacción, `IFileIntake` limita la lectura en un búfer privado, contrasta tamaño y hash si se declararon, e inspecciona el contenido antes de limpiarlo (si el uso declara `ImageSanitization`), guardarlo y generar la miniatura si corresponde. El punto para integrar un antivirus sigue pendiente de proveedor.
4. **Agregarlo** dentro de la unidad de trabajo del dueño, con `StoredFileWriter`, junto con su vínculo. Después del commit, `IFileIntake.ConfirmAsync`; si no se guardó, `DiscardAsync`. Bajar de un proveedor y subir van siempre afuera de la transacción ([guardado](guardado.md)).
5. **Verlo y bajarlo.** La ruta autoriza el uso y delega en `IStoredFileService.OpenAsync`. Antes y después de abrir el contenido se verifican el permiso y la identidad del archivo. Si dejan de coincidir se cierra el flujo y se devuelve el mismo 404. `StoredFileResults.ToFileResult` aplica `no-store` y `nosniff`.
6. **Liberarlo.** En la transacción del dueño, `StoredFileWriter.ReleaseAsync` libera el uso original y `ReleaseRetainedAsync` quita un vínculo retenido. Solo se encola el borrado cuando ya se puede liberar el archivo. El consumidor borra el original, la miniatura y la fila de forma idempotente.

### Detalles que importan
- Al encolar `DeleteStoredFiles`, usar siempre `IMessageQueue` dentro de la liberación. La transacción guarda en PostgreSQL el lote, cada ID y su revisión para RabbitMQ. Si la ruta está inactiva o exige el transporte anterior, la transacción falla. Cada pedido reintenta solo durante un día, con una hora de espera como mucho. Mientras tanto no gasta rescates. Cada reintento consulta los archivos que siguen liberados. El borrado es repetible por clave inmutable. Si vence la reserva, la siguiente entrega contabiliza el intento interrumpido al reemplazar el token. Si vence el plazo de ejecución o se apaga la copia, confirmar igual lo ya borrado y aplicar la misma política de reintentos. Cada archivo tiene diez segundos para que conteste el almacén, así uno colgado no gasta el plazo de su lote. El rescate toma solo los pendientes de un pedido que falló, quedó en revisión, tiene la reserva vencida o se perdió con la cola de RabbitMQ (un día después de cuando se esperaba): cierra ese pedido y emite la revisión siguiente en la misma transacción, así una entrega vieja no lo repite. Conservar la asignación mientras exista el archivo liberado ([ADR 0083](../decisions/0083-transporte-rabbitmq.md)).
- **Medidas de una foto:** se leen del encabezado antes de decodificar; hasta 16.384 px de lado y 32 Mi px de área (`FileContentInspector`).
- **Limpiar imágenes al subirlas (`ImageSanitization`):** lo pide cada uso, y el que no lo declara guarda los bytes originales intactos. Se pide cuando una imagen la va a ver otra persona o sale hacia afuera, como las capturas de Soporte o el logo de Marca. `FileIntake` y `FileImageSanitizer` la enderezan según la orientación que trae anotada, convierten los colores a sRGB **antes** de quitar el perfil ICC (salvo en un PNG que solo anota un gamma cercano a 2,2, que los navegadores muestran tal cual), la achican en proporción si el uso declara `MaxWidth` o `MaxHeight` (sin agrandar salvo que el uso exija un cuadrado de tamaño exacto), la vuelven a codificar y recalculan hash, peso y medidas sobre la limpia. La orientación de un PNG la lee `PngOrientation`, porque Skia no la mira. **Qué se pierde:** los datos de cámara y demás metadatos (ubicación, marca, modelo, fecha, orientación, XMP, IPTC, comentarios, perfil ICC y bytes agregados al final), lo que alguien borró con goma y seguía escondido bajo lo transparente, los cuadros extra de una imagen animada y la compresión original de un JPEG (queda en calidad 85). PNG y WebP conservan el fondo transparente. JPEG y PNG conservan su formato, y un WebP, solo en los usos que lo admiten, queda como PNG.
- **Límites de la limpieza:** el tope de peso se mira sobre lo que llega, porque la limpia puede pesar más, sobre todo un WebP que pasa a PNG. Soporta 10 MB y los 32 Mi px del núcleo. Corre de a una imagen por vez en cada copia de la Api, como `BoundedPdfReader`: la más grande ocupa unos 330 MB si es una foto girada y hasta 390 MB si es un PNG entrelazado de 16 bits. Si el disco falla al guardarla, la subida termina en un error del servidor y nunca en una imagen dañada.
- **Quién lee:** lo decide la política del uso. En Formularios (`FormsFileUseContributor`), quien entra como empresa con el módulo prendido y `formrecords.read`, o quien cargó la respuesta, con `formrecords.create`, solo sobre la suya; y siempre que el archivo sea de ese vínculo.
- **La red de seguridad:** un trabajo recurrente, una vez por día entre copias, confirma o borra lo subido sin confirmar (el diario, con una sola categoría y el dueño anotado), descarta la anotación de esa categoría que una caída dejó a medio escribir y vuelve a encolar lo liberado que nadie está borrando. Eso último lo hace también cada copia al arrancar, así no depende de que el trabajo esté encendido. El diario espera 24 horas. Cada archivo cuenta sus rescates (`CleanupAttempts`) y espera el doble entre uno y otro, hasta la pasada siguiente; después de `MaxRescueAttempts` (unas tres semanas) no vuelve a la cola, queda la fila y sale un Warning con su id. Es una excepción acotada a la regla de no sumar columnas de reintento: sin ella, un borrado que falla siempre volvería a la cola en cada pasada (KAN-707). Para reintentarlo, poné `CleanupAttempts` en 0 y `CleanupDueAtUtc` en null. Un archivo que falla no retiene a los demás de su lote. Recorre por página y abre una unidad de trabajo solo para los dueños con algo vencido, también en Plataforma ([concurrencia](concurrencia.md)).
- **El nombre** se guarda cifrado en todos los usos, con la mecánica del [ADR 0065](../decisions/0065-contenido-del-chat-cifrado.md): no se busca ni se ordena en SQL.
- **En el front:** una sola miniatura, el visor, el enlace de descarga y `useFileUpload`, en `src/shared/`.
- **Descarga generada al vuelo.** Un reporte o plantilla que implementa `IGeneratedFileResponse` usa la sobrecarga de `ToFileResult` para adjuntos. No necesita un registro permanente solo para enviarlo.
- **La inspección PDF.** La entrada y la lectura de Formularios abren los PDF en un proceso del propio ejecutable de la Api. Sólo `PdfInspectionWorker` llama al parser de `FileDocumentInspection`. El proceso recibe sólo bytes, devuelve la clase de PDF y las páginas, y termina al superar el plazo, el tope del heap administrado o el presupuesto acumulado de asignaciones. El archivo temporal se libera aunque se corte ese proceso. Los demás usos conservan el rechazo de PDF cifrados. La revisión privada de WhatsApp conserva el que pide contraseña y puede leer el que sólo restringe permisos.

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| Una entidad con `StorageKey` o `ThumbnailKey` fuera de `Domain/Files/` | el archivo se registra una sola vez | el [arnés del cambio](../guides/reglas-del-cambio.md) reconoce herencia directa de `Entity`. `StoredFileArchitectureTests` comprueba también la indirecta |
| Usar SkiaSharp u OpenMcdf en Application | la inspección pertenece a Infrastructure | el arnés detecta directivas `using` y `StoredFileArchitectureTests` comprueba las dependencias compiladas |
| Crear otra cola, trabajo o categoría de borrado para archivos de `StoredFiles` | el módulo decide cuándo liberar el vínculo y el núcleo borra al quedar libre | el arnés avisa por nombres de trabajos y entidades de limpieza. `StoredFileLifecycleTests` prueba la liberación. Revisá las otras vías de borrado |
| Una descarga propia, sin `StoredFileResults` | se pueden perder las cabeceras comunes | el arnés avisa ante entregas HTTP directas. `StoredFileServiceTests` comprueba la autorización al abrir |
| Darle a Skia dónde escribir sin pasar por `FileImageWriter` | si Skia se entera de que el disco falló, termina el proceso entero de la Api | `FileContentInspectorTests` prueba el disco lleno al limpiar. Un uso nuevo se mira en la revisión |
| Confiar solo en el nombre o el tipo declarado | el contenido real puede ser distinto | `FileContentInspectorTests` y `FileIntakeTests` |
| Quitar un vínculo sin liberarlo, o borrar un archivo confirmado por fuera de la cola | pueden quedar archivos huérfanos o perderse uno retenido | el arnés avisa ante escrituras o borrados directos reconocidos en módulos. `StoredFileLifecycleTests` prueba la liberación |
| Exponer un archivo privado con una URL pública o firmada que evite el control de la API | el archivo sale solo por la Api, con el permiso de su uso | `FormRecordIsolationTests` y `WhatsAppInboxTests` prueban la descarga privada, el rechazo sin sesión y el vínculo. Revisá también que ningún proveedor entregue acceso directo |

| Excepción | Dónde | Motivo |
|---|---|---|
| `StorageKey` fuera de `Domain/Files/` | los adjuntos del Asistente (`AssistantAttachmentBase` y sus limpiezas) | anteriores a la pieza común; los declara `StoredFileArchitectureTests` hasta que pasen a ella |
| Redimensionar al alza | Solo el ícono PNG cuadrado de Marca, entre 64 y 255 px de lado | El navegador recibe siempre un PNG de 256 × 256. El logo conserva sus proporciones y nunca se agranda. El servidor selecciona la variante. Si falta o es desconocida, se rechaza el archivo. |
| Bytes en una tabla y no en `StoredFiles` | el logo de la página pública (`PublicPage.LogoBytes`, hasta 512 KB) | es una copia para la versión anterior de la aplicación. El original está en Marca, y la columna se retira cuando no queden logos viejos |
| Sin `no-store` al entregar | el logo y el ícono de Marca (`ToRevalidatedImageResult`) | se ven en cada pantalla: el navegador los guarda, vuelve a preguntar y recibe 304. La clave cambia con la imagen |

## Copiá de
- `Domain/Files/StoredFile.cs`: la entidad y su par de Plataforma.
- `Infrastructure/Files/FileIntake.cs`: el camino de entrada.
- `Application/Modules/Forms/Services/FormsFileUseContributor.cs`: un uso declarado, con su tope y quién lo lee.
- `StoredFileSafetyNetJob.cs` en `Infrastructure/Files/`: la red de seguridad.

## Lo verifica
- `DispatchCutoverTests` (E10) comprueba el corte de la ruta, la competencia entre copias, la validación de miembros y el rescate de lo que falló, quedó en revisión o tiene la reserva vencida, hasta el último intento.
- `DispatchOutboxMigrationTests` (E10) comprueba la protección del historial de rutas.
- `StoredFileArchitectureTests` (E18): ninguna entidad fuera de `Domain/Files/` tiene `StorageKey` ni `ThumbnailKey`, salvo las excepciones declaradas.
- `FileContentInspectorTests` (E18): el tipo por el contenido, las medidas antes de decodificar, lo dañado o cifrado, el nombre sin U+202E, y que la limpieza de imágenes corra de a una por copia y no confunda un disco lleno con una imagen dañada.
- `BrandImageTests` (E18, Marca B7) comprueba que el registro de `brand:image` distingue logo e ícono. `FileIntakeTests` (E18) verifica las variantes, los límites de entrada y salida, el tamaño exacto del ícono y la medición de los píxeles visibles.
- `FileIntakeTests` (E18) comprueba el tope de lectura, los datos del proveedor y la limpieza opcional de imágenes (las ocho orientaciones, los datos de cámara, la transparencia y su borde, lo borrado con goma, la conversión a sRGB, el gamma de un PNG, el paso de WebP a PNG, el achicado, el tope de peso sobre lo que llega y los bytes intactos sin limpieza). `PngOrientationTests` (E18) comprueba cuándo se gira un PNG, y `FileImageMemoryTests` (E18), cuánta memoria toma la imagen más grande y que se libere. `StoredFileServiceTests` (E18) comprueba la segunda autorización, el cierre del flujo y el 404.
- `StoredFileLifecycleTests` (E18) comprueba los vínculos retenidos, la transacción de liberación, los reintentos, el avance de un lote cortado y el recorrido por páginas. `LocalFileStoreTests` (E10) comprueba qué anotaciones cortadas se descartan.

## Detalle
[ADR 0075](../decisions/0075-archivos-en-el-nucleo.md) · [concurrencia](concurrencia.md) (varias copias) · [antivirus, en la lista de lanzamiento](../despliegue/azure.md#al-lanzar-un-producto)
