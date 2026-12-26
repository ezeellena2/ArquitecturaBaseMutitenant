# Trabajos de Plataforma · Catálogo de funciones y trabajos

**Estado:** pendiente · Parte de la [spec](spec.md). Los nombres, los para qué y los motivos no existen todavía en el código: se escriben en es y en, en los recursos de cada módulo.

La tabla es la foto de lo que habría al arrancar, después del punto 7. **Nunca es una lista fija en la pantalla:** sale de lo instalado. Lo que cambie se corrige acá con el código a la vista.

## Funciones

La función une un trabajo con su cola. La declara cada módulo y se va con él. Las seis primeras son del núcleo y no nombran a ningún módulo: lo exige `CoreTextsNeutralTests`.

| Clave | Nombre | Incluye | ¿Se nota? | Trabajos por horario | Mensajes |
|---|---|---|---|---|---|
| `deliveries` | Correos y mensajes | Códigos, invitaciones y avisos | Sí | 1 | `messaging.drain-outbox` |
| `accounts` | Cuentas y bajas | Recuperar el acceso y borrar una cuenta | Sí | 3 | `identity.notify-account-recovery`, y `identity.process-account-deletion` cuando salga el 2 |
| `invitations` | Invitaciones | El vencimiento de las invitaciones | No | 5 | `invitations.check-expiries`, cuando salga el 4 |
| `notifications` | Avisos de la campana | — | — | 6 | — |
| `limits` | Límites de uso | — | — | 7, 8 | — |
| `files` | Archivos | Fotos, audios y documentos que ya no se usan | No | 9 | `files.delete-stored-files`, y `assistant.delete-released-files` cuando el 19 borre por cola: lo manda el Asistente, pero frenado no lo nota nadie |
| `integrations` | Integraciones | Credenciales por vencer | No | 10 | `integrations.check-credential-expiries`, cuando se parta el 10 |
| `whatsapp.chats` | Chats de WhatsApp | Mensajes que llegan, sus fotos y audios, y los avisos de espera | Sí | 16 | `drain-inbound`, `download-chat-media`, `transcribe-chat-audios`, `transcribe-chat-audio`, `check-waiting-notices`, `recheck-waiting-notices` |
| `whatsapp.assistant` | Asistente en WhatsApp | Lo que contesta el Asistente en un chat | Sí | — | `run-assistant-turns`, `run-assistant-turn` |
| `whatsapp.broadcasts` | Difusiones | Promociones y envíos a muchos | Sí | — | `trigger-broadcast` |
| `whatsapp.templates` | Plantillas de WhatsApp | Los cambios que hace Meta | No | 15 | `sync-templates` |
| `whatsapp.forms` | Formularios por WhatsApp | Lo que un cliente contesta en un formulario | Sí | 14 | `check-flow-deprecation`, `resend-lost-flow-reply`, `prepare-form-document`, `copy-form-action-notices`, `copy-form-action-notice` |
| `forms.publications` | Publicación de formularios | Publicar y activar un formulario | Sí | — | `execute-publication`, `resume-activation` |
| `forms.actions` | Acciones de formularios | Lo que pasa después de aprobar una respuesta | Sí | — | `execute-action`, `reconcile-action`, `notify-stalled-action` |
| `forms.documents` | Documentos de Formularios | Leer una foto, un PDF o una planilla | Sí | 17 | `read-document`, `extract-document`, `auto-load-document`, `prepare-published-document-rereads` |
| `assistant.conversations` | Conversaciones del Asistente | Lo que se le pregunta al Asistente | Sí | 19, 20 | `execute-turn`, `transcribe-audio` |
| `assistant.budget` | Avisos del tope de IA | — | No | — | `recheck-budget-alerts` |

Son 17 funciones y cubren los 30 mensajes que hay al 26/12/2026. Los cuatro que faltan ya tienen su ruta en la base (`ScheduledNoticeRoutes`), sin código que los mande. Lo que deja otra versión o un módulo quitado se junta en **«Otros»**, sin nombre técnico en la vista. **«¿Se nota?»** dice si alguien se queda sin algo mientras está frenada, y ordena la lista. **«Incluye» también lo leen el buscador y el Asistente:** quien atiende un reclamo escribe «código» y encuentra Correos y mensajes.

### Lo que cuenta cada una

Por defecto, los pedidos de su cola. Cuatro leen además lo suyo, y con algo para contar se ven al menos Demoradas:

| Función | Qué cuenta | Mientras tanto | Qué hacer |
|---|---|---|---|
| `deliveries` | Lo que espera salir hace más de 10 minutos y lo que venció sin salir en las últimas 24 horas. No cuenta lo que se rechazó por el destinatario: eso lo ve quien lo mandó | Hay gente que no recibe códigos ni avisos | Avisarle ya a quien mantiene el servicio. Lo más común es que el servidor de correo haya rechazado la clave |
| `files` | Archivos liberados hace más de una hora que siguen en el almacén | Siguen ocupando lugar. No los ve nadie | Avisarle a quien mantiene el servicio |
| `whatsapp.broadcasts` | Difusiones en pausa, que siempre las pausa el sistema, y a cuántas personas les falta. Deja afuera las de una organización suspendida o con WhatsApp apagado: esperan a propósito y la organización no puede verlas | Esas personas no la recibieron, y no sigue sola | La organización la ve Pausada en WhatsApp › Difusiones, con el motivo y el botón |
| `assistant.budget` | Avisos del mes sin encolar ni vencer. Deja afuera los de una organización suspendida o con el Asistente apagado | El Asistente sigue andando. Nadie se enteró del aviso | Si la IA la paga la organización, que alguien suyo verifique su correo. Si la paga Plataforma, cargar el correo de soporte en Configuración |

### Con qué se da por resuelto cada mensaje

| Mensajes | Se resuelve con |
|---|---|
| Los avisos que solo despiertan (`IsDrainSignal`), los cinco turnos por organización y `sync-templates` | Otro posterior del mismo mensaje y la misma organización que terminó |
| `execute-turn` y `execute-publication` | Otro del mismo turno o la misma publicación (`dispatch.work_id`) |
| `trigger-broadcast` | Otro posterior de la misma difusión. Que otra salga no resuelve la que falló |
| `delete-stored-files` | Que sus archivos ya no estén (`dispatch.file_members`) |
| Los demás | Ellos mismos, o su revisión siguiente |

Lo declara cada mensaje. La lista de avisos y turnos sale de lo que ya declara hoy, no se escribe a mano.

**Plazos.** Sin salir, 2 minutos. Sin que nadie la tome, 5 minutos más lo que puede tardar ese mensaje: una publicación ocupa su cola hasta media hora y no está trabada. Cortada, 2 minutos después de vencer su reserva. Van juntos en `StuckWorkPolicy`.

## Trabajos

«Protegido» quiere decir que se ve y no se toca, con este motivo. **Los nombres cambian los de JP1,** y los aprobó Ezequiel el 26/12: empiezan con lo que hace el trabajo, no repiten el de una función y no usan palabras del código.

| N.º e ID | Nombre, y el de JP1 | Para qué sirve | Si no corre | Se puede cambiar |
|---|---|---|---|---|
| 1 · `messaging.outbox-retention` | Limpieza de envíos viejos (Retención de envíos) | Borra los correos y mensajes 30 días después de terminados | Nadie lo nota. Ocupan lugar | Protegido. Hoy el plazo es fijo |
| 3 · `identity.retention` | Limpieza de códigos y sesiones (Retención de identidad) | Borra códigos, ingresos y sesiones vencidos. El plazo se elige en Configuración | Nadie lo nota. Un código vencido no sirve igual | Protegido. Cuida los datos de ingreso de las personas |
| 5 · `invitations.retention` | Limpieza de invitaciones (Retención de invitaciones) | Borra las cerradas o vencidas que pasaron el plazo de Configuración | Quien nunca aceptó sigue figurando en Usuarios | Protegido. Primero tiene que quedar registrado el vencimiento |
| 6 · `notifications.read-cleanup` | Limpieza de avisos leídos (Lecturas de avisos) | Olvida qué avisos se abrieron hace más de 90 días. Uno muy viejo puede volver a verse sin leer | Nadie lo nota | Protegido. Es corto y no ahorra nada cambiarlo |
| 7 · `rate-limit.counter-cleanup` | Limpieza de límites de uso (Contadores de cuotas) | Borra los contadores que ya no cuentan | Nadie lo nota. Los límites siguen andando | **Entrega 2** |
| 8 · `idempotency.cleanup` | Limpieza de respuestas guardadas (Claves de idempotencia) | Borra las respuestas que se guardan un día para no hacer dos veces el mismo pedido | Nadie lo nota, pero quedan textos de chats sin cifrar | **Entrega 2**, con pausa de hasta 7 días |
| 9 · `files.safety-net` | Limpieza de cargas sin confirmar (Cargas sin confirmar) | Borra los archivos que alguien empezó a subir y no terminó | Nadie lo nota. Ocupan lugar | Después, si quedó separado del borrado |
| 10 · su ID nuevo | Limpieza de comentarios de integraciones (Comentarios de integraciones) | Borra los comentarios viejos de las integraciones. El plazo se elige en Configuración | Nadie lo nota | Después, si quedó separado del aviso de credenciales |
| 14 · `whatsapp.flow-session-cleanup` | Limpieza de sesiones de formularios (Sesiones de formularios) | Borra las opciones y ubicaciones que quedaron de formularios ya contestados o vencidos | Nadie lo nota, pero quedan ubicaciones guardadas | **Entrega 2**, con pausa de hasta 7 días |
| 15 · `whatsapp.template-sync` | Revisión de plantillas de WhatsApp (Plantillas de WhatsApp) | Compara nuestras plantillas con las de Meta | Una que Meta cambió se ve como antes | Después, cuando las altas y bajas se recuperen solas |
| 16 · `whatsapp.message-retention` | Limpieza de mensajes de WhatsApp (Mensajes de WhatsApp) | Borra los chats que pasaron el plazo de cada organización | Quedan guardados más de lo prometido | Después. Pausa de hasta 7 días, nunca apagado |
| 17 · `forms.document-retention` | Limpieza de documentos de Formularios (Documentos de Formularios) | Vence las propuestas y borra los documentos que pasaron el plazo de cada organización | Quedan guardados más de lo prometido | Después, con advertencia |
| 19 · `assistant.retention` | Limpieza de conversaciones del Asistente (Conversaciones del Asistente) | Borra las conversaciones y adjuntos que pasaron el plazo de la configuración del Asistente | Quedan guardadas más de lo prometido | Después, con advertencia |
| 20 · `assistant.snapshot-retention` | Limpieza de copias del Asistente (Copias temporales del Asistente) | Vacía las copias de trabajo de más de un día | Nadie lo nota | Después. Cada 1 a 24 horas |

**Ya no tienen horario:** el 13 (retiro de formularios en WhatsApp) y el 18 (avisos del tope de IA), desde el 25/12, y el 11 (chats esperando), desde el 26/12. El 2 (baja de cuentas), el 4 (vencimiento de invitaciones) y el 12 (difusiones) salen con el punto 7. Cada uno se sigue por su función. Si alguno queda, aparece solo en Horarios, protegido.

**Qué dice cada uno al terminar.** El detalle de quién se calla qué se levantó el 26/12 y va a cambiar con el punto 7. Lo que no cambia es la regla: cada falla que hoy se anota con `LogFailed`, `ExceptionLog.Write` o un `Result` ignorado suma una falla al resultado; un corte por tiempo de `CleanupDrain` marca trabajo pendiente; salir sin hacer nada dice por qué, y separa «no hacía falta» de «falta configurarlo». La cantidad lleva su unidad: «Borró 48 mensajes».

| Qué calla hoy | Trabajos |
|---|---|
| La falla de una organización o de una parte | 1, 2, 3, 4, 5, 9, 10, 12, 14, 15, 16, 17, 19 y 20 |
| Solo la que vuelve como resultado con error. La que lanza una excepción sí deja la corrida fallida, sin decir cuántas | 6, 7 y 8 |
| Que se acabó el tiempo con trabajo pendiente | todos los que usan `CleanupDrain`. Desde el 26/12 queda en el log (`LogUnfinished`), y falta en el resultado |
| Que no corrió porque está apagado o faltan claves | 12 y 15 |
