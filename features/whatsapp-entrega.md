---
title: "Entrada y entrega"
icon: "truck"
description: "Cómo llega y cómo sale cada mensaje, y qué pasa si falla."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/whatsapp/index) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Cubre el webhook y la cola de entrada, la salida por el outbox con lo que pasa con cada envío, y los trabajos de fondo del módulo. Lo común del módulo (rutas, permisos y puertos) está en el [resumen](/features/whatsapp).

## Webhook y entrada durable

**Cómo llega un mensaje, del aviso de Meta al chat:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Meta avisa que llegó un mensaje"] --> B{"¿La firma es válida?"}
  B -->|"No"| C["401: no se guarda"]
  B -->|"Sí"| D{"¿Número vigente y módulo encendido?"}
  D -->|"No"| E["200: el mensaje se ignora"]
  D -->|"Sí"| F["Se guarda en la cola y se responde 200"]
  F -->|"Por orden de cada contacto"| G["Entra al chat de la organización o de Plataforma"]
```

- `WhatsAppWebhookFilter` corta el cuerpo real en 5 MiB (413) y verifica la firma `X-Hub-Signature-256` sobre los bytes originales antes del binder (401 `WhatsApp.Webhook.InvalidSignature`); un JSON firmado pero inválido es 400 `WhatsApp.Webhook.InvalidPayload`. El cuerpo original no se guarda ni se loguea.
- La cuota del POST es el perfil `WhatsAppWebhook` por IP y la del GET de verificación, `loginVerify`; los valores iniciales están en `PlatformRateLimits` y Plataforma los edita en pantalla ([Límites de uso](/rules/cuotas)). El rechazo es 429 `WhatsApp.Webhook.TooManyRequests`.
- `WhatsAppWebhookReader` procesa solo los campos `messages`, `smb_message_echoes`, `message_template_status_update`, `template_category_update`, `account_update` y `phone_number_quality_update`. Todo otro campo se ignora: `history` (el historial previo a conectar) y **`standby`**, por donde llegan los mensajes cuando el agente de IA de Meta es el primer respondedor del número; por eso ese agente va apagado ([WhatsApp y Meta](/despliegue/whatsapp-y-meta)).
- `WhatsAppWebhookWriter` guarda solo lo que llega a un número vigente (de Plataforma o de una organización). La organización sale siempre del canal persistido del número de destino, nunca del remitente, del host ni del payload.
- El 200 sale después del commit. El índice único `(PhoneNumberId, Wamid, EventType)` deduplica; una colisión revierte y repite en un scope nuevo. Un mensaje entrante nunca crea una sesión ni una identidad.
- Con el módulo apagado en una organización, sus mensajes y ecos se descartan con 200 (`WhatsAppModulePolicy`) y sus estados de entrega se siguen anotando; lo que ya estaba en la cola se conserva sin gastar intentos.
- `WhatsAppInboundService` reclama la cola con `SKIP LOCKED` y un lease durable. Si al terminar se venció la reserva, revierte la operación. El webhook y cada fallo reintentable, incluidas las respuestas de Flow, dejan una señal `DrainWhatsAppInbound` en la misma transacción que guarda la próxima fecha. Cuando se agotan los intentos o la reserva ya cambió se omite el aviso. Al arrancar y al terminar un drenaje se comprueba si quedó una reserva interrumpida y se programa su vencimiento. Un bloqueo de la última entrada conserva los reintentos acotados de la entrega. Una copia con `WhatsApp:ProcessInboundInBackground=false` deja el trabajo a las demás.
- Al reactivar WhatsApp se encola un drenaje inmediato. Esta cadena busca el siguiente vencimiento de las entradas aplazadas de los canales de la organización, hasta el plazo máximo del aplazamiento al reactivar. Si se vuelve a apagar el módulo o se completa la cadena, termina. Si una copia había leído el módulo apagado, confirma ese estado bajo el mismo bloqueo que usa Plataforma antes de aplazar. Las copias que aún ignoran los campos opcionales de reactivación solo drenan lo vencido. Mantener el rescate durante la convivencia.
- **Una organización en mantenimiento o con sus datos sin responder** (`ITenantAvailability`, [ADR 0081](/decisions/0081-almacenamiento-hibrido)) sigue recibiendo: el webhook guarda y responde 200. Al procesar una entrada suya, o si falla durante la pausa, la entrada espera sin gastar intentos. Cuando la organización vuelve, entra sola, una vez y en orden. Mientras tanto se atiende a las demás. Si además está apagado el módulo, manda el módulo. Hoy ninguna organización queda en pausa: hacen falta los traslados entre bases (E10-H).
- **Cada cuánto se vuelve a probar.** Con los datos sin responder, cada minuto, porque nadie avisa cuándo vuelven. En mantenimiento, cada quince: quien lo termine (E10-H) va a dejar la señal, y esa vuelta es el resguardo por si se pierde. La hora es el próximo múltiplo UTC de ese plazo, igual en todas las copias, y no depende de lo que haya en la cola. Lo demás que la organización ya tenía listo pasa a esa hora, hasta mil filas por vez, y la primera que llega a ella deja la única señal de la vuelta. Si la toma una copia con el reloj atrasado, vuelve para esa hora. Si algo queda esperando al arrancar una copia, deja otra vuelta para cuando se cumpla la espera más larga, por si la señal se perdió con las colas de RabbitMQ.
- Un contacto avanza en orden: no se reserva su entrada si queda antes otra suya sin procesar. Los mensajes y ecos van antes que los estados de entrega, así una difusión grande no demora lo que escribe una persona.
- La entrada de una organización se procesa en un scope propio como esa organización (`ITenantAccessInitializer`) y escribe en `tenant.WhatsAppChats`, `WhatsAppChatMessages` y `WhatsAppCustomers`; la copia global en `identity.WhatsAppMessages` pierde el texto al procesarse.
- Solo el texto humano permitido se guarda cifrado: un código de cuatro dígitos o más, un enlace o un token quedan fuera y no alimentan al bot (`WhatsAppSafeTextPolicy`).
- Un mensaje de un tipo que esta versión no conoce se guarda como «Otro»; lo que una versión no entiende se deja para otra copia ([ADR 0060](/decisions/0060-dos-versiones-conviven)).

## Operación y entrega

**Cómo sale un mensaje y cómo puede terminar:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["El mensaje queda «En cola»"] --> B["Se llama a Meta"]
  B -->|"Meta lo acepta"| C["«Enviado», luego entregado o leído"]
  B -->|"No lo acepta o no contesta"| D{"¿Se sabe si salió?"}
  D -->|"No"| E["«Sin confirmar»: no se repite"]
  D -->|"Sí: no salió"| F{"¿Es pasajero y quedan intentos?"}
  F -->|"Sí"| A
  F -->|"No"| G["«No se pudo mandar», con el motivo"]
  C -->|"Meta avisa que falló"| G
```

- El outbox del núcleo cifra destino y payload, reclama con lease, manda a Meta fuera de la transacción y confirma en otra; `Sent` es aceptación, no entrega. Cada envío lleva como `OrderingKey` el HMAC del número que manda y el que recibe; el operador, el bot, los códigos y las confirmaciones van con prioridad 0, y difusiones, invitaciones y avisos de la cuenta con 1.
- `WhatsAppCloudClient` clasifica cada intento solo por el código de Meta ([ADR 0066](/decisions/0066-lo-que-no-se-sabe-si-salio)), con el mapeo compartido `WhatsAppSendFailures`:

| Resultado | Cuándo | Qué pasa |
|---|---|---|
| No salió | sin conexión, circuito abierto, 429, límites de Meta (4, 80007, 130429, 131048, 131056), 131057, 5xx con 131000, 131016, 2 o 133004, o una falla antes del POST | vuelve a la cola hasta los intentos del canal `whatsapp`; al final, `RateLimited` o `Unavailable` |
| Sin confirmar | espera vencida, respuesta cortada, 5xx sin código, 200 sin id | no se repite; sin `wamid` no se reconcilia solo |
| Definitivo | `NotAllowed` (131030), `WindowClosed` (131047 o ventana vencida antes de llamar), `Undeliverable` (131026), `PaymentRequired` (131042), `MarketingLimit` (131049), `TokenInvalid` (0, 190, 401), `PermissionMissing` (3, 10, 200–299, 403), `ReadOnly`, `Rejected` | «No se pudo mandar» con su motivo |

- Un `failed` que llega por el webhook usa el mismo mapeo, salvo los temporales, que son `FailedAfterAccepted` porque Meta ya había aceptado. Entregado, leído y fallido llegan en vivo al chat y al destinatario de la difusión (en una organización, como eventos de la cola de entrada procesados en su alcance) y nunca retroceden: una falla solo pisa lo enviado o «Sin confirmar».
- **Revisar** un «Sin confirmar» (`POST {bandeja}/conversations/{id}/messages/{messageId}/review`) lo hace cualquiera que puede enviar en esa bandeja, sin tomar el chat; guarda quién y cuándo, no reenvía, y lo que no está sin confirmar da 409 `WhatsApp.Message.NotUncertain`.
- Un reply libre lleva el cierre de su ventana (`LastInboundAtUtc + 24 h`) y el cliente lo vuelve a mirar antes del POST; las plantillas no usan la ventana.
- El cliente de mensajes usa la espera del canal `whatsapp` del outbox, sin circuito común entre organizaciones. El de plantillas (`WhatsAppTemplateClient`) espera 30 s, reintenta solo la lista y el límite y responde 503 `WhatsApp.Number.MetaRejected` con `metaCode` `timeout` o `unavailable`. El del alta (`WhatsAppGraphClient`) no lleva resiliencia.
- Apagar la Api devuelve a la cola lo que no llamó a Meta y deja «Sin confirmar» lo que se cortó después. Las métricas van sin organización ni número ([Registros](/rules/logs)).

## Trabajos de fondo

| Trabajo | Cada cuánto | Qué hace |
|---|---|---|
| `WhatsAppFlowSessionCleanupJob` | diario, 03:50 | borra ofertas de Flow vencidas |
| `WhatsAppTemplateSyncJob` | diario, 04:55 | sincroniza las plantillas pendientes con Meta, una copia |
| `WhatsAppMessageRetentionJob` | diario, 03:45 | retención de chats y de la copia técnica |

Al arrancar con las rutas activas, las copias se turnan para recuperar los pendientes del mismo origen. `WhatsAppChatMediaRescueJob` revisa las descargas de organizaciones y de Plataforma. `WhatsAppTurnRescueJob` revisa los turnos del asistente, las transcripciones y las copias de avisos. Si falta un turno vigente, se recupera respetando la fecha de los ítems. Ninguno de los dos se ejecuta cada cinco minutos. `WhatsAppFlowRetirementSafetyNetParticipant` les deja una señal a las organizaciones con un [retiro de Flows](/features/whatsapp-flows#formularios-por-whatsapp) sin terminar, y lo repite una hora después por lo que haya atendido una copia de la versión anterior. `WhatsAppBroadcastSafetyNetParticipant` hace lo mismo con las [difusiones abiertas](/features/whatsapp-plantillas-y-difusiones#difusiones).

Los avisos de negocio llegan por RabbitMQ (`DrainWhatsAppInbound`, `CheckWhatsAppWaitingNotices`, `RunWhatsAppAssistantTurns`, `DownloadChatMedia`, `ResendLostFlowReply`, `SyncWhatsAppTemplates` y las señales de difusiones y retiros). Los recurrentes corren una vez entre copias ([trabajos de fondo](/rules/trabajos-de-fondo)).

---

*Revisado el 26/12/2026.*
