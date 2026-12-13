# Trabajos de fondo: qué corre, por qué y cómo aguanta la escala

Inventario de todo lo que el back hace fuera de un pedido: los mensajes de Wolverine, los trabajos por reloj de Hangfire, los drenajes y los procesos que arrancan con la Api. Cada uno dice qué caso del negocio lo pide, qué lo dispara, qué espera de afuera y cómo se comporta con muchas organizaciones en las mismas copias. La regla de cómo se programan está en [trabajos de fondo](../rules/trabajos-de-fondo.md); acá se cuenta lo que existe y si está bien.

## 1. El modelo de negocio que hay que aguantar

- **Muchas organizaciones en las mismas copias de la Api.** Ninguna cola ni trabajo es de una organización: todo lo comparten cientos.
- **B2B + B2C.** Las empresas mandan en ráfaga (una difusión a miles, un formulario muy respondido, 600 fotos por WhatsApp), y las personas entran sin aviso (registro, recuperar la cuenta).
- **Una persona, varias cuentas y accesos.** Su baja o su retención toca varias organizaciones a la vez.
- **Varias copias y dos versiones conviviendo** en cada despliegue ([ADR 0060](../decisions/0060-dos-versiones-conviven.md)).

Las preguntas para cada trabajo salen de ahí: ¿una organización ruidosa frena a las demás?, ¿crece con el total o con lo que cambió?, ¿corre una vez entre copias?, ¿espera a un proveedor ocupando un lugar compartido?

## 2. Dónde corre cada cosa

| Lugar | Lugares por copia | Quién lo usa | Plazo |
|---|---|---|---|
| Cola `work` | 4 (`Queues:WorkParallelMessages`) | todo lo que no declara otra cola | 60 s si el mensaje no dice otro |
| Cola `outbox` | 1 | el drenaje de correo y WhatsApp (`KAN-694`) | 60 s |
| Cola `files` | 2 | el borrado de archivos liberados (`KAN-698`) | 60 s |
| Cola `whatsapp` | 2 | descargas del chat, copia de avisos de formularios, disparo de difusiones y retiro de Flows (`KAN-696`, `KAN-697`) | según el mensaje |
| Cola `whatsappinbound` | 1 | el drenaje de la entrada de WhatsApp, con los archivos de Flow (`KAN-695`) | 3 min |
| Cola `whatsappassistant` | 2 | IA del chat de WhatsApp y transcripción de audios | 2 min |
| Cola `formpublications` | **1** (en serie) | publicaciones de Formularios (`KAN-699`) | 30 min |
| Cola `forms` | **2** | acciones, reconciliaciones, avisos y documentos de Formularios | 5 min la acción (`KAN-701`), 2 min la lectura y extracción, 60 s lo demás |
| Cola `assistant` | 4 (`TurnsPerCopy`) | turnos del Asistente | 3 min 30 s |
| Hangfire | 2 workers | los 20 trabajos por reloj, todos juntos | sin plazo: corre hasta terminar |

- **Ninguna cola sabe de organizaciones:** atienden en orden de llegada. El turno por organización ([ADR 0080](../decisions/0080-turno-por-organizacion-en-las-colas.md)) todavía no está programado (`KAN-669`).
- **Hangfire corre cada trabajo una vez entre copias** con un lock de PostgreSQL por id, y si la vuelta anterior sigue corriendo, saltea la nueva. Recorre las organizaciones de a una (`TenantJobRunner`).
- **La red de seguridad** (`platform.background-safety-net`, cada 15 min y al arrancar cada copia) despierta lo que se pudo perder: el outbox, la entrada de WhatsApp, los avisos de recuperación, los turnos del Asistente y las publicaciones y acciones de Formularios.

## 3. Inventario completo

Veredicto: **bien**, **reservas** (anda, con un riesgo acotado o ya con ticket) o **mal** (falla con la escala del negocio).

| # | Trabajo | Tipo y lugar | Lo dispara | Espera de afuera | Veredicto | Tickets |
|---|---|---|---|---|---|---|
| 1 | `messaging.drain-outbox` | mensaje, `outbox` | cada guardado con un correo o WhatsApp | correo, Meta (hasta 60 s por envío) | reservas | `KAN-694`, `KAN-490` |
| 2 | `identity.notify-account-recovery` | mensaje, `work` | pedido de «Recuperar mi cuenta» | nada (va al outbox) | bien | — |
| 3 | `messaging.outbox-retention` | reloj, 03:30 | — | nada | reservas | `KAN-711` |
| 4 | `whatsapp.drain-inbound` | mensaje, `whatsappinbound` | cada webhook de Meta | Meta (archivos de Flow) | reservas | `KAN-695` |
| 5 | `whatsapp.download-chat-media` | mensaje, `whatsapp` | cada adjunto que llega | Meta, hasta 90 s | mal | `KAN-669` |
| 6 | `whatsapp.transcribe-chat-audio` | mensaje, `whatsappassistant` | cada audio | proveedor de voz | reservas | `KAN-706` |
| 7 | `whatsapp.run-assistant-turn` | mensaje, `whatsappassistant` | cada mensaje del chat (agrupa la ráfaga) | IA | reservas | `KAN-706` |
| 8 | `whatsapp.copy-form-action-notice` | mensaje, `whatsapp` | aviso de acción de formulario | nada | reservas | `KAN-669` |
| 9 | `whatsapp.resend-lost-flow-reply` | mensaje, `work` | Meta avisa que perdió una respuesta de Flow | nada (outbox) | mal | `KAN-704` |
| 10 | `whatsapp.check-waiting-notices` | mensaje, `work` | cada chat que empieza a esperar | nada (outbox) | reservas | `KAN-669` |
| 11 | `whatsapp.waiting-notice` | reloj, cada 15 min | — | nada | bien | — |
| 12 | `whatsapp.trigger-broadcast` | mensaje, `whatsapp` | crear o reanudar una difusión | Meta, hasta 20 consultas | mal | `KAN-696` |
| 13 | `whatsapp.broadcast` | reloj, cada 5 min | — | Meta, en serie por organización | mal | `KAN-696` |
| 14 | `whatsapp.check-flow-deprecation` | mensaje, `whatsapp` | retirar una versión de formulario | Meta, hasta 20 llamadas | mal | `KAN-697` |
| 15 | `whatsapp.flow-deprecation` | reloj, cada 15 min | — | Meta, en serie | reservas | `KAN-697` |
| 16 | `whatsapp.template-sync` | reloj, cada hora | — | Meta, todas las cuentas en serie | mal | `KAN-703` |
| 17 | `whatsapp.flow-session-cleanup` | reloj, cada hora | — | nada | reservas | `KAN-711` |
| 18 | `whatsapp.message-retention` | reloj, 03:45 | — | nada | reservas | `KAN-711` |
| 19 | `forms.execute-publication` | mensaje, `formpublications` | publicar una versión | Meta, hasta 30 min | mal | `KAN-699` |
| 20 | `forms.execute-action` | mensaje, `forms` | cada regla de cada respuesta | almacén (PDF) | mal | `KAN-699`, `KAN-700`, `KAN-701` |
| 21 | `forms.reconcile-action` | mensaje, `forms` | una acción quedó en duda | nada | reservas | `KAN-699`, `KAN-702` |
| 22 | `forms.notify-stalled-action` | mensaje, `forms` | una acción quedó trabada | nada (outbox) | reservas | `KAN-699`, `KAN-702` |
| 23 | `assistant.execute-turn` | mensaje, `assistant` | cada mensaje al Asistente | IA, hasta 3 min | reservas | `KAN-708` |
| 24 | `assistant.budget-alerts` | reloj, cada 10 min | — | nada | bien | — |
| 25 | `assistant.retention` | reloj, cada 15 min | — | almacén | reservas | `KAN-682`, `KAN-711` |
| 26 | `assistant.snapshot-retention` | reloj, cada 15 min | — | nada | reservas | `KAN-711` |
| 27 | `files.delete-stored-files` | mensaje, `files` | liberar archivos | almacén | reservas | `KAN-698` |
| 28 | `files.safety-net` | reloj, cada hora | — | almacén | mal | `KAN-707`, `KAN-670` |
| 29 | `identity.account-deletion` | reloj, cada hora | — | nada | reservas | — |
| 30 | `identity.retention` | reloj, 03:10 | — | nada | mal | `KAN-710`, `KAN-711` |
| 31 | `invitations.expiry` | reloj, cada hora | — | nada | bien | — |
| 32 | `invitations.retention` | reloj, 03:20 | — | nada | bien | — |
| 33 | `notifications.read-cleanup` | reloj, cada hora | — | nada | bien | — |
| 34 | `rate-limit.counter-cleanup` | reloj, cada hora | — | nada | bien | — |
| 35 | `idempotency.cleanup` | reloj, cada hora | — | nada | bien | — |
| 36 | `integrations.expiry` | reloj, 03:30 | — | Redis después del commit | bien | — |
| 37 | `platform.background-safety-net` | reloj, cada 15 min | — | lo de cada participante | bien | — |
| 38 | Red de seguridad al arrancar | al arrancar cada copia | el arranque | lo de cada participante | reservas | `KAN-712` |
| 39 | Catálogo de Hangfire | al arrancar y apagar | — | nada | bien | — |
| 40 | Canal de WhatsApp de Plataforma | al arrancar | — | nada | bien | — |

## 4. Envíos a personas: correo y WhatsApp (1 a 3)

- **Por qué existe:** todo correo o WhatsApp que el sistema manda (un código de ingreso, un aviso, una difusión) se guarda primero en `OutboxMessages`, en la misma transacción que el cambio, y sale después. Así nunca se pierde un aviso ni sale uno de un cambio que se deshizo ([ADR 0066](../decisions/0066-lo-que-no-se-sabe-si-salio.md)).
- **Cómo corre:** cada guardado con un envío encola una señal `DrainOutbox`. En cada copia corre un solo drenaje a la vez (`DrainGate`), que manda de a uno, rota entre organizaciones (`OutboxFairnessCursor`) y corta a los 30 s para devolver el lugar.
- **Lo bueno:** el reparto entre organizaciones ya existe: es el modelo que copia la 0080. Una difusión de A no tapa el código de ingreso de B.
- **Lo que preocupa:**
  - espera al proveedor desde `work`, hasta 30 s por vuelta (`KAN-694`), y su peor caso pasa los 60 s del plazo de la cola (`KAN-490`);
  - manda de a uno por copia: la capacidad es «copias ÷ lo que tarda el proveedor»;
  - una organización con miles de envíos agendados a futuro hace más lento cada reclamo, porque el índice de rotación los incluye.
- **Recuperar la cuenta (2):** una persona sin sesión pide recuperar su cuenta, y el aviso a la cuenta encontrada sale por acá. Toma de a 50 y no espera a nadie. Bien.
- **Retención (3):** borra lo enviado hace más de 30 días, de a 100, sin tope de vueltas por noche (ver §10).

## 5. WhatsApp: entrada, chat e IA (4 a 11)

- **Entrada (4):** Meta avisa por webhook cada mensaje, eco y estado (entregado, leído). Se guarda la fila y una señal despierta el drenaje, que arma el chat, la atención y los avisos. Una difusión a miles trae unos tres estados por destinatario, todos por acá, en orden de llegada y sin turno por organización. Además baja de Meta los archivos de las respuestas de Flow desde `work` (`KAN-695`).
- **Descargas (5):** cada adjunto encola su propia descarga, de hasta 90 s. Una organización con 600 fotos ocupa los 2 lugares de cada copia y las demás esperan. Es el caso que originó la 0080; lo arregla `KAN-669`.
- **IA del chat y audios (6 y 7):** comparten 2 lugares por copia. Una organización que recibe muchos audios demora la IA de todas. El usuario decidió el 2026-12-12 «el bot primero»: los audios van a su propia cola y las dos con turno por organización (`KAN-706`). Cada turno agrupa la ráfaga del chat y descarta lo viejo, así que el costo por mensaje es bajo, pero no hay turno por organización.
- **Copia del aviso de formulario (8):** no espera a nadie, pero comparte la cola `whatsapp` con las descargas lentas. Lo clasifica `KAN-669`.
- **Reenvío de una respuesta de Flow perdida (9):** cuando Meta avisa que no pudo bajar una respuesta con archivos, se reenvía el formulario al contacto. Hace todo en **una sola transacción**: lee todos los candidatos sin tope y retiene los locks del chat y de los responsables mientras tanto. Un contacto con muchas sesiones abiertas frena el chat de esa organización. **Mal** (`KAN-704`).
- **Avisos de chats esperando (10 y 11):** cada chat que empieza a esperar encola un mensaje, sin juntar. El trabajo cada 15 min es el respaldo, con su consulta previa. Barato, pero entra en la clasificación de `KAN-669`.

## 6. Difusiones, Flows y plantillas de Meta (12 a 16)

- **Difusiones (12 y 13):** una difusión manda en tandas de 500 y, antes de cada tanda, le pregunta a Meta cuánto le queda a la cuenta. Un mensaje hace hasta 20 tandas desde `work` (`KAN-696`). El trabajo cada 5 min recorre en serie las organizaciones con difusiones pendientes, y con cientos supera los 5 min y saltea vueltas.
- **Retiro de Flows (14 y 15):** cuando se retira una versión de formulario, su Flow se depreca en Meta, hasta 20 por vez y dos llamadas de 30 s cada uno, desde `work` (`KAN-697`). El trabajo cada 15 min es el respaldo, en serie.
- **Plantillas (16):** cada hora lista **todas** las cuentas de WhatsApp vigentes y le pide a Meta sus plantillas, de a una, y después entra a **todas** las organizaciones con número para crear las que falten. Crece con el total, no con lo que cambió; con cientos de cuentas pasa la hora. El usuario decidió el 2026-12-12 revisar al cambiar (conectar la cuenta, tocar una plantilla, abrir su pantalla) y una vez por día de respaldo (`KAN-703`).

## 7. Formularios (19 a 22)

- **Por qué existen:** publicar un formulario como Flow en las cuentas de Meta de la organización (19) y, al llegar una respuesta, ejecutar sus reglas: pedir una aprobación, armar el PDF, avisar por correo o WhatsApp (20). Si el resultado de una acción queda en duda, se comprueba sin repetirla (21), y si se traba se le avisa a quien respondió (22).
- **Lo que espera una organización:** el usuario decidió el 2026-12-12 que el PDF o el aviso de una respuesta puede tardar unos minutos cuando otra organización tiene una ráfaga, pero no depender de todo lo que esa otra mandó.
- **Publicaciones aparte (`KAN-699`).** Las publicaciones (hasta 30 min con Meta lento) van solas en `formpublications`, de a una; las acciones y los documentos siguen en `forms`, de a dos. Una organización que publica ya no frena el PDF de otra. `QueueDurationMixTests` frena que un mensaje de más de 5 min vuelva a compartir cola con los cortos.
- **Un mensaje por regla y por respuesta.** Un formulario de A con 3 reglas y 2.000 respuestas en una hora deja 6.000 mensajes delante de la primera respuesta de B. Es una ráfaga típica de una empresa (B2B) y no tiene turno por organización. **Mal.**
- **La acción tiene 5 min (`KAN-701`).** `forms.execute-action` declara su plazo: un PDF con fotos entra holgado y una acción colgada suelta su lugar y sigue el reintento.
- **Dos interruptores.** `Forms:PublicationWorkerEnabled` apaga solo las publicaciones y `Forms:ActionWorkerEnabled`, las acciones y los documentos (`KAN-699`).
- **El rescate de acciones** mira las ejecuciones `Done` de todas las organizaciones cada 15 min (el índice solo cubre las pendientes), y no rescata nada mientras la cola tenga algo esperando: una organización ruidosa apaga el rescate de todas.

## 8. Asistente (23 a 26)

- **Turnos (23):** cada mensaje al Asistente es un turno con IA y herramientas, de hasta 3 min, en su propia cola. Tiene un turno por conversación, un cupo diario por persona y un presupuesto mensual por organización, pero **no un tope de turnos a la vez por organización**: una empresa con muchos usuarios llena los 4 lugares de cada copia. El usuario decidió el 2026-12-12 hasta 10 consultas a la vez por organización, con aviso de espera desde la 11, y hasta 50 en total con la clave de IA de Plataforma, configurables en pantalla (`KAN-708`). Además, cada latido (cada 10 s) agenda un mensaje de guardia: unos 18 por turno (`KAN-709`).
- **Avisos de presupuesto (24):** reintenta los avisos que quedaron sin salir. Bien.
- **Retención (25 y 26):** borran conversaciones, adjuntos y vistas guardadas vencidas. Sin tope por pasada, y si hay adjuntos sin confirmar recorre todas las organizaciones (`KAN-682`).

## 9. Archivos (27 y 28)

- **Por qué existen:** cuando un archivo deja de usarse (se borra un chat, se da de baja una cuenta), se libera y se borra del almacén y de `StoredFiles` ([ADR 0075](../decisions/0075-archivos-en-el-nucleo.md)).
- **El borrado (27)** va de a 100, espera al almacén desde `work` (`KAN-698`) y, con el almacén en disco, recorre la carpeta en cada archivo.
- **El rescate cada hora (28)** vuelve a encolar **todos** los liberados de más de una hora, aunque ya tengan un borrado pendiente o reintentando. Uno que falla siempre se encola cada hora para siempre. Además lee la carpeta entera del disco de la copia que le tocó. **Mal** (`KAN-707`).
- El almacén en disco local no se comparte entre copias (`KAN-670`); el almacén de la nube es de la E10.

## 10. Bajas, vencimientos y limpiezas (29 a 36, 3, 17, 18, 26)

- **Baja de cuenta (29):** una persona pide la baja y, vencido el plazo, se borra lo suyo en cada organización donde participó. Toma 100 personas por hora y cada organización va en una transacción, sin lotes: una persona con mucha actividad en una organización alarga esa transacción.
- **Retención de identidad (30):** borra códigos, ingresos y tokens vencidos. La poda de tokens de OpenIddict filtra por `CreationDate`, que **no tiene índice**, y recorre la tabla entera por cada día atrasado, dentro de una transacción. **Mal** (`KAN-710`).
- **Invitaciones, campana, cuotas, idempotencia e integraciones (31 a 36):** descubren antes qué organizaciones tienen algo vencido y borran en lotes con tope. Bien.
- **Borrados sin tope por pasada (3, 17, 18, 25, 26):** borran en lotes, pero siguen hasta vaciar. La primera corrida sobre tablas grandes (o tras días sin correr) puede durar horas y ocupar uno de los 2 workers de Hangfire, y Hangfire no tiene plazo (`KAN-711`).

## 11. Procesos de la Api

- **Red de seguridad al arrancar (38):** cada copia corre la red completa antes de terminar de arrancar, sin lock entre copias. Si la red tarda, la copia tarda en atender (`KAN-712`).
- **Catálogo de Hangfire (39):** cada copia sincroniza los trabajos al arrancar y no borra los de la otra versión. Si las dos versiones declaran un horario distinto para el mismo trabajo, gana la última que arrancó.
- **Canal de Plataforma (40) y aviso del webhook apagado:** corren una vez al arrancar. Bien.
- **Avisos en vivo (SSE):** no son trabajos de fondo, sino pedidos largos. No hay tope de conexiones por copia ni por organización; lo mide la prueba de carga (`KAN-655`).

## 12. Lo que se repite

- **Esperar a un proveedor desde un lugar compartido.** Lo frena `ExternalWaitQueueTests` para `work`, con cinco excepciones con ticket (`KAN-694` a `KAN-698`). No cubre las colas de los módulos ni Hangfire: `forms` y `whatsapp` tienen el mismo problema.
- **Un mensaje por ítem de una ráfaga.** Lo prohíbe la 0080 desde el 2026-12-12; quedan descargas, acciones de Formularios, avisos de espera y estados de difusiones.
- **Recorrer todo en vez de lo que cambió.** Plantillas y retención del Asistente (`KAN-682`).
- **Borrar hasta vaciar sin tope de tiempo,** y Hangfire sin plazo.

## Carpetas

- `src/ArquitecturaBaseMultitenant.Application/**/*QueuedMessageContributor.cs`: la declaración de cada mensaje.
- `src/ArquitecturaBaseMultitenant.Infrastructure/BackgroundJobs/`, `Files/`, `Modules/*/`: los trabajos por reloj.
- `src/ArquitecturaBaseMultitenant.Infrastructure/Queues/` y `Scheduling/`: las colas, el ejecutor y Hangfire.

## Lo verifica

- `BackgroundCatalogTests` y `QueuedMessageContractTests`: el catálogo de mensajes y trabajos.
- `ExternalWaitQueueTests`: nada nuevo espera a un proveedor desde `work`.
- `ScheduledJobDiscoveryArchitectureTests` y `ScheduledJobFrequencyArchitectureTests`: la consulta previa y la frecuencia de los trabajos por reloj.
