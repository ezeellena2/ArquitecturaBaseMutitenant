# Soporte y seguimiento de pedidos

En una organización, la persona puede [pedir ayuda y seguir un pedido](../manual/organizacion/soporte.mdx). En Plataforma, el operador puede [consultar la bandeja](../manual/plataforma/soporte.mdx). El pedido se guarda primero en la aplicación. Si Jira tarda o falla, la persona conserva su comprobante.

## Quién puede ver un pedido

Cada vez que Soporte vuelve a comprobar el acceso en la misma petición, `HelpdeskAccessGuard` renueva las generaciones antes de consultar el módulo y los permisos. Así descarta el contenido si otra copia revoca la lectura durante la consulta, aunque Redis conserve la entrada anterior. `HelpdeskReadPermissionChangeTests` lo comprueba para la lista y el detalle privado.

| Acceso | Qué permite |
| --- | --- |
| Organización con `helpdesk.request` | Crear y consultar los pedidos propios y seguidos de la membresía actual. Un enlace compartido permite abrir un pedido de otra persona de la misma organización mientras siga abierto. |
| Organización con `helpdesk.readall` | Consultar todos los pedidos de la organización, incluidos los privados. |
| Plataforma con `platform.helpdesk.manage` | Incluye lectura. Puede elegir el pedido correcto entre coincidencias verificadas o reanudar un envío frenado. Ambas decisiones exigen motivo, versión, segundo factor reciente y evento de seguridad. Solo desde la bandeja web, porque la elección requiere intervención humana. |
| Plataforma con `platform.helpdesk.read` | Leer la bandeja de todas las organizaciones. Abrir el detalle y cada captura registra por separado quién accedió, la organización, el pedido y su privacidad. |
| Plataforma con permiso de configuración | Ajustar [topes y conservación](../manual/plataforma/soporte-topes.mdx). Guardar requiere segundo factor reciente, motivo y versión vigente. |

Al actualizar, los dos permisos de la bandeja llegan a los operadores con `platform.operators.manage`, igual que los de Módulos e Integraciones. También se reparte `platform.helpdesk.manage`: nadie puede darse permisos a sí mismo y, con un solo operador, la instalación quedaría sin nadie que pueda intervenir una entrega frenada. Un permiso que alguien quitó no vuelve con la actualización. Si lo que se quitó es la lectura, tampoco llega la gestión, que la incluye. Lo comprueba `PlatformOperatorHelpdeskUpgradeTests`.

El servidor vuelve a comprobar el acceso. El título y el texto de un pedido privado no se incluyen en el registro de acceso. Una persona que sale de la organización y vuelve a entrar tiene un nuevo período de membresía. Sus pedidos anteriores ya no figuran en **Míos**.

## Configuración de Soporte

Desde [Configuración de Soporte](../manual/plataforma/soporte-topes.mdx), el operador ajusta el tamaño y la duración del video y los permisos de carga por persona y hora. Los presupuestos diario y mensual de clasificación se guardan en la misma edición. Cada ajuste omitido conserva su valor. Un cambio simultáneo exige releer la configuración. El [Asistente de Plataforma](asistente-acciones.md#cambios-preparados-en-plataforma) puede preparar el cambio de un tope (`helpdesk.settings.edit@1`) y contestar los vigentes (`platform_helpdesk_settings@1`). No guarda: el operador revisa, escribe el motivo y confirma con su segundo factor.

## Clasificación con IA

Con Soporte instalado, el circuito está registrado y nace sin efecto. Se ofrece cuando la conexión de Jira y la de [OpenRouter](plataforma-configuracion.md#integraciones--openrouter) están comprobadas, hay topes diario y mensual y en los dos entra el máximo de un pedido. `HelpdeskClassificationTermsResolver` decide lo mismo para `limits.classifies` y para autorizar. Paga solo Plataforma.

1. Al preparar el alta en Jira, `HelpdeskClassificationOfferCreator` guarda una autorización por pedido, con el modelo, la tarifa y los topes vigentes. No se emite otra, tampoco desde otra copia.
2. Se leen las prioridades y los componentes que admite Jira para ese proyecto y tipo. Si falta uno de los dos datos, o su lista pasa las 50 opciones, se clasifica solo con el otro. Si no queda ninguno, no se consulta ni se reserva. Con al menos uno, se reserva el máximo en el día y el mes y se consulta una sola vez, sin repetir ni cambiar de proveedor.
3. Salen el tipo, el título, el detalle y las opciones. `HelpdeskClassificationTextPolicy` oculta las direcciones web, los correos, los números largos y el valor escrito después de una clave o un código. Los nombres que alguien escribe en el texto salen. Es una reducción, no una garantía. También se clasifican los privados: la [especificación](../plans/soporte/spec-parte-contratos-y-pruebas.md) no los excluye.
4. El pedido va a Jira una vez, con la sugerencia si es válida. Si falta algo, vence el minuto o falla la red, va sin clasificar. El turno espera a que la consulta suelte la conexión, así la referencia de un cargo se guarda aunque haya vencido el minuto. Si el módulo se apagó o la organización se suspendió antes de llamar a Jira, el pedido vuelve a quedar pendiente sin gastar un intento.
5. La tarea diaria `helpdesk.daily` consulta el costo de cada respuesta en la cuenta y reemplaza la reserva. Libera las que vencieron sin usarse. Cada lectura tiene 15 segundos y la pasada, cinco minutos. Lo que no entra o todavía no tiene costo figura como pendiente en la tarea. Un rechazo que no se cobra (401, 402, 404 o 429) devuelve la reserva en el momento. Ante cualquier otra respuesta, o sin respuesta, se conserva el máximo hasta el cambio de período. Los tres primeros se registran como error y quedan en [Incidentes](#incidentes-de-sistema).

Cada copia atiende dos turnos de Soporte a la vez. `PlatformClassificationOutageGuard` deja de consultar cinco minutos tras tres esperas vencidas seguidas y después prueba un solo pedido. Es un circuito propio porque los clientes HTTP comunes lo tienen apagado a propósito ([ADR 0077](../decisions/0077-patrones-transversales-pre-e18.md)): ahí cada organización puede tener su cuenta, y acá la cuenta es una sola, de Plataforma.

Cuando Jira no permite clasificar, `classificationIssue` lleva el motivo a los topes de Plataforma y `limits.classifies` es falso. Solo pasa si no se puede clasificar ningún tipo de pedido. Si no se pudo leer Jira, Plataforma ve el motivo pero `classifies` sigue verdadero, porque el pedido todavía puede salir hacia la IA. `HelpdeskClassificationIssueReader` comparte esa lectura dos minutos entre copias, también si Jira no respondió, y probar la conexión la renueva. El envío siempre lee Jira de nuevo. `HelpdeskInstalledClassificationTests` recorre un proyecto sin componentes, sin el campo, sin prioridades y con más de 50.

El modelo, el proveedor, los tamaños y los precios máximos son `Helpdesk:Classification:*` ([despliegue](../despliegue/ia.md#la-clasificación-de-soporte)). `HelpdeskInstalledClassificationTests` recorre la aplicación instalada con la red simulada y `HelpdeskInstalledPortsTests` falla si un puerto de Soporte queda sin registrar.

## Pedidos parecidos y seguimiento

Al preparar un pedido compartido, la pantalla envía únicamente el título en el cuerpo de la consulta. El servidor busca desde el comienzo de las palabras del título y la descripción, sin distinguir acentos. Devuelve hasta tres coincidencias abiertas y compartidas de la organización, solo con número si existe, identificador, título y estado. Un pedido privado queda fuera incluso para su autor o para quien tiene lectura general.

La persona puede consultar el detalle aunque todavía no esté disponible **Sumarse**. La opción aparece solo si está [habilitada la escritura de adhesiones](../despliegue/jira.md#cómo-habilitar-adhesiones-entre-versiones) y el pedido lo permite. Hace falta `helpdesk.request` y la versión vigente. Si el pedido cambió o se cerró, hay que volver a leerlo. El servidor conserva la identidad y la participación en la aplicación. A Jira van el aviso de que alguien se sumó y la aclaración opcional tal como la escribió. El sistema no agrega datos personales. Quienes pueden leer el pedido también pueden leer ese comentario. Repetir la misma solicitud con su clave no agrega otro comentario.

El pedido pasa a **Míos** y se puede seguir leyendo al resolverse. Cada participante recibe las novedades posteriores a su adhesión y mantiene su propia lectura. Solo el autor puede confirmar la resolución. Al volver a entrar a la organización se necesita una nueva adhesión a un pedido que siga abierto.

## Incidentes de Sistema

Con Soporte habilitado, cada copia escucha su cola local y mira los errores que registra el código de la aplicación. El origen es la organización en la que trabajaba el pedido HTTP, con la plantilla de su ruta, o el proceso de fondo, sin importar qué ámbito la fijó. Lo del acceso personal, lo que no es de ninguna organización y lo que hace un operador, aunque haya entrado a una, es de Plataforma. Las fallas de una organización sin Soporte habilitado quedan solo en el registro técnico. Quedan afuera la base, las colas, Soporte y las excepciones encadenadas, cuyo origen no se puede asegurar. Una misma falla anotada por varios servicios del mismo pedido cuenta una vez, aunque el trabajo se reintente con la misma traza. Cada registro admitido lleva la huella y el ámbito originales. La cola admite 256 capturas por copia y cuenta los descartes sin bloquear al emisor. Una caída antes del guardado puede perder esas capturas. La recuperación por referencia parte del incidente ya guardado.

Plataforma configura el límite de altas diarias con el mismo permiso, segundo factor reciente, versión y motivo que los demás [topes de Soporte](../manual/plataforma/soporte-topes.mdx). El valor inicial de `HelpdeskSettingsLimits.DefaultDailyIncidentLimit` es 20. El servidor lee el valor vigente al dar de alta una huella. La cuenta se reinicia a medianoche UTC y se lleva por separado en cada organización y en Plataforma. Con cero se siguen contando y reabriendo incidentes existentes.

Con `helpdesk.readall`, la organización ve una proyección sin diagnóstico en **De todos**. La consulta de incidentes en Plataforma exige `platform.helpdesk.read`. Solo el detalle incluye tipo, categoría y código. La aplicación conserva la hora de la última falla para compararla con el cierre efectivo en SOP, incluso si recibe el historial después de la repetición.

En la simulación de SOP, Plataforma utiliza una referencia opaca del incidente. Para una organización se comprueban juntas las etiquetas de instalación, organización y pedido. El alta requiere una búsqueda completa sin coincidencias, la reserva del intento y la conexión general. Solo sale un resumen fijo con las etiquetas del ámbito correspondiente. Cada cierre admite una reapertura y un comentario. Ante una interrupción, otra copia comprueba el estado y el identificador antes de continuar. Un alta o comentario sin acuse se busca sin volver a enviarlo. La salida a Jira nace apagada con [`Helpdesk:IncidentWritesEnabled`](../despliegue/jira.md). Sin ella los incidentes se registran y se consultan en la aplicación. Al encenderla salen los de los últimos siete días. Los anteriores que nunca salieron quedan en la aplicación y se envían si la falla se repite.

## Avisos de Soporte por WhatsApp

Con `helpdesk.request`, cada persona elige si quiere recibir avisos de respuestas públicas, resoluciones y reaperturas en la organización actual. El número debe estar verificado para activar avisos. Las preferencias no se heredan al volver a entrar a la organización. Una credencial de integración no puede leerlas ni modificarlas.

En `/api/organization/helpdesk`, `GET notice-preferences` devuelve la configuración propia y su `version`. El `PUT` de las tres preferencias devuelve 200 con la versión nueva. Si se agrega `requestId` a la consulta, solo quien hizo el pedido o se sumó puede ver su silencio y la versión independiente `muteVersion`.

`PUT requests/{id}/mute` recibe esa versión en `version` y el instante futuro en `untilUtc`. Enviar `null` levanta el silencio. Omitir el campo devuelve 400. El 204 cierra el diálogo y obliga a consultar otra vez con `requestId` antes de editar el silencio. Un cambio simultáneo devuelve 409. El silencio solo afecta a ese participante y pedido en WhatsApp. La bandeja sigue activa.

## Buscar y continuar

La búsqueda se hace en el servidor, sobre todos los pedidos que permite el acceso. Con 1.000 coincidencias el total es exacto. A partir de 1.001 dice **más de 1.000**. **Ver más** sigue después de la última fila del orden elegido, incluso cuando varios pedidos tienen la misma fecha. La organización puede ordenar por asunto, estado, fecha, tipo o número. La posición se relee en cada tanda: si cambia el valor por el que se ordena, como el estado del último pedido visible, la lista sigue desde su lugar nuevo y hay que recargarla para ver los que quedaron en el medio. Si la última fila mostrada cambia de estado y sale del filtro, la tanda siguiente parte igual de su lugar. Lo comprueba `HelpdeskRequestSearchTests`. Al cambiar los filtros o el orden se empieza de nuevo.

## Canales

Los [permisos de lectura](#quién-puede-ver-un-pedido) determinan qué pedidos podés [consultar desde el Asistente](../manual/organizacion/soporte.mdx#consultar-desde-el-asistente) y cuáles se incluyen en los reportes. La credencial de integración con permiso explícito puede enviar un pedido compartido mediante `helpdesk.create@1`. El comprobante permite repetir la misma solicitud sin abrir otro pedido. Una credencial técnica no hereda el permiso por membresía. Las consultas del Asistente y de MCP usan los permisos vigentes al leer y al entregar.

En la [prueba con WhatsApp simulado](../manual/whatsapp/asistentes.mdx#comportamientos-no-obvios), Internos permite consultar **Míos**, las respuestas a pedidos propios del período vigente y los topes con una cuenta de empresa vinculada. Con `helpdesk.readall` suma **De todos** y el reporte. Las listas van de a cinco, con el enlace de cada pedido. En **De todos**, `HelpdeskReadSource` reemplaza por «Pedido privado» el título de todo privado, también el propio. La ficha por identificador queda en la app. La consulta no confirma la lectura.

Desde ese mismo chat, un empleado puede mandar un pedido compartido con [el botón de su Asistente](asistente-whatsapp.md#confirmar-con-un-botón). Es `helpdesk.create@2`, la misma propuesta de la app, y la guarda `HelpdeskActionWriter` con origen WhatsApp, su comprobante y una entrada de auditoría «por WhatsApp» sin el título ni el texto. Un pedido privado, con adjuntos, parecido a otro abierto o con un detalle largo se termina en la app. Un cliente de la organización no ve ni crea pedidos. Nace apagado.

### Seguir un pedido desde el Asistente

`HelpdeskThreadActionSource` declara cuatro acciones sobre un pedido que ya existe. Lo encuentra por identificador, número o título entre los que esa persona puede ver (`HelpdeskThreadResolver`), con las mismas capacidades de la ficha. Con varios parecidos devuelve `Helpdesk.Request.Ambiguous` y, si el pedido no admite el cambio, `Helpdesk.Request.NotAllowed`. Entran registradas y sin ofrecer hasta su [calificación](../guides/agregar-una-accion-al-asistente.md).

| Acción | App | WhatsApp interno | MCP |
| --- | --- | --- | --- |
| `helpdesk.reply@1` | botón | botón | no: es la voz de quien participa |
| `helpdesk.confirm@1` | botón, atado a la resolución que se mostró | botón | no: solo el autor |
| `helpdesk.join@1` | botón, atado a la versión que se mostró | botón | no: la participación es personal |
| `helpdesk.remove@1` | abre la confirmación de la ficha | enlace | no: no se puede deshacer |

- **Un solo efecto.** La pantalla y el botón del chat usan la clave de la propuesta. `HelpdeskThreadActionWriter` guarda con los servicios de la pantalla y su mismo comprobante (`helpdesk:message`).
- **Lo privado.** Por WhatsApp va solo el aviso con el enlace, sin título, número ni texto.
- **Auditoría.** Lo confirmado por WhatsApp deja una entrada del pedido «por WhatsApp», sin contenido (`HelpdeskChannelWriter`).
- Lo comprueban `AssistantActionContractTests.Thread.cs`, `WhatsAppActionButtonTests.Helpdesk.cs` y, en el front, `AssistantThread.test.tsx`.

En el WhatsApp de Plataforma no se pueden consultar pedidos ni crearlos escribiendo un mensaje libre. Si Plataforma habilitó la opción, la persona puede [iniciar un pedido guiado desde el menú](../manual/whatsapp/whatsapp-de-la-plataforma.mdx#paso-a-paso). Necesita una cuenta activa, el teléfono verificado, una membresía activa en la organización y el permiso `helpdesk.request`. Contestar un aviso solo devuelve el enlace al pedido si todavía tiene acceso.

### Consultas

| Consulta | Asistente | MCP de la organización |
| --- | --- | --- |
| Pedidos propios y ficha | `my_helpdesk_requests@1` y `my_helpdesk_request@1` con `helpdesk.request`, período vigente y visibilidad del pedido | Sin identidad de miembro, no se ofrecen |
| Novedades y respuestas | `my_helpdesk_requests@1` con `onlyUnseen` para Míos, hasta cinco por consulta. `my_helpdesk_messages@1` para hasta cinco respuestas de Soporte a un pedido propio de la membresía actual | `org_helpdesk_request@1` con `helpdesk.readall` solo para un pedido compartido de la organización |
| Lista y recuento de la organización | `org_helpdesk_requests@1` y reporte `helpdesk_requests@1` con `helpdesk.readall` | Mismo alcance con permiso asignado a la credencial |
| Topes | `org_helpdesk_limits@1` con `helpdesk.request` | Mismo permiso, sin consultar pedidos |
| Bandeja y resumen | `platform_helpdesk_requests@1` y `platform_helpdesk_summary@1` con `platform.helpdesk.read`. La ficha relee una fila de bandeja | Sin acceso a Plataforma |

Los canales omiten descripción y capturas. Un título privado ajeno se reemplaza por «Pedido privado» y no se busca por el título real. La lista conserva los plazos de retención. El reporte agrupa sobre todos los pedidos visibles y devuelve hasta 50 filas. Las cantidades reflejan lo conservado.

### `org_helpdesk_limits_v1`

Llamada `{"name":"org_helpdesk_limits_v1","arguments":{}}`. Respuesta `{"value":{"requestsPerHour":3,"maxCaptures":5,"maxCaptureMegabytes":5,"captureTypes":["image/png","image/jpeg"],"storageAvailable":true}}`.

### `org_helpdesk_request_v1`

Devuelve el enlace y hasta cinco respuestas vigentes que Soporte publicó para el cliente, de más reciente a más antigua. Si aún no hay respuestas, la lista está vacía. No devuelve comentarios de participantes, datos de autor, adjuntos ni comprobantes de lectura. Consultar no modifica las novedades. Abrir el enlace requiere una sesión autorizada en la app.

Llamada `{"name":"org_helpdesk_request_v1","arguments":{"id":"12345678-1234-4234-8234-123456789abc"}}`. Respuesta `{"value":{"url":"/org/soporte/12345678-1234-4234-8234-123456789abc","items":[{"text":"Ya podés volver a descargar el informe.","createdAtUtc":"2026-12-30T15:00:00Z"}]}}`.

### `org_helpdesk_requests_v1`

Llamada `{"name":"org_helpdesk_requests_v1","arguments":{"status":"Open","search":"planilla"}}`. Respuesta `{"value":{"items":[],"hasMore":false,"totalCount":0,"totalCapped":false}}`.

### `helpdesk_requests_v1`

Llamada `{"name":"helpdesk_requests_v1","arguments":{"metrics":[{"key":"count"}],"groupBy":[{"dimension":"type"}]}}`. Respuesta `{"columns":[{"key":"type"},{"key":"count"}],"rows":[["Problem",3]],"totalRows":1,"truncated":false}`.

## Cómo se guarda y se entrega

1. La API comprueba permisos, disponibilidad, formato de las capturas y cupo. Guarda el pedido y el turno de envío en la misma transacción. La clave de idempotencia evita duplicar el alta si se pierde la respuesta.
2. El turno `helpdesk.sync-requests` actualiza la fila de Plataforma por revisión. El detalle se consulta en la organización de origen. Las capturas se referencian desde el registro común de archivos.
3. El envío usa la [cuenta técnica compartida de Plataforma](../despliegue/jira.md). Jira la pone como informante al crear y el alta no envía ese dato, que exigiría otro permiso. Soporte conserva el proyecto SOP, los tipos y la etiqueta de instalación. Si se pierde el acuse o se reanuda una entrega sin vínculo, antes de repetir el alta hacen falta dos búsquedas vacías fiables separadas por al menos cinco minutos. La bandeja y la cola aplican el mismo control de página completa. Una advertencia, un error, una página parcial o datos de paginación incompatibles no cuentan como ausencia. Lo comprueba `JiraTicketClientTests` con respuestas simuladas. La campana puede avisar al operador de entregas demoradas sin mostrar el título.
4. Una señal firmada inicia la relectura. Un borrado confirmado se registra directamente. Los avisos en vivo hacen que el navegador consulte con los permisos actuales. Llegan al autor, a quienes se sumaron y a quienes leen todos los pedidos, también al confirmarse una respuesta. La bandeja de Plataforma no los recibe.
5. El trabajo diario contrasta cambios y retira pedidos vencidos. Durante el mantenimiento de una organización espera al siguiente recorrido. Apagar el módulo mantiene la conservación de los datos.

## Video de un pedido

La persona puede [revisar y subir un MP4, un MOV o un WebM](../manual/organizacion/soporte.mdx#revisar-y-subir-el-video) además de las capturas. Los tres pasan por `LocalVideoSanitizer`, aislado y con los mismos topes, y se guardan como MP4. La reserva conserva el formato que se va a subir. Durante un despliegue, una copia anterior puede rechazar un MOV o un WebM al terminar la carga, sin guardar nada, y se puede volver a intentar. La reserva pertenece a una organización, una cuenta y un período de acceso. La versión saneada se vincula una sola vez al confirmar el pedido. Las partes y las cargas abandonadas se limpian por separado. El archivo vinculado se retira con el pedido.

La reproducción exige una sesión vigente y un permiso breve para ese archivo. Cada tramo vuelve a consultar el acceso al pedido, también en la [bandeja de Plataforma](../manual/plataforma/soporte.mdx). El aviso de un pedido no habilita la reproducción.

## Conversación y lectura en S2

El trabajo está en curso. El pedido conserva las respuestas dentro de la organización. Una baja de cuenta retira la identificación del autor y frena las respuestas que todavía no se entregaron. Al eliminar el pedido se eliminan también sus mensajes y novedades.

Para publicar una respuesta, Soporte empieza el comentario con `#cliente` y un espacio. Las notas internas quedan fuera de la conversación. De un comentario con listas, menciones, enlaces o imágenes se toma el texto. Si una página llega incompleta, se conserva el último historial confirmado. Al reabrir se usa la primera transición a una columna en curso que ofrece Jira o, si no hay, la primera por hacer. Si Jira no ofrece ninguna, o rechaza el comentario, el envío queda detenido: la persona lo ve en su mensaje, el texto se conserva y Plataforma puede reanudarlo desde la bandeja. Una caída pasajera se reintenta sola. Lo comprueba `HelpdeskConfirmationTests`. Una respuesta a la que se le quitó la marca deja de verse en cuanto se verifica el retiro. Los comentarios de la cuenta técnica sirven para reconocer envíos propios con identificador coincidente.

La lectura se registra por pedido, persona y período de membresía. Un comprobante viejo no retrocede la lectura. Las resoluciones y reaperturas tienen identificadores propios. La confirmación del autor corresponde a la resolución vigente y tiene un plazo inicial de siete días, configurable entre uno y noventa.

## Rutas y pruebas

| Ruta | Uso |
| --- | --- |
| `/api/organization/helpdesk` | Límites, pedidos propios, todos los autorizados, alta, detalle y capturas. |
| `/api/platform/helpdesk/requests` | Bandeja, detalle y capturas. |
| `/api/platform/helpdesk/requests/{id}/intervention` | [Consultar la acción disponible y confirmarla](../manual/plataforma/soporte.mdx#revisar-una-entrega-a-jira). El trabajo pendiente vuelve a la cola común sin repetir el alta. |
| `/api/platform/helpdesk/settings` | Lectura y actualización de topes. |
| `/webhooks/helpdesk/jira` | Recepción técnica de señales firmadas. |

## Carpetas

| Carpeta | Responsabilidad |
| --- | --- |
| `Domain/Helpdesk/` | Pedido, período de membresía, visibilidad, topes y transiciones. |
| `Application/Modules/Helpdesk/` | Autorización, alta, detalle, sincronización y conservación. |
| `Infrastructure/Modules/Helpdesk/` | Consultas, guardado, transporte, tarea diaria y cliente de Jira. |
| `Api/Modules/Helpdesk/` | Rutas de la organización, de Plataforma y recepción de señales. |
| `src/modules/helpdesk/` del front | Listas, formulario, paneles, accesos y traducciones. |

## Lo verifica

Los topes y su aplicación se verifican con `HelpdeskSettingsPersistenceTests`, `HelpdeskVideoJourneyTests` y `HelpdeskPlatformBudgetTests`. El saldo de Plataforma y la conciliación se comprueban con `PlatformClassificationStoreTests`.

Para SP-13, `HelpdeskMcpReadTests`, `AssistantToolsExecutionTests` y `HelpdeskRequestDatasetTests` comprueban las lecturas, las denegaciones y los totales. Probá dos organizaciones, el retiro de permisos con el detalle abierto, una baja y reingreso, la última plaza simultánea y la pérdida de confirmación. Los casos de referencia están en `HelpdeskRequestPersistenceTests`, `HelpdeskInboxTests`, `HelpdeskDeliveryTests` y `HelpdeskRetentionTests`. Para sacar el módulo completo seguí la [guía de retiro](../guides/quitar-soporte.md).
