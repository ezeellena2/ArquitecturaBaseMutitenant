---
title: "Inventario de trabajos y colas"
sidebarTitle: "Qué corre y cuándo"
icon: "list-checks"
description: "El inventario de trabajos, mensajes y colas."
---

Lo que el sistema hace sin que nadie lo espere en la pantalla: mandar un correo, bajar una foto de WhatsApp o borrar lo vencido. Arranca de dos formas: **por un mensaje**, apenas pasa algo, o **por reloj**, a una hora fija. Esta página los lista todos.

## Los dos caminos

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Alguien guarda un cambio"] --> B["Con el cambio se guarda un mensaje"]
  B --> C["RabbitMQ se lo entrega a una copia de la API"]
  C --> D["La copia hace el trabajo"]
  D -->|"Si hay un error técnico"| E["Se reintenta, hasta un tope"]
  F["Llega la hora"] --> G["Hangfire lo corre en una sola copia"]
  G -->|"Si falla"| H["Queda anotado y espera la próxima vuelta"]
```

**Por ejemplo:** al invitar a alguien se guardan juntos la invitación y su correo. La pantalla responde enseguida y el correo sale después. Si no hay conexión con el proveedor de correo, se reintenta el envío, sin volver a invitar.

| Si querés entender… | Leé |
|---|---|
| cuánto trabajo queda en reposo y qué puede aumentar la factura | [Workers y consumo de recursos](/architecture/workers-y-consumo) |
| qué datos se eliminan, cuándo y cómo detectar un atraso | [Limpiezas y retención de datos](/architecture/limpiezas-y-retencion) |
| qué pasa cuando llega la hora, se superponen dos corridas o falla una | [Hangfire y el tablero de trabajos](/architecture/hangfire) |
| qué pasa después de guardar, qué se reintenta y dónde buscar un mensaje | [RabbitMQ y las colas](/architecture/rabbitmq) |
| qué se ejecuta al iniciar una copia de la aplicación | [Procesos de la Api](#4-procesos-de-la-api) |

La API procesa mensajes de [RabbitMQ](/architecture/rabbitmq), ejecuta los trabajos de [Hangfire](/architecture/hangfire) y prepara algunos servicios al arrancar. Las reglas están en [trabajos de fondo](/rules/trabajos-de-fondo) y la elección del transporte en la [ADR 0083](/decisions/0083-transporte-rabbitmq). Cada mensaje se declara en un `*QueuedMessageContributor` y cada trabajo por reloj en un `IScheduledJob` con su `Id` y su `Cron`.

## 1. Dónde corre cada cosa

En Aspire, la API prepara las rutas de las familias instaladas. Si hay rutas pausadas, mensajes históricos sin resolver o archivos liberados todavía recuperables sin historial en RabbitMQ, el corte local se detiene. Revisá las rutas y, si hay trabajo del transporte anterior, drenalo con la versión indicada en el error antes de volver a iniciar. Ninguna copia actual lo consume.

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Llega una foto por el chat"] --> B["Queda pendiente de bajar"]
  B --> C["Se pide un turno de descarga en RabbitMQ"]
  D["Arranca una copia de la API"] --> E["Busca fotos pendientes sin turno"]
  E -->|"Si hay alguna"| C
  C --> F["La foto queda disponible en el chat"]
  C -->|"Si falla"| G["Se agenda otro intento"]
```

Las cifras son límites por copia con todos los módulos activos. `WhatsApp:ProcessInboundInBackground` controla las cuatro suscripciones de WhatsApp y los dos avisos de WhatsApp en `work`. `Assistant:TurnWorkerEnabled` controla la del Asistente. Los interruptores se leen al arrancar cada copia.

En `work` también llega la recuperación de cuenta. Si la copia atiende esa cola y tiene WhatsApp apagado, deriva cada aviso de WhatsApp a una cola del contrato en RabbitMQ antes de consultar PostgreSQL. Confirma el original después de que el broker acepta la misma referencia. Solo las copias habilitadas escuchan esas colas adicionales, en la misma conexión y con el mismo límite de ejecución de `work`. Si todas están apagadas, los avisos esperan allí. Una reentrega conserva la identidad del efecto. La espera de `Queues:KeyRingRetrySeconds` sigue aplicando cuando faltan claves en una copia habilitada.

| Lugar | Lugares por copia | Qué atiende | Plazo si el mensaje no declara otro |
|---|---|---|---|
| Cola `work` | 4 (`Queues:WorkParallelMessages`) | todo mensaje que no declara otra cola | 60 s |
| Cola `outbox` | 1 (`Messaging:Outbox:DrainInBackground` la apaga) | el drenaje de correos y WhatsApp (`KAN-694`) | 60 s |
| Cola `files` | 2 (`Queues:FileWorkerEnabled` la apaga) | el borrado de archivos liberados, los del núcleo y los del Asistente (`KAN-698`) | 60 s |
| Cola `whatsapp` | 2 | adjuntos del chat, avisos de formularios, difusiones, sincronización de plantillas y retiro de Flows | 60 s |
| Cola `whatsappinbound` | 1 (`WhatsApp:ProcessInboundInBackground` la apaga) | el drenaje de la entrada de WhatsApp, con los archivos de Flow (`KAN-695`) | 60 s |
| Cola `whatsappassistant` | 8 | el bot del chat de WhatsApp, con turno por organización en 4 carriles (`KAN-705`), y documentos que llegan por el chat | 60 s |
| Cola `whatsapptranscription` | 2 | los audios del chat de WhatsApp, con turno por organización (`KAN-706`) | 60 s |
| Cola `formpublications` | 1, en serie (`Forms:PublicationWorkerEnabled` la apaga) | las publicaciones de Formularios (`KAN-699`) | 60 s |
| Cola `helpdesk` | 2 (`Helpdesk:SyncWorkerEnabled` la apaga) | sincronización de los pedidos de Soporte | 5 min |
| Cola `forms` | 2 (`Forms:ActionWorkerEnabled` la apaga) | acciones y documentos de Formularios | 60 s |
| Cola `assistant` | 25 (`AssistantTechnicalLimits.TurnsPerCopy`) | turnos y audios del Asistente, con lugares por organización y por clave de Plataforma (`KAN-708`) | 60 s |
| Hangfire | 2 workers (`ScheduledJobs:WorkerCount`) | los trabajos por reloj, todos juntos | sin plazo: corre hasta terminar |

- **Si la última fila está bloqueada**, el turno puede terminar sin tomar ningún ítem. Si al cerrar sigue viendo trabajo que ya vencía al intentar tomarlo, aborta el relevo. El transporte reintenta el mismo aviso con su límite de intentos. Para los turnos por organización se admite una última recuperación. Si tampoco puede concluir, el efecto queda en revisión. Así se evita crear un turno nuevo en cada vuelta. Si hubo avance o el próximo vencimiento es posterior, se mantiene el relevo habitual. Esto se aplica a descargas, transcripciones, ráfagas y copias de avisos de WhatsApp, y a acciones de Formularios.
- **El reparto depende del mensaje.** Las descargas de archivos del chat ya se agrupan por turno de organización. El envío de correos y WhatsApp tiene su propio reparto dentro del drenaje. No supongas que todas las colas reparten igual ni que dos trabajos terminan en orden de llegada.
- **Los turnos del Asistente tienen lugares (`KAN-708`):** hasta 10 consultas a la vez por organización y hasta 50 entre todas las que usan la clave de Plataforma, configurables en Plataforma › IA. El turno sin lugar queda pendiente y en espera (`QueuedAtUtc`), sin lease y sin ocupar un lugar de la cola; lo despierta la consulta que termina, o la que empieza con lugar de sobra, y el stream le manda `queue` con cuántas tiene antes. Por eso la cola tiene 25 lugares por copia: un turno casi solo espera al proveedor ([ADR 0076](/decisions/0076-mensajeria-y-trabajos-programados) §6). Los turnos del chat de WhatsApp no cuentan para estos lugares.
- **Hangfire corre cada trabajo una vez entre copias,** con un lock de PostgreSQL por id; si la vuelta anterior sigue corriendo, saltea la nueva. Un trabajo que recorre organizaciones lo hace de a una, con `TenantJobRunner`. La limpieza diaria del Asistente recorre cuatro a la vez.
- **El cron es UTC.**

## 2. Mensajes

| Mensaje | Cola | Plazo | Lo dispara |
|---|---|---|---|
| `messaging.drain-outbox` | `outbox` | 60 s | altas, vencimientos de reservas y próximos intentos de `OutboxMessages` |
| `identity.notify-account-recovery` | `work` | 60 s | un pedido de «Recuperar mi cuenta» |
| `identity.prepare-data-export` | `files`, sin organización | 5 min | al pedir una copia desde Mi cuenta, prepara el archivo y encola un solo correo para su titular. La cola reintenta dos veces y cierra el pedido pendiente si se agotan los intentos |
| `identity.expire-data-export` | `work`, sin organización | 60 s | [con fecha](#avisos-con-fecha), al vencer el enlace libera el archivo si la cuenta todavía lo conserva |
| `identity.process-account-deletion` | `work`, sin organización | 5 min | [con fecha](#avisos-con-fecha): pedir la baja de una cuenta, para el día en que se cumple, y retener una copia compartida, para el fin de su plazo. Tomar la cuenta deja uno para cuando venza la reserva, y una falla, uno para la hora siguiente |
| `invitations.check-expiries` | `work` | 60 s | [con fecha](#avisos-con-fecha): emitir o reenviar una invitación, para el minuto en que vence |
| `integrations.check-credential-expiries` | `work` | 60 s | [con fecha](#avisos-con-fecha): crear o rotar una credencial, para una semana antes de su vencimiento, y prender Integraciones |
| `files.delete-stored-files` | `files` | 60 s | liberar archivos guardados |
| `whatsapp.drain-inbound` | `whatsappinbound` | 3 min | webhook de Meta, reactivación del módulo y reintento confirmado |
| `whatsapp.sync-templates` | `whatsapp` | 3 min | cambios de plantillas |
| `whatsapp.copy-form-action-notice` | `whatsapp` | 60 s | sobre individual anterior al turno de avisos |
| `whatsapp.run-assistant-turn` | `whatsappassistant` | 2 min | sobre anterior al turno por organización |
| `whatsapp.transcribe-chat-audio` | `whatsappassistant` | 2 min | sobre anterior al turno de transcripción |
| `whatsapp.trigger-broadcast` | `whatsapp` | 2 min | el inicio y el cierre de una difusión, cada uno [a su hora](#avisos-con-fecha), y reanudarla. Deja otro si le queda por mandar |
| `whatsapp.check-broadcasts` | `whatsapp` | 2 min | mirar todas las difusiones de una organización: cambió algo que las frenaba, se frenó un mensaje, alguien dejó su lugar, llegó la hora en que se libera uno del cupo diario, o hay que volver a preguntarle el tope a Meta. A lo sumo una sin empezar por organización, con la marca del turno. Mira una vez a cada una, trabaja hasta un minuto y deja otra si queda más |
| `whatsapp.recheck-broadcasts` | `whatsapp`, sin organización | 60 s | apagar o prender WhatsApp, reactivar una organización suspendida (el mismo aviso puede llegar al darle un rol a alguien, y no cambia nada), conectar, revisar o perder un número, un cambio de plantilla o del tope que avisa Meta, acortar la vigencia, y el arranque de una copia, ahora y a la hora. La que reparte deja una señal por organización, de a 100, y la de cada una pide su revisión |
| `whatsapp.check-flow-deprecation` | `whatsapp`; la vuelta de una hora después de arrancar va sin organización | 4 min | retirar los Flows que ya no se usan: un formulario que cambia, la fecha que espera un retiro, una respuesta que se cierra, WhatsApp que se vuelve a prender y el arranque de una copia. Cada una retira hasta 20 Flows o un minuto. Un paso que falla se reintenta durante un día |
| `whatsapp.resend-lost-flow-reply` | `work` | 60 s | Meta avisa que perdió una respuesta de Flow |
| `whatsapp.check-waiting-notices` | `work` | 60 s | una espera, cambio de equipo o del Asistente, un rol que suma permisos, reactivación y recuperación del plazo |
| `whatsapp.recheck-waiting-notices` | `work`, sin organización ni interruptor | 60 s | recuperación al arrancar y a la hora, vuelta de la organización, cuenta o integrante, un rol asignado, un operador que suma permisos, y correo verificado o que pasa a ser el principal. Solo reparte `whatsapp.check-waiting-notices` |
| `assistant.recheck-budget-alerts` | `work`, sin organización | 60 s | un aviso del tope sin quién lo reciba y cada cambio que le da a quién mandárselo (correo, cuenta, membresía, rol, organización, soporte o módulo). Una señal reparte de a 100, un mensaje por aviso |
| `assistant.delete-released-files` | `files` | 2 min | borrar una conversación, un adjunto o una cuenta que tenía archivos en el Asistente, y la limpieza diaria, una vez por vuelta de cada organización, por los que soltó o encontró sin borrar. Cada uno borra hasta 100 y deja otro si queda más |
| `whatsapp.download-chat-media` | `whatsapp`, turno por organización o Plataforma | 2 min | adjuntos pendientes, hasta 5 por turno o 20 s |
| `whatsapp.copy-form-action-notices` | `whatsapp`, turno por organización | 60 s | los avisos de acciones de formulario de una organización, de a 20 (`KAN-705`) |
| `whatsapp.run-assistant-turns` | `whatsappassistant`, turno por organización con 4 carriles | 5 min | las ráfagas pendientes de los chats de una organización, de a 5 por carril (`KAN-705`) |
| `whatsapp.ask-person-question` | `whatsappassistant` | 60 s | un empleado le pregunta a su Asistente por el WhatsApp interno (E2). Lleva los identificadores del chat y del mensaje, nunca el texto. Si la anterior sigue, espera su cierre y además vuelve sola: al minuto y cada vez más tarde, hasta una hora entre intentos y dentro de la ventana de 24 horas. El cierre de una que no se admitió despierta a la siguiente. También lo deja un audio que se transcribió cuando ya había otro mensaje después. Repetirlo no hace nada |
| `whatsapp.deliver-person-answer` | `whatsappassistant` | 60 s | el cierre del turno de esa pregunta, en su misma transacción, o el borrado de su conversación mientras se contestaba. Vuelve a autorizar y deja una sola entrega por turno |
| `whatsapp.save-assistant-action` | `whatsappassistant` | 60 s | un empleado toca un botón de lo que le preparó su Asistente (H4). Lleva el identificador del mensaje. Guarda en su nombre con la clave de la app y deja una sola contestación por toque. Si otro lo está guardando, vuelve a los cinco segundos. Reintenta durante 20 minutos: pasados diez ya no guarda y dice qué pasó |
| `whatsapp.resume-person-question` | `whatsappassistant`, sin organización | 60 s | la persona lo permite, desde Empresa o desde Personal. Solo le deja a la organización de ese chat un `whatsapp.ask-person-question` sin mensaje, que vuelve a agendar lo último que escribió, si tiene menos de una hora |
| `whatsapp.transcribe-chat-audios` | `whatsapptranscription`, turno por organización | 5 min | los audios pendientes de una organización, de a 3 (`KAN-706`) |
| `whatsapp.prepare-form-document` | `whatsappassistant` | 5 min | un documento que llega por el chat para un formulario |
| `forms.resume-activation` | `forms` | 60 s | primera página y continuaciones al reactivar Formularios, con reintentos durante un día |
| `forms.execute-publication` | `formpublications` | 30 min | publicar una versión de formulario |
| `helpdesk.sync-requests` | `helpdesk`, turno por organización | 5 min | publicar revisiones en la bandeja, entregar pedidos pendientes y releer cambios en Jira, hasta 10 pedidos o 30 s por turno |
| `forms.execute-action` | `forms`, turno por organización | 5 min (`KAN-701`) | las acciones pendientes de una organización, de a 10 o 30 s, con su consulta en duda y su aviso de trabada (`KAN-700`) |
| `forms.reconcile-action` | `forms` | 60 s | solo el sobre de la versión anterior: la consulta en duda va en el turno |
| `forms.notify-stalled-action` | `forms` | 60 s | solo el sobre de la versión anterior: el aviso de trabada va en el turno |
| `forms.read-document` | `forms` | 5 min | un documento para leer con IA |
| `forms.extract-document` | `forms` | 5 min | extraer los datos de un documento leído |
| `forms.auto-load-document` | `forms` | 60 s | la propuesta de la lectura inicial de un documento |
| `forms.prepare-published-document-rereads` | `forms` | 60 s | publicar una versión que cambia la lectura de documentos |
| `assistant.execute-turn` | `assistant` | 15 min 30 s: la duración máxima que se puede elegir para un turno, más dos cierres | cada mensaje al Asistente |
| `assistant.transcribe-audio` | `assistant` | el mismo del turno | cada audio que recibe el Asistente |

### Avisos con fecha

Una baja que se cumple en 30 días o una invitación que vence en 7 no se buscan por reloj. Quien fija la fecha deja el aviso en la misma transacción.

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Se pide la baja"] --> B["El aviso se guarda en PostgreSQL"]
  B -->|"Un día antes"| C["RabbitMQ lo retiene hasta su hora"]
  C --> D["Se relee la cuenta y se cumple"]
  E["Arranca una copia o vuelve RabbitMQ"] -->|"Si falta el aviso"| B
```

- **El aviso no decide nada.** Al llegar se relee el estado. Cancelar la baja, aceptar la invitación o rotar la credencial no obliga a borrarlo: no encuentra nada que hacer.
- **Lo que falta más de un día espera en PostgreSQL** (`dispatch.hold_distant_delivery`). Perder una cola de RabbitMQ pierde como mucho los avisos del día siguiente.
- **Los que faltan se vuelven a dejar** al arrancar una copia, una hora después y 30 segundos después de que vuelva RabbitMQ. Cubre lo que creó la versión anterior y lo que se perdió con la cola. Si la base no contesta, esa vuelta se repite, con una espera que se duplica hasta 15 minutos, hasta que una termine. El mismo aviso para la misma fecha se guarda una sola vez.
- **Una tanda por aviso.** El que encuentra más de 100 pendientes deja el siguiente en la misma transacción.

## 3. Trabajos por reloj

| Trabajo | Cron (UTC) | Qué hace | Clase |
|---|---|---|---|
| `messaging.outbox-retention` | `30 3 * * *` | borra los envíos del outbox a los 30 días de terminados | `OutboxRetentionJob` |
| `identity.retention` | `10 3 * * *` | borra códigos, ingresos, tokens y comprobantes para cancelar una baja vencidos | `IdentityRetentionJob` |
| `invitations.retention` | `20 3 * * *` | borra las invitaciones cerradas y las que vencieron sin aceptarse, con el plazo cumplido, salvo la vencida de quien tiene datos cargados | `InvitationRetentionJob` |
| `notifications.read-cleanup` | `25 3 * * *` | borra las marcas de leído de la campana | `NotificationReadCleanupJob` |
| `rate-limit.counter-cleanup` | `0 3 * * *` | borra los contadores de cuotas vencidos | `RateLimitCounterCleanupJob` |
| `idempotency.cleanup` | `35 3 * * *` | borra las claves de idempotencia vencidas | `IdempotencyCleanupJob` |
| `files.safety-net` | `15 4 * * *` | concilia el diario del almacén y vuelve a pedir los borrados que nadie está haciendo: los que fallaron un día entero, quedaron en revisión, tienen la reserva vencida o se perdieron con la cola. Ese pedido corre también al arrancar, una hora después y al volver RabbitMQ. La conciliación del diario, no | `StoredFileSafetyNetJob` |
| `integrations.feedback-retention` | `30 3 * * *` | borra los comentarios de integraciones que pasaron su plazo, también donde el módulo está apagado | `IntegrationFeedbackRetentionJob` |
| `whatsapp.template-sync` | `55 4 * * *` | revisa cuentas con plantillas pendientes, reintenta bajas y crea las que faltan. Una copia que no puede hacerlo le pasa cada cuenta a la cola `whatsapp` | `WhatsAppTemplateSyncJob` |
| `whatsapp.flow-session-cleanup` | `50 3 * * *` | libera opciones y ubicaciones temporales sin descartar respuestas recibidas a tiempo que todavía pueden procesarse | `WhatsAppFlowSessionCleanupJob` |
| `whatsapp.message-retention` | `45 3 * * *` | borra los mensajes de WhatsApp vencidos | `WhatsAppMessageRetentionJob` |
| `forms.document-retention` | `0 4 * * *` | borra los documentos de formularios vencidos | `FormDocumentRetentionJob` |
| `helpdesk.daily` | `40 4 * * *` | contrasta los cambios de Jira de los últimos 35 días si hay vínculos y luego limpia los pedidos vencidos, incluso con Soporte apagado. Una lectura incompleta protege los cierres vinculados hasta el plazo sin cambios | `HelpdeskDailyJob` |
| `assistant.retention` | `20 4 * * *` | borra conversaciones y adjuntos vencidos, revisa los archivos sin confirmar y vuelve a pedir los borrados que quedaron | `AssistantRetentionJob` |
| `assistant.snapshot-retention` | `7 * * * *` | vacía las copias vencidas de operaciones y elimina resultados temporales vencidos de documentos. Si un documento sigue vigente u ocupado, conserva su índice para otra pasada | `AssistantSnapshotRetentionJob` |

## 4. Procesos de la Api

| Proceso | Cuándo | Qué hace |
|---|---|---|
| `DispatchHost` | al arrancar una copia con transporte habilitado | inicia el publicador y las suscripciones activas. Con las rutas listas revisa al inicio las descargas, ráfagas, transcripciones y copias de avisos de WhatsApp. Las copias se turnan para revisar, incluyen reservas futuras y respetan las fechas y los turnos vigentes. |
| `BackgroundWakeupBootstrap` | al arrancar cada copia fuera de Testing, una hora después y 30 segundos después de que vuelva RabbitMQ. Insiste si la base la corta | una sola copia a la vez recupera el outbox, la entrada de WhatsApp, los retiros de Flows, las esperas de equipos, las difusiones, los avisos de cuenta, los [avisos con fecha](#avisos-con-fecha) de bajas, invitaciones y credenciales, los turnos y los avisos del tope del Asistente, los borrados de archivos liberados, y las publicaciones y acciones de Formularios. La vuelta de la hora toma lo que haya dejado una copia de la versión anterior. Los avisos del tope, las esperas de equipos, las difusiones y los retiros de Flows la dejan guardada en la cola al arrancar. Conserva el bloqueo `platform.background-safety-net` para convivir con la versión anterior. El calendario deja de incluirlo cuando ninguna copia activa lo declara y se sincroniza el catálogo. |
| `ScheduledJobCatalogSync` | al arrancar y al apagar | sincroniza el catálogo de Hangfire; borra solo los trabajos que ninguna copia viva declara, así no se pisan las dos versiones, y un id que la copia no conoce se saltea |
| `WhatsAppPlatformChannelBootstrap` | al arrancar | prepara el canal de WhatsApp de Plataforma |
| `WhatsAppWebhookOffNotice` | al arrancar, si WhatsApp está configurado sin webhook | avisa en el log que el webhook está apagado |

Los avisos en vivo (SSE) no son trabajos de fondo: son pedidos largos ([ADR 0078](/decisions/0078-avisos-en-vivo-por-sse)).

## Carpetas

- `src/ArquitecturaBaseMultitenant.Application/**/*QueuedMessageContributor.cs`: la declaración de cada mensaje.
- `src/ArquitecturaBaseMultitenant.Infrastructure/BackgroundJobs/`, `Files/` y `Modules/*/`: los trabajos por reloj.
- `src/ArquitecturaBaseMultitenant.Infrastructure/Queues/` y `Scheduling/`: las colas, el ejecutor y Hangfire.

## Lo verifica

- `BackgroundCatalogTests` y `QueuedMessageContractTests`: el catálogo de mensajes y trabajos.
- `QueueDurationMixTests`: un mensaje de más de 5 min no comparte cola con los cortos (`KAN-699`).
- `ExternalWaitQueueTests`: nada espera a un proveedor desde `work`; su línea base quedó vacía (`KAN-694` a `KAN-698`).
- `DispatchOutboxMigrationTests` y `BackgroundWakeupBootstrapTests`: los avisos con fecha, su espera en PostgreSQL y la recuperación.
- `ScheduledJobDiscoveryArchitectureTests` y `ScheduledJobFrequencyArchitectureTests`: la consulta previa y la frecuencia de los trabajos por reloj.
- `BackgroundAvailabilityTests`: cuáles atienden a varias organizaciones por afuera de `TenantJobRunner` y cómo espera cada uno a la que está en mantenimiento.
