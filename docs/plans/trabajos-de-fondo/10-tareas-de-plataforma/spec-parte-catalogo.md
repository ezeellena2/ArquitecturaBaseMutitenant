# Trabajos de Plataforma · Catálogo de funciones y trabajos

**Estado:** pendiente · Parte de la [spec](spec.md). Los nombres, los para qué y los motivos no existen todavía en el código: se escriben en es y en, en los recursos de cada módulo.

La tabla es la foto de lo que habría al arrancar, después del punto 7. **Nunca es una lista fija en la pantalla:** sale de lo instalado. Lo que cambie se corrige acá con el código a la vista.

## Funciones

La función une un trabajo con su cola. La declara cada módulo y se va con él.

| Clave | Nombre | Trabajos por horario | Mensajes |
|---|---|---|---|
| `deliveries` | Envíos de correo y WhatsApp | 1 | `messaging.drain-outbox` |
| `accounts` | Cuentas y bajas | 3 | `identity.notify-account-recovery` y los de las bajas cuando salga el 2 |
| `invitations` | Invitaciones | 5 | los del vencimiento cuando salga el 4 |
| `notifications` | Avisos de la campana | 6 | — |
| `limits` | Cuotas y pedidos repetidos | 7, 8 | — |
| `files` | Archivos | 9 | `files.delete-stored-files` |
| `integrations` | Integraciones | 10 | el aviso de credenciales cuando se parta el 10 |
| `whatsapp.chats` | Chats de WhatsApp | 16 | `drain-inbound`, `download-chat-media`, `transcribe-chat-audios`, `transcribe-chat-audio`, `check-waiting-notices` |
| `whatsapp.assistant` | Asistente en WhatsApp | — | `run-assistant-turns`, `run-assistant-turn` |
| `whatsapp.broadcasts` | Difusiones | — | `trigger-broadcast` |
| `whatsapp.templates` | Plantillas de WhatsApp | 15 | `sync-templates` |
| `whatsapp.forms` | Formularios por WhatsApp | 14 | `check-flow-deprecation`, `resend-lost-flow-reply`, `prepare-form-document`, `copy-form-action-notices`, `copy-form-action-notice` |
| `forms.publications` | Publicación de formularios | — | `execute-publication`, `resume-activation` |
| `forms.actions` | Acciones de formularios | — | `execute-action`, `reconcile-action`, `notify-stalled-action` |
| `forms.documents` | Documentos de Formularios | 17 | `read-document`, `extract-document`, `auto-load-document`, `prepare-published-document-rereads` |
| `assistant.conversations` | Conversaciones del Asistente | 19, 20 | `execute-turn`, `transcribe-audio` |
| `assistant.budget` | Avisos del tope de IA | — | `recheck-budget-alerts` |

Son 17 funciones y cubren los 29 mensajes de hoy. Lo que deja otra versión o un módulo quitado se junta en **«Otros»**, sin nombre técnico en la vista.

**Lo que cuenta cada una.** Por defecto, «pedidos». `files` cuenta archivos liberados hace más de una hora que siguen en el almacén. `whatsapp.broadcasts` cuenta difusiones en pausa, que siempre las pausa el sistema, y deja afuera las de una organización suspendida, que esperan a propósito. `assistant.budget` cuenta avisos del mes sin encolar ni vencer. Con algo para contar, las tres se ven al menos Demoradas aunque su cola esté al día.

**Señales y turnos.** En `drain-outbox`, `drain-inbound`, `notify-account-recovery`, `trigger-broadcast` y los turnos por organización, lo pendiente vive en la tabla del módulo y el mensaje solo despierta. Por eso una señal que falló deja de contar cuando otra posterior del mismo contrato y la misma organización terminó. En `trigger-broadcast` se compara por difusión: que otra salga no resuelve la que falló.

## Trabajos

Los nombres son los de los tableros aprobados. «Protegido» quiere decir que se ve y no se toca, con este motivo.

| N.º e ID | Nombre | Para qué sirve | Se puede cambiar |
|---|---|---|---|
| 1 · `messaging.outbox-retention` | Retención de envíos | Borra los correos y WhatsApp ya terminados que pasaron su plazo | Protegido. El plazo se cambia en Configuración |
| 3 · `identity.retention` | Retención de identidad | Borra códigos, ingresos y sesiones vencidos | Protegido. Cuida los datos de ingreso de las personas |
| 5 · `invitations.retention` | Retención de invitaciones | Borra las invitaciones cerradas o vencidas que pasaron su plazo | Protegido. Primero tiene que quedar registrado el vencimiento |
| 6 · `notifications.read-cleanup` | Lecturas de avisos | Olvida qué avisos se abrieron hace más de 90 días | Protegido. Es corto y no ahorra nada cambiarlo |
| 7 · `rate-limit.counter-cleanup` | Contadores de cuotas | Borra los contadores de uso que ya no cuentan | **Entrega 2** |
| 8 · `idempotency.cleanup` | Claves de idempotencia | Borra las marcas que evitan hacer dos veces el mismo pedido, cuando vencen | **Entrega 2** |
| 9 · `files.safety-net` | Cargas sin confirmar | Borra los archivos que alguien empezó a subir y no terminó | Después, si quedó separado del borrado |
| 10 · su ID nuevo | Comentarios de integraciones | Borra los comentarios viejos de las integraciones | Después, si quedó separado del aviso de credenciales |
| 14 · `whatsapp.flow-session-cleanup` | Sesiones de formularios | Borra las opciones y ubicaciones que quedaron de formularios ya contestados o vencidos | **Entrega 2**, con advertencia: son datos sensibles |
| 15 · `whatsapp.template-sync` | Plantillas de WhatsApp | Compara nuestras plantillas con las de Meta | Después, cuando las altas y bajas se recuperen solas |
| 16 · `whatsapp.message-retention` | Mensajes de WhatsApp | Borra los mensajes que pasaron el plazo de conservación | Después. Pausa de hasta 7 días, nunca apagado |
| 17 · `forms.document-retention` | Documentos de Formularios | Vence las propuestas y borra los documentos que pasaron su plazo | Después, con advertencia |
| 19 · `assistant.retention` | Conversaciones del Asistente | Borra las conversaciones y adjuntos que pasaron su plazo | Después, con advertencia |
| 20 · `assistant.snapshot-retention` | Copias temporales del Asistente | Vacía las copias de trabajo que ya vencieron | Después. Cada 1 a 24 horas |

**Ya no tienen horario:** el 13 (retiro de formularios en WhatsApp) y el 18 (avisos del tope de IA), desde el 25/12. El 2 (baja de cuentas), el 4 (vencimiento de invitaciones), el 11 (chats esperando) y el 12 (difusiones) salen con el punto 7. Cada uno se sigue por su función. Si alguno queda, aparece solo en Horarios, protegido.

**Qué dice cada uno al terminar.** El detalle de quién se calla qué se levantó el 26/12 y va a cambiar con el punto 7. Lo que no cambia es la regla: cada falla que hoy se anota con `LogFailed`, `ExceptionLog.Write` o un `Result` ignorado suma una falla al resultado; un corte por tiempo de `CleanupDrain` marca trabajo pendiente; y salir sin hacer nada dice por qué.

| Qué calla hoy | Trabajos |
|---|---|
| La falla de una organización o de una parte | 1, 2, 3, 4, 5, 9, 10, 11, 12, 14, 15, 16, 17, 19 y 20 |
| Solo la que vuelve como resultado con error. La que lanza una excepción sí deja la corrida fallida, sin decir cuántas | 6, 7 y 8 |
| Que se acabó el tiempo con trabajo pendiente | todos los que usan `CleanupDrain` |
| Que no corrió porque está apagado o faltan claves | 11, 12 y 15 |
