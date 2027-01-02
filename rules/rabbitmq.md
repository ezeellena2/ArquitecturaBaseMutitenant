---
title: "Mensajes y colas de RabbitMQ"
sidebarTitle: "Mensajes y colas"
icon: "send"
---

<Info>
**Regla:** lo que pasa en la aplicación despierta a quien espera, con un mensaje guardado en la misma transacción que el cambio. Un mensaje puede perderse, repetirse o llegar tarde: quien lo lee mira cómo está todo ahora y vuelve a decidir. El recorrido general está en [Trabajos de fondo](/rules/trabajos-de-fondo).
</Info>

**La vida de un mensaje:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#ECFDF5','primaryBorderColor':'#059669','primaryTextColor':'#064E3B','lineColor':'#059669','edgeLabelBackground':'#ECFDF5','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["El cambio y su mensaje se guardan juntos"] --> B["Se publica en RabbitMQ"]
  B --> C["Una copia lo toma y mira cómo está todo ahora"]
  C -->|"Termina"| D["Queda hecho"]
  C -->|"Falla y se puede repetir"| E["Espera y se vuelve a entregar"]
  E --> C
  C -->|"Falla y no se puede más"| F["Queda en la cola de fallidos, para revisar"]
```

## Cómo se hace
- **Un mensaje nuevo se da de alta en el mismo cambio en todos sus lugares:** su `QueuedMessageDefinition`, la lista de `messaging.route_message` con su migración, `scripts/despliegue/recuperar-colas.sql` y la tabla de [trabajos de fondo](/architecture/trabajos-de-fondo). Si suma una cola, también [la guía de despliegue](/despliegue/base-de-datos).
- **`messaging.route_message` la cambia uno por vez.** Cada migración la reescribe entera, así que la tuya parte de la última de `main`. Si dos se cruzan, la segunda borra el mensaje de la primera y Git no marca ningún choque: lo frena `MessagingSchemaDriftTests`, que manda uno de cada tipo y corre en todos los PR. Por eso la ruta puede entrar sola, antes que su mensaje: admite un aviso que todavía nadie manda. Lo demás llega con el código que lo usa.
- **Una cola nueva tiene que existir también fuera de tu PC.** En Development y Testing se crea sola. En los demás ambientes no, y la copia que la busca deja de escuchar `work` sin decir nada. Un mensaje que solo reparte trabajo no lleva `AddQueuedMessageCopySwitch`, que agrega una (`dispatch.work.<contrato>`).
- **Todo lo que puede soltar un pendiente deja su señal:** un alta, un permiso, un correo que pasa a ser el principal, un módulo que se prende, se apaga o vence, una organización o una cuenta que vuelve. Se listan antes de programar, comparando con lo que hacía el recorrido.
- **Al arrancar una copia se retoma lo que quedó sin señal,** y otra vez una hora después, por lo que haya dejado la versión anterior. `BackgroundWakeupBootstrap` hace las dos vueltas de cada `IBackgroundSafetyNetParticipant`. El que además deja en la cola su señal para esa hora la guarda antes de leer, así una falla no se lleva las dos, y saltea la segunda vuelta. Hace lo mismo cuando vuelve RabbitMQ, por si perdió una cola. Un canal que cerró esta copia porque no pudo con un mensaje no cuenta: la cola sigue como estaba. Incluye lo que espera una fecha futura, aunque falten meses. Si algo falla sigue con lo demás y lo dice al final (`CleanupDrain.RunAllAsync`): con la base cortada la vuelta se repite, y una falla callada dejaría avisos sin reponer.
- **Se mira la base y no la caché** para saber si un módulo está prendido o una organización activa: la señal puede llegar antes de que esta copia se entere del cambio.
- **Los reintentos de una señal duran un día** (`QueuedMessageDefinition.DoublingDelays`). Al agotarlos queda en la cola de fallidos y en el registro, y también cada intento que se corta por tiempo. Lo que no puede quedar sin hacerse, como borrar una cuenta, deja otra desde `GiveUpAsync`.
- **Una sola señal por fecha.** Un cambio que no mueve el vencimiento no agenda otra.
- **Una fecha a días o meses** va con `IMessageQueue.SendAtAsync`: espera en PostgreSQL y sale hacia RabbitMQ un día antes ([avisos con fecha](/architecture/trabajos-de-fondo#avisos-con-fecha)). Trae además su recuperación al arrancar. Sin las dos cosas, se conserva el recorrido por reloj.
- **Lo que se vuelve a intentar deja un solo aviso,** aunque lleguen repetidos: la fecha del próximo intento queda en la fila, y el que llega antes no encuentra nada que hacer. Si cada uno deja otro, se multiplican.
- **Para sacar un recorrido por reloj,** sus pruebas pasan con él apagado y con lo que deja la versión anterior, sin perder ni repetir nada, y se puede volver atrás. Si no se demuestra, se queda.
- **Conviven dos versiones** ([0060](/decisions/0060-dos-versiones-conviven)): un campo nuevo es opcional y el mensaje que no lo trae sigue andando. La migración no se revierte mientras quede una copia nueva.

## Prohibido
- Poner un texto, un nombre, un correo o un teléfono en un mensaje. Va solo la referencia.
- Dar por hecho que llega una sola vez, a tiempo o en orden.
- Llamar a Meta, al correo o a la IA con la transacción abierta.
- Que una organización que falla frene a las demás.
- Alargar una espera o sumar reintentos para tapar una falla.

## Copiá de
- `Application/Modules/Assistant/Services/AssistantBudgetAlertService.cs`: una señal que reparte por páginas, un mensaje por pendiente.
- `Application/Modules/WhatsApp/Services/WhatsAppFlowDeprecationService.cs`: un pendiente que espera su hora.
- `Application/Modules/WhatsApp/Services/WhatsAppFlowDeprecationTriggerService.cs`: guardar primero la vuelta de una hora después.
- `Infrastructure/Modules/WhatsApp/WhatsAppFlowRetirementSafetyNetParticipant.cs`: retomar lo pendiente al arrancar.
- `Application/Services/Invitations/InvitationExpiryService.cs`: un aviso con fecha, una tanda por vez y su recuperación.
- `Application/Services/Legal/AccountDeletionProcessor.cs`: una reserva con el aviso de su vencimiento.
- `Infrastructure/Persistence/Migrations/20261225193625_AssistantBudgetRecheckRoute.cs`: dar de alta un mensaje.

## Lo verifica
- `QueuedMessageRegistrationTests`: cada mensaje figura en la tabla de trabajos de fondo, y `recuperar-colas.sql` repone justo los que se pueden repetir. `WorkQueueCopySwitchTests`: cada cola propia figura en la guía de despliegue.
- `BackgroundWakeupBootstrapTests` y `SafetyNetParticipantTests`: la vuelta de una hora después, que no repite quien ya guardó la suya, y la que se repite si la base la corta.
- `AccountDeletionProcessingTests`: un solo intento por hora, por más avisos que lleguen.
- `MessagingSchemaDriftTests`, `DispatchMessageReaderTests` y `QueuedMessageShapeTests`: la ruta, la lectura y la forma de cada mensaje.
- `AssistantBudgetRaceTests`, `WhatsAppFlowRetirementRaceTests` y `WhatsAppFlowRetirementRecoveryTests`: dos órdenes de guardado, dos copias y la cola perdida.
- A mano, en la revisión: que estén todas las señales, que la cola exista fuera de Development y que la función de rutas parta de la última.

## Detalle
[ADR 0083](/decisions/0083-transporte-rabbitmq) · [ADR 0080](/decisions/0080-turno-por-organizacion-en-las-colas) · [operación de RabbitMQ](/architecture/rabbitmq) · [No duplicar](/rules/idempotencia) · [Dos personas a la vez](/rules/concurrencia)
