# Soporte · Contratos y pruebas de lo que sigue

**Estado:** pendiente · parte de la [spec](spec.md). S1 está completa en la spec. Acá, el contrato de S2 a S7, los nueve controles que salieron de [revisar ArquitecturaBase](revision.md#contraste-de-los-nueve-hallazgos) (H1 a H9) y las cinco pruebas que cruzan entregas (X1 a X5). El [plan](plan.md) dice qué tarea los cumple.

Cada entrega confirma su contrato en su propio K, contra el código de ese momento. Lo de abajo fija qué hace y qué no puede faltar.

## Contrato de las entregas siguientes

Rutas relativas a `/api/organization/helpdesk`, con las mismas reglas que S1. Todo `POST` que escribe lleva `[Idempotent]`.

### Conversar · S2

**K2 · 30/12.** Se conserva la versión de S1 para el cliente anterior. El detalle de Organización suma `version`, `resolution` (identificador de la resolución vigente o nulo), `confirmUntilUtc` (fecha UTC o nula) y en `can` los indicadores `reply`, `confirm`, `delete` y `refresh`. El servidor vuelve a calcularlos con la sesión vigente. Un vínculo dudoso detiene las salidas. Actualizar pide una lectura, nunca un segundo envío.

La página de mensajes devuelve `items`, `nextCursor`, `hasMore`, `seenRevision` y `receipt`. Cada mensaje trae `id`, `authorName`, `fromSupport`, `text`, `createdAtUtc`, `editedAtUtc` opcional y `deliveryState` de S1. Un lector sin participación recibe el comprobante y la revisión en nulo. El acuse se liga a organización, pedido, cuenta y período. Se conserva el orden por revisión del hilo, separado de la revisión de la cola. Confirmar exige el identificador de resolución vigente. Al indicar que sigue pasando se requieren de 1 a 3.985 caracteres de explicación. Plataforma puede fijar `confirmationDays` de 1 a 90 días, inicialmente 7, como en ArquitecturaBase. Borrar recibe `version` por consulta.

«Míos» acepta `onlyUnseen` opcional, con contador `unseen` y marca booleana por fila. Una edición o un retiro no suman avisos. El historial completo usa la identidad del cambio, nunca solo el estado final. Ante páginas incompletas se conserva el corte anterior y se oculta de inmediato lo explícitamente retirado. Para responder, la cuenta técnica debe coincidir con el autor del comentario y la marca propia del mensaje para reconocer un acuse. La misma marca escrita por otra cuenta no basta.

| Ruta | Quién | Entra | Sale |
|---|---|---|---|
| `GET requests/{id}/messages` | D1 | `after?`, `pageSize` | 200 · mensajes en orden: de quién, cuándo, si se editó y si ya salió. Cursor y comprobante de lectura (H5) |
| `POST requests/{id}/replies` | autor o quien lo sigue, si no está borrado. Si lo abrió una integración o el autor ya no está, quien tiene `helpdesk.readall` | `text` (4.000) | 202 · el mensaje |
| `PUT requests/{id}/seen` | participante | `seenRevision`, `receipt` | 204 |
| `POST requests/{id}/confirmation` | el autor, un problema resuelto y en plazo | `fixed`, `resolution` y `text` si sigue pasando | 202 |
| `POST requests/{id}/refresh` | D1 | — | 202 · se vuelve a leer el ticket |
| `DELETE requests/{id}` | el autor o `helpdesk.delete`, si está cerrado | `version` | 204 · nunca borra en Jira |

- `GET own-requests` suma `unseen` y marca cada fila con novedades: son de cada persona.
- **Solo se publica lo que Soporte marca con `#cliente`** al empezar un comentario, y solo si no lo escribió nuestra cuenta de servicio. El resto es interno y no llega a ningún lado. Lo que escribe una persona sale a Jira detrás de una cabecera nuestra: si alguien empieza su respuesta con `#cliente`, sigue siendo suya y nunca pasa por Soporte.
- **`helpdesk.delete` incluye `helpdesk.readall`,** y si puede verlo se mira antes que el estado y la versión: nadie se entera de un privado probando borrarlo.
- La bandeja le recuerda al operador: «Empezá el comentario con #cliente para que le llegue».
- **Datos:** `tenant.HelpdeskMessages`, `tenant.HelpdeskFacts` (respuesta, resolución o reapertura, con id propio, episodio y fecha), la revisión vista en cada participante, y el episodio, el plazo y el corte de lectura en el pedido. `HelpdeskSettings` suma los días para contestar «¿Se arregló?», 7 de entrada.
- **Las novedades.** Con el historial de avisos ya en `main` ([N1](../notificaciones/etapas/n01-bandeja/spec.md)), quien guarda el hecho llama en la misma transacción a `INoticeHistoryWriter`, una vez por participante y con el id del hecho. Soporte implementa `INoticeHistorySource`: qué puede ver todavía esa persona, el enlace y el texto, sin el asunto de un privado. **Sin N1,** `HelpdeskNotificationSource` arma en la campana de hoy un aviso por pedido y episodio con algo sin ver. Se hace una de las dos, no las dos.

### Avisos por WhatsApp · S2b

| Ruta | Quién | Entra | Sale |
|---|---|---|---|
| `GET` y `PUT notice-preferences` | la propia persona, en su período | respuesta, resolución y reapertura, con `version` | 200 |
| `PUT requests/{id}/mute` | participante | `untilUtc?` | 204 |

- **Por dónde sale.** Un puerto nuevo del núcleo, `IServiceNoticeSender`. `IAccountNoticeChannel` ya manda por ese número, pero es de los avisos de la cuenta: va siempre con plantilla y no dice por qué no salió. El nuevo: «avisale a esta cuenta por el número de la plataforma». WhatsApp lo implementa: busca el teléfono verificado, manda texto si la ventana de 24 horas está abierta y si no, la plantilla. Sin teléfono, plantilla o número, devuelve el motivo y queda la campana. Sin WhatsApp instalado, contesta «no disponible».
- **Quién decide.** Otro puerto, `IServiceNoticePreference`. Lo implementa Soporte con sus tres interruptores y el silencio por pedido. N8 y N11 lo reemplazan sin tocar quien manda.
- **Plantilla `soporte_novedad`,** Utility. Es: «Hay novedades en un pedido de soporte de {{1}} en ArquitecturaBase. Podés verlas con el botón.», botón «Ver pedido». En: «There is an update on a support request from {{1}} in ArquitecturaBase. You can view it using the button.», botón «View request». Es el texto que aprobó Meta: cambiarlo es mandarla de nuevo. `{{1}}` es la organización y no va al final, porque Meta lo rechaza. Nunca lleva el asunto, el texto ni archivos. **El botón lleva fija la dirección pública de la instalación,** así que la de prueba y la de producción se aprueban por separado, y al programar S2b suma sus filas en [plantillas](../../operations/whatsapp-plantillas.md).
- **Si contestan el aviso,** esa respuesta no entra al pedido: se contesta con el enlace. Sumarla al pedido se decide cuando S2b esté andando.
- **Datos:** `tenant.HelpdeskNoticePreferences`, `tenant.HelpdeskNoticeDeliveries` (qué hechos cubrió cada envío) y el silencio en el participante. Al terminar el período se borran.

### Parecidos · S4

| Ruta | Quién | Entra | Sale |
|---|---|---|---|
| `POST requests/similar/search` | `helpdesk.request` | `title`, de 3 a 120, en el cuerpo | 200 · hasta tres, compartidos y abiertos. Solo lee |
| `POST requests/{id}/joins` | un compañero, si está compartido y abierto | `text?`, `version` | 202 |

Busca por palabras en título y detalle, sin acentos y desde el comienzo de cada una, con índice GIN. Nunca devuelve un privado, ni a su autor. Lo que se busca va en el cuerpo, nunca en la dirección, y no se registra. Según [ADR 0060](../../decisions/0060-dos-versiones-conviven.md), mientras conviven despachadores anteriores se mantiene la consulta, `can.join` es falso y una adhesión directa a un pedido elegible devuelve 409 sin participante, mensaje ni turno. La escritura queda apagada por defecto hasta el [despliegue siguiente](../../despliegue/jira.md#cómo-habilitar-adhesiones-entre-versiones). Sumarse guarda la identidad y el vínculo solo en la aplicación. En Jira se publica una vez «A mí también me pasa.» o su traducción y, si se escribió, la aclaración en los párrafos siguientes. No se agregan datos de la persona, pantalla, versión ni diagnóstico. La única propiedad técnica, `helpdesk.join`, lleva la referencia opaca del mensaje para recuperar un acuse perdido. No aparece en el texto. Solo se acepta en un comentario de la cuenta técnica del pedido. Ante una lectura incompleta, ausente o ambigua no se repite el envío. No se puede dar por resuelto el pedido de otro.

### Fallas automáticas · S6

- Una falla del servidor o de un proceso crea un pedido de «Sistema», uno por huella y por ámbito, con un tope diario. Se repite, cuenta. Volvió después de resuelta, lo reabre una vez.
- **D2.** En la organización, solo con `helpdesk.readall`: referencia, fecha, estado y «No se pudo procesar la solicitud». El diagnóstico queda en `platform.HelpdeskIncidents`, y lo que no es de ninguna organización también. Lleva tipo, lugar y código. **Nunca el mensaje de la excepción ni los valores del registro,** que pueden traer un correo o un nombre.
- Rutas de Plataforma: `GET incidents` y `GET incidents/{id}`, con `platform.helpdesk.read`. `HelpdeskSettings` suma el tope diario, 20 de entrada.

### Por el número de la plataforma · S7

- **D3.** El menú de «Respuestas automáticas» de Plataforma puede tener la opción «Soporte» (`WhatsAppBotAction.Support`). La persona la elige: nadie entra por escribir una palabra.
- **Guiado y sin IA:** qué organización, si es problema o mejora, qué pasó, privado o no, y el resumen con «Enviar» y «Cambiar algo». Hasta cinco fotos.
- **Lo que escribe en el recorrido no queda en Consultas:** ahí dice «Pedido de soporte», sin el texto. Si no, lo leería un operador que solo atiende chats, sin el permiso ni el registro.
- La identidad sale del teléfono verificado de una cuenta activa. Con una sola organización habilitada no la pregunta, pero siempre la muestra. Sin ninguna, orienta sin decir en cuáles está.
- **Datos:** `platform.HelpdeskChatDrafts`, central y cifrado, vence a las 24 horas y se borra con la baja de la cuenta. Al confirmar, entra a la organización como esa persona y llama al mismo servicio.

### Video · S3

| Ruta | Quién | Entra | Sale |
|---|---|---|---|
| `POST videos` | quien está pidiendo | tamaño, tipo y `previousGrantId?` | 200 · dónde subir y hasta cuándo, o que ya está completo |
| `PUT videos/{grantId}/blocks/{n}`, `POST videos/{grantId}/complete` | el dueño de ese permiso | partes de 4 MB | 204 y 200. Solo mientras el destino es nuestra Api |
| `POST requests/{id}/captures/{fileId}/playback` | D1 | — | 204 · permiso para ver, corto y atado a esa sesión |
| `GET requests/{id}/captures/{fileId}` | D1 | rango | 200, 206 o 416 |

Un puerto del núcleo, `IFileUploadGrants`, entrega el destino. Hoy lo cumple nuestra Api; en producción, Azure. La pantalla sube igual. `HelpdeskSettings` suma tamaño (100 MB), duración (5 minutos) y permisos por hora (10).

### Clasificación · S5

Un puerto neutral, como `IStructuredDocumentReader`, con su versión apagada. Recibe tipo, título, detalle y las opciones de Jira, y devuelve prioridad y componente. Nunca recibe nombre, correo, código ni capturas. Espera un minuto como mucho. Sin IA, sin cupo o con una respuesta que no está entre las opciones, el pedido sale igual, sin clasificar. En la revisión del alta, mostrar «Lo ordena» con «La IA de la app» solo si `limits.classifies` es verdadero. La señal opcional acredita disponibilidad previa con publicación, ruta, conexión verificada y topes vigentes de Plataforma. Omitirla ante duda o con una versión anterior. No confirma la clasificación ni revela prioridad, componente o motivo. Plataforma paga la clasificación en producción y en las pruebas autorizadas, exclusivamente con su conexión general de OpenRouter. El pedido no usa credenciales, saldo ni cupos de la organización.

En Configuración de Soporte, debajo de Pedidos, el operador con `platform.settings.manage` revisa juntos los topes diario y mensual, indica el motivo y confirma. El cambio queda auditado. No hay importes predeterminados. Se exige disponibilidad en ambos períodos UTC antes del único intento. Cambiar de día conserva lo ya consumido en el mes. Si falta un tope o no alcanza, no se consulta a la IA. Ante una confirmación perdida se busca el pedido original sin volver a clasificarlo ni crearlo.

## Controles previos

### H1 · Inaccesibilidad y eliminación en Jira · S1, S2 y S6

Que Jira conteste 404 no quiere decir que se borró: puede ser un permiso o un cambio de proyecto.

| Qué se sabe | Qué queda | Qué ve la persona |
|---|---|---|
| 404, sin permiso o un vínculo que no coincide | se conserva todo; se frenan envíos, borrado y limpieza de ese pedido, hasta que venza el plazo sin cambios | el último estado y, desde S2, que no se puede responder por ahora |
| Volvió el acceso | se contrasta sitio, proyecto, id y etiquetas, se recupera lo que pasó y se manda solo lo que faltaba | lo de siempre |
| Se comprobó que se eliminó | señal firmada de eliminación, o Plataforma lo confirma | «Borrado», sin respuestas nuevas |

#### Intervención en la bandeja

En `/api/platform/helpdesk/requests/{id}/intervention`, solo con `platform.helpdesk.manage` (incluye lectura), GET entrega la versión y la acción disponible. Link ofrece claves y fechas del pedido comprobado, sin elegir ninguna. Resume no ofrece claves. No se exponen datos de otra organización ni el contenido de Jira. Sin oferta vigente se responde 409. Una búsqueda incompleta o fallida devuelve 503.

PUT exige acción, versión, motivo de hasta 500 caracteres, segundo factor reciente y solo para Link la clave elegida. Revalidar el permiso, comprobar la coincidencia y guardar una sola vez bajo bloqueo con evento y turno de sincronización. Responder 204 y releer la ficha. Al reanudar, conservar el vínculo existente o buscar el pedido antes de emitir. Probar lectura sin gestión, cancelación sin envío, cambios de versión y permisos, selección ajena y doble confirmación. Exclusivo de la web de Plataforma por decisión humana y segundo factor.

Si la duda sigue, la resuelve un operador en la bandeja, con motivo, versión, segundo factor y su evento de seguridad. Ese permiso, `platform.helpdesk.manage`, entra en S2 con esa operación. Que pase el tiempo nunca es una prueba.

**Prueba.** Con una respuesta aceptada cuyo acuse se perdió: 404, vence el plazo de cerrado y vuelve el permiso. Queda la misma fila, el comentario aparece una vez y sale solo lo que faltaba.

### H2 · Novedades después del cierre · S1, S2 y S6

El plazo de «¿Se arregló?» dice si se puede contestar, no hasta cuándo se reciben cambios. Eso dura mientras exista el pedido.

1. **La señal (S1).** Una sola por instalación, firmada y filtrada en Jira por la etiqueta de esta instalación, porque SOP se comparte. Se verifica sobre los bytes originales, sin registrar el contenido. La organización sale de `HelpdeskTickets`, nunca de la señal. Si llega antes que el vínculo, crearlo pide releer.
2. **La historia (S2).** Se leen el historial y los comentarios completos, en orden, sin repetir por id. El estado final solo no alcanza: entre dos lecturas pudo cerrarse y reabrirse. Si falta una página, se retoma desde el último corte completo.
3. **La red (S1).** Una vez por día, antes de limpiar, se pide a Jira qué cambió en los últimos 35 días, por instalación y no por organización, y se relee solo lo distinto. S2 suma la historia. Sin pedidos vinculados, cero llamadas.
4. **Los avisos (D4).** Lo que está por salir del mismo pedido, episodio y persona va junto. Lo que llega después es otro aviso. Reabrir empieza otro episodio. Una edición, un retiro o una nota interna no avisan.

**Prueba.** Sin nadie con la app abierta: respuesta tardía, resolución y reapertura entre dos lecturas, con la señal repetida, desordenada y ausente. Un aviso por grupo, otro ante la respuesta siguiente y ninguna nota interna.

### H3 · Período de membresía · S1–S7

El período es `Member.PeriodId`, de [N0](../notificaciones/etapas/n00-cimientos/spec.md). Soporte lo lee en el servidor con `IMemberReader.FindByUserIdAsync` y lo guarda en autoría, seguimiento, lectura, propuestas, permisos de video y avisos. No usa la fecha de ingreso, que se conserva al volver (`Member.Activate`), ni se lo pide al front. Es un valor sin clave foránea, porque la fila del miembro es central. Vacío quiere decir que no hay período abierto: no se hace nada. Antes de avisar a varios, `IMemberReader.ListByPeriodIdsAsync` dice cuáles siguen: el que terminó no vuelve, y al suspendido no se le avisa. Suspender impide operar y no cierra el período. Un efecto que ya salió no se repite por haber vuelto. **La conversación con el Asistente también es de su período:** al terminar la membresía se borra con sus propuestas. Lo hace N0 (AV-00J), porque vale para todas las áreas.

**Prueba.** Quitar e invitar de nuevo a la misma cuenta con una propuesta, una conversación, una subida y un aviso a medio camino. Ninguno revive. Con suspensión y vuelta, siguen.

### H4 · Proyección de Sistema · S6

El título, el detalle, el orden y la búsqueda de una falla salen solo de lo que D2 deja ver. El diagnóstico nunca entra a la fila de la organización, así que tampoco puede aparecer en totales, reportes, la IA o MCP.

**Prueba.** Una palabra que está solo en el diagnóstico. Con lectura total, buscar, contar y exportar da lo mismo que sin ella.

### H5 · Acuse de novedades · S2

Cada página de mensajes trae un comprobante de hasta dónde se mostró sin huecos. La pantalla lo manda después de mostrarlo. Uno viejo no hace nada, uno adelantado da 409 y uno ajeno, 404. Abrir la campana, precargar o preguntarle a la IA no marca leído.

**Prueba.** Fallar la segunda página, editar un mensaje viejo y cruzar dos pestañas con respuestas invertidas. Lo que no se mostró sigue sin leer.

### H6 · Video · S3

- **Permiso.** Nada se graba por abrir el pedido ni por haber dado permiso antes. Hace falta tocar «Grabar» y aceptar en el navegador. Cancelar o negar no deja nada prendido.
- **Repetir y renovar.** La misma clave devuelve el mismo permiso, sin gastar otro. Vencido, se pide otro: si el archivo ya estaba completo se usa; si no, empieza de nuevo en otro lugar. Nunca se mezclan partes.
- **Sin la ubicación.** Un video del teléfono trae dónde se grabó. Se guarda sin ese dato; si no se puede sacar, no se acepta. La grabación de pantalla no toma el micrófono.
- **No se copia a Jira,** como las capturas: muestra todo lo que había en la pantalla, y de ahí no se podría borrar. Se ve desde la bandeja, con el permiso, y queda registrado. Se borra con el pedido.
- **Ver.** Por rangos y sin bajar todo. Se vuelve a autorizar en cada rango. Si el archivo no se puede leer por partes, se resuelve en el puerto común, no cargándolo entero en memoria.

**Prueba.** Cortar después de subir y antes de saberlo, renovar dos veces a la vez, vencer a mitad de una parte y perder el acceso entre dos rangos.

### H7 · Entrada de Plataforma · S7

Con las consultas apagadas sigue el menú de ingreso. Con un operador atendiendo, Soporte no se mete. Un mensaje tiene un solo destino, aunque llegue dos veces o a dos copias. Los avisos que salen (S2b) no dependen de que las consultas estén prendidas.

**Prueba.** Módulo apagado a mitad de camino, operador que toma el chat, botón viejo y el mismo mensaje en dos copias. Sin Soporte, ingreso, Formularios y atención siguen igual.

### H8 · Matriz de acceso · S1–S7

Es la de [canales](spec-parte-matriz-y-auditoria.md). Una credencial vale por sus permisos, no por quien la creó: sin `helpdesk.readall` no ve ningún pedido, tampoco el que abrió ella. Si se la revoca, lo ya pedido sigue su curso.

### H9 · Descubrimiento del plan · K0

`alinear-etapas` ya reconoce las claves `SO`, `V3F` y `LC3`, y con ellas las nuevas `SO-Ayuda` y `Plat-SO-Pedidos`. Antes de programar, comprobar que el informe nombre a Soporte: un informe vacío no prueba que lo haya leído. Los `SO` del 16/12 son antecedente y no cuentan como diseño vigente.

## D5 Historial al volver a la organización

**Opción A, aprobada el 16/12/2026.** [Registro](../formularios/hoja-de-ruta.md#decisiones-de-soporte-d1-a-d5).

- **Lo propio.** «Míos», novedades, responder, confirmar y borrar salen de la organización, la cuenta y el **período activo**. Se filtra antes de contar u ordenar. La misma cuenta con el mismo rol no recupera nada.
- **Lo que ve hoy.** Con D1: un compartido abierto, como cualquier compañero, y puede volver a sumarse. Un privado viejo, solo con `helpdesk.readall`, y sin facultades de autor.
- **Los canales.** Se revisa en el detalle, las capturas, los avisos, las propuestas, WhatsApp y los reportes. No se heredan preferencias, enlaces, botones ni borradores.
- **Una suspensión** corta el acceso mientras dura y después vuelve todo.

| Prueba | Resultado |
|---|---|
| Crear un privado, un compartido y seguir otro. Quitar e invitar de nuevo | «Míos» vacío y sin contarlos. 404 en el privado y sus capturas. El compartido, como compañero |
| Dar lectura total después de volver, y quitarla | Lo ve en «De todos» mientras dura. Nunca puede confirmar ni borrar como autor |
| Reentregar un aviso, un permiso de video y un botón del período anterior, en otra copia | Nada nuevo. El pedido y los demás participantes siguen |
| Suspender y reactivar | Sin acceso mientras dura. Después, lo suyo y lo que seguía |

## Pruebas cruzadas de las siete fases

### X1 · Repetición de una operación privada · S1, S2 y S6

Perder la respuesta, dar de baja, invitar de nuevo con el mismo rol y repetir el envío y la clave desde otra copia. Se mira período, pedido y permiso **antes** de devolver lo guardado, también en la reserva global. El privado invisible da 404 sin título ni id. La clave usada no abre otro pedido ni gasta tope.

### X2 · Retirada y hueco simultáneos · S2 y S6

Soporte le saca `#cliente` a una respuesta que se ve en la primera página, mientras la segunda falla con un aviso por salir. Lo retirado deja de verse ya en todos los canales. Lo que falta en una página incompleta nunca prueba un retiro. Al retomar no se duplica el aviso ni se pierde la respuesta siguiente.

### X3 · Autoridad sobre cada entrega · S2, S4 y S7

Antes de cada aviso, en este orden: participa y puede ver el pedido, no lo silenció y quiere ese motivo por ese canal. Seguir nunca abre un privado. Con la misma cuenta en dos organizaciones y un aviso en cola, apagar WhatsApp solo en una: esa queda en la campana y la otra sale una vez.

### X4 · Redis aislado en una sola API · S1 y S2

Con las dos copias calientes, cortar Redis en una y quitar `helpdesk.readall` desde la otra. El privado ajeno deja de verse también en la cortada. Si no se puede comprobar el permiso, no se muestra. El último lugar del tope lo decide PostgreSQL.

### X5 · Pérdida del broker · S1–S7

Perder RabbitMQ después de publicar y antes del acuse, por cada mensaje de Soporte, con el [procedimiento de recuperación](../../despliegue/base-de-datos.md) y la lista de `recuperar-colas.sql`. Se retoma lo pendiente desde la base, se saltea lo confirmado y lo dudoso se concilia con el proveedor. Un solo ticket, un solo comentario y un solo aviso, sin buscar pendientes por reloj.
