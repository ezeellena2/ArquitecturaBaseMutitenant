---
title: "Plantillas y difusiones"
icon: "megaphone"
description: "Mensajes aprobados por Meta y envíos a muchas personas."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/whatsapp/plantillas) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Cubre las plantillas de Meta de cada organización y de Plataforma y las difusiones a los contactos que aceptan promociones. Lo común del módulo (rutas, permisos y puertos) está en el [resumen](/features/whatsapp).

## Plantillas

**La vida de una plantilla de la organización (se puede borrar en cualquier estado):**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["«Nueva plantilla» y «Mandar a Meta»"] --> B["«En revisión»"]
  B -->|"Todas las cuentas aprueban"| C["«Aprobada»"]
  B -->|"Alguna cuenta la rechaza"| D["«Rechazada»"]
  C -->|"Meta la pausa"| E["«Pausada»"]
  E -->|"Meta la vuelve a aprobar"| C
  C -->|"Se conecta otra cuenta de Meta"| B
```

- La organización crea Utility o Marketing y se mandan a Meta en la cuenta de cada número vigente; sin uno, 409 `WhatsApp.Template.NumberRequired`. El nombre de Meta sale del visible (minúsculas, sin acentos, con guiones bajos) y es único por organización (`WhatsApp.Template.NameTaken`).
- Una Marketing lleva el botón «No recibir más» en su idioma. La plantilla guarda si se creó con el botón y el envío decide por eso, no por la categoría que Meta le ponga después: una Utility que Meta pasó a Marketing sale sin botón en un chat y no sirve para difusiones.
- Lo que Meta dice de cada plantilla por cuenta vive en `identity.WhatsAppTemplateStates`: lo escriben la creación, los webhooks de estado y categoría y la sincronización, una transacción por cuenta, que además crea las que le falten a una cuenta vigente (KAN-703). Al conectar un número, y al abrir la pantalla de plantillas (como mucho una vez cada 10 minutos por cuenta, `identity.WhatsAppTemplateRefreshes`), sale `SyncWhatsAppTemplates` a la cola `whatsapp` y la pantalla muestra lo guardado sin esperar a Meta. La pasada diaria (`WhatsAppTemplateSyncJob`, una sola copia) le pregunta a Meta solo por la cuenta de Plataforma (que también trae las del sistema) y por las cuentas con algo pendiente: una plantilla en revisión, un borrado sin confirmar o una plantilla que falta. Si esa copia no atiende WhatsApp en segundo plano o su anillo de claves no coincide, lo deja en el registro y manda un `SyncWhatsAppTemplates` por cuenta. Una plantilla queda rechazada si alguna cuenta la rechazó, pausada si alguna la pausó y aprobada solo si la aprobaron todas.
- Borrarla la quita de Meta; si una cuenta falla queda `PendingDeletion` y la sincronización reintenta. Un estado que la app no emitió (`IsUnowned`) nunca aprueba una plantilla propia.
- **Cuenta desconectada.** Al desconectar el último número de una cuenta de Meta, lo que la organización emitió ahí queda en revisión con `account_disconnected` y no se usa. Cuando la misma organización conecta un número de esa cuenta, vuelve a servir por ese número y se retoma el alta o el retiro que quedó a medias. Si la cuenta la conecta otra organización, sigue en revisión. También sigue la plantilla que se borró de la app mientras tanto, porque conectar un número no borra nada en Meta. Las otras causas de revisión no cambian.
- Plataforma ve «Para consultas» (solo Utility) y «Del sistema», solo de lectura. El inventario y los textos para cargar en Meta están en [plantillas del sistema](/operations/whatsapp-plantillas).
- Una plantilla con encabezado de documento PDF se crea solo con `WhatsApp:EnableDocumentTemplateCreation` (`WhatsAppTemplateDocumentUpload`).

## Difusiones

**La vida de una difusión:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["«Programada»"] -->|"Llega la hora"| B["«Enviando»"]
  B -->|"No quedan envíos"| C["«Enviada»; lo que falló queda anotado"]
  B -->|"No hay con qué número mandar"| D["«Pausada»; si venció, se reprograma"]
  A -->|"No se puede mandar"| D
  D -->|"«Reanudar»"| B
  A -->|"Se cancela"| E["«Cancelada»"]
  D -->|"Se cancela"| E
```

- **Crear y estimar:** solo con una Marketing aprobada creada con el botón (si no, 409 `WhatsApp.Broadcast.TemplateWithoutUnsubscribe`) que algún número conectado pueda mandar, y solo a los contactos que aceptan promociones, todos o los de una etiqueta (`WhatsApp.Broadcast.NoRecipients`). La estimación usa la tarifa vigente del país de cada número (`WhatsAppCostResolver`, redondeado a la moneda); sin tarifa, la de respaldo. Los destinatarios se fijan al crearla.
- **Plazo de envío.** La estimación informa `maxValidityHours`. Al crear, `sendUntilUtc` es opcional. La ventana incluye el inicio y excluye el cierre. Para un envío inmediato el inicio es la hora del servidor al crearlo. El tope surge de sumar la vigencia de Plataforma al inicio de la revisión. La API rechaza un cierre anterior o igual al inicio o posterior al máximo. Si la vigencia se reduce, se respeta el menor límite observado. Una demora, un reinicio o un cambio de canal nunca otorgan más tiempo.
- **Cómo sale.** El alta guarda los avisos de inicio y cierre con el identificador y la revisión. RabbitMQ entrega las referencias a la cola `whatsapp`, y nadie recorre las difusiones por reloj. Cada aviso vuelve a comprobar los destinatarios y la revisión bajo bloqueo de la campaña. El despacho (`WhatsAppBroadcastDispatchService`) la manda en tandas respetando el tope de Meta por 24 horas y vuelve a mirar el consentimiento. Cada mensaje recibe su segundo de salida (80 por segundo, 20 en coexistencia, `WhatsAppFeature`) y, al mandar, un contador compartido por número (`WhatsAppBroadcastPacer`, Redis con respaldo en `platform.RateLimitCounters`) posterga sin gastar intento lo que se pase. Las respuestas, los códigos y los avisos no pasan por ese contador.
- **Qué la vuelve a mover.** Lo que espera sigue con el aviso de lo que la suelta: WhatsApp que se prende, la organización que se reactiva, un número o una plantilla que cambian, un lugar del cupo que se libera o alguien que deja el suyo. Ese cambio pide mirar la organización (`CheckWhatsAppBroadcasts`) una sola vez, aunque vengan muchos juntos. Esa revisión mira a todas, empezando por la que más espera: ninguna tapa a la que le sigue. Al arrancar una copia, y una hora después, se retoma lo que quedó sin aviso.
- **Organización suspendida.** Mientras Plataforma la tiene suspendida no sale nada, tampoco lo que estaba en la cola: lo que todavía no llegó a Meta vuelve a pendiente. No cambia de estado ni alarga su plazo. Al reactivarla siguen solas las que están dentro del plazo, sin repetir lo aceptado ni lo incierto. La que venció queda en pausa con `WindowExpired`, y una que ya estaba en pausa sigue en pausa.
- **Cupo diario.** El tope de Meta es de contactos distintos en 24 horas móviles y se cuenta para toda la organización. Ocupa un lugar lo que está en cola, lo aceptado, lo incierto y lo que Meta rechazó al mandarlo. Así, si bloquea la cuenta y rechaza a todos, en 24 horas no se pierde más que un tope. Devuelve su lugar quien termina antes de llegar a Meta, porque retiró el consentimiento, venció, su número ya no estaba o su plantilla dejó de servir. Con el cupo lleno, los demás siguen en `Pending` y queda un aviso para la hora en que se libera el primer lugar, redondeada a cinco minutos. Si alguien deja el suyo antes, entra otro en segundos. Mientras siga lleno se le vuelve a preguntar el tope a Meta una vez por hora, y en el momento si Meta avisa que cambió. Si el plazo termina antes, la difusión queda en pausa con `WindowExpired` y sus pendientes se pueden reprogramar. Con la vigencia inicial de 24 horas ese es el caso habitual, porque los lugares de la primera tanda se liberan después del cierre. Con 48 o 72 horas, el resto sigue solo al día siguiente.
- **Baja:** el botón `bot.unsubscribe` o un mensaje que es solo una frase de baja («baja», «stop», «no recibir más»…, sin importar mayúsculas, acentos ni signos de los bordes, `WhatsAppOptOutPolicy`) dan de baja al contacto y al destinatario; escribir en los 7 días siguientes cuenta como respuesta.
- **Cambio de número.** Sale por el primer número conectado. Si el que la encoló deja de mandar y hay otro que puede, no se pausa: la cola retiene esos mensajes sin gastar un intento y pide mirar la organización: en segundos vuelven a pendiente y salen por el otro, dentro del mismo plazo. Si Meta todavía revisa la plantilla en la cuenta del otro, la difusión queda en pausa con `ChannelUnavailable`.
- **Pausa:** si ningún número la puede mandar, porque pide reconectar, está restringido, no tiene medio de pago o lo desconectaron, la difusión queda `Paused` con su motivo y lo que estaba en la cola vuelve a pendiente. También mientras Meta revisa la plantilla en la cuenta de un número vigente. Si la rechazó, la pausó o la dio de baja no hay pausa: los pendientes y lo que estaba en la cola figuran como «No llegó», sin llamar a Meta. `WhatsAppCloudClient` no manda un mensaje de una difusión pausada o cancelada. La pausa llega en el momento, también a la que solo esperaba el cupo. Si Meta no devuelve el tope de un número, se lo vuelve a preguntar a los cinco minutos, con un solo aviso para toda la organización, y las que salen por otro número siguen. A la tercera revisión seguida, las de ese número quedan pausadas con `ChannelUnavailable`. La cuenta va con el aviso: vale aunque pregunte otra copia, y una respuesta en el medio la empieza de nuevo.
- **Reanudar** (`POST …/broadcasts/{id}/resume`, con versión) la devuelve a `Sending` solo si la plantilla está aprobada y hay un número que la mande (`WhatsApp.Broadcast.NotPaused` si no estaba en pausa). Alcanza con volver a conectar el que la mandaba, o con que Meta apruebe la plantilla que revisaba. **Cancelar** vale programada o en pausa (`WhatsApp.Broadcast.NotCancellable`); lo que está en la cola se retira en ese momento, hasta mil, y el resto con su aviso. Los lugares que deja en el cupo son de la que espera.
- **Módulo apagado.** Se retiran las salidas sin reserva y solo vuelven a pendientes las retiradas con éxito. Al prenderlo siguen solas las que están dentro del plazo.
- **Plazo vencido.** La pausa `WindowExpired` impide reanudar automáticamente. Con el mismo permiso, un operador puede cancelar o llamar a `POST …/broadcasts/{id}/reschedule` con versión, clave de idempotencia, un nuevo inicio futuro y un cierre opcional. Se conserva la audiencia original. La nueva revisión vuelve a validar la plantilla, el canal, el consentimiento y los límites. Las salidas sin conciliar bloquean la reprogramación hasta determinar su resultado. Las aceptadas o inciertas nunca vuelven a pendientes.
- **El cierre.** Llega con su aviso y concilia también las salidas vencidas cuyo resultado no llegó a la campaña. Una reserva activa sigue a cargo de su dueño: el cierre vuelve a mirar cada cinco minutos, hasta un día después del plazo. Si Plataforma acorta la vigencia, las abiertas se cierran a la hora nueva o, si ya pasó, en el momento. Un cierre que se perdió lo vuelve a dejar el arranque. La lectura de la pantalla no modifica la campaña ni renueva la ventana.
- **Resultado.** `Queued` reserva un lugar y cuenta para el cupo diario. Solo la aceptación de Meta acredita un envío. Entrega y lectura requieren evidencia posterior. Antes del POST se comprueban el vínculo con la salida, la revisión, la reserva vigente, el plazo, el módulo, la plantilla, el canal y el consentimiento. Una llamada iniciada dentro de la ventana puede terminar después. Si la reserva vence antes del POST, el mensaje vuelve a la cola sin gastar un intento, salvo que otra copia ya lo haya dado por incierto. Un resultado incierto se cuenta aparte en `uncertain`. La conciliación usa la confirmación del outbox, los avisos de campaña y la consolidación previa a la limpieza.

---

*Revisado el 25/12/2026.*
