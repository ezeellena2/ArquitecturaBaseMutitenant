# Trabajos de Plataforma · Catálogo de funciones y trabajos

**Estado:** pendiente · Parte de la [spec](spec.md). Los nombres, los para qué y los motivos no existen todavía en el código: se escriben en es y en, en los recursos de cada módulo.

La tabla es la foto de lo que habría al arrancar, después del punto 7. **Nunca es una lista fija en la pantalla:** sale de lo instalado. Lo que cambie se corrige acá con el código a la vista.

## Cómo sumar una función a los paneles

1. Identificá lo que reconoce quien opera el servicio. Si ya existe una función para eso, usá su clave. Si hace falta otra, declará un `WorkFunction` con clave estable, si la demora la nota la gente y los recursos del área. Copiá el aporte de `Application/Modules/Forms/Services/FormsQueuedMessageContributor.cs`. Registrá el aporte una sola vez con `AddWorkContributor<TContributor>()` en el módulo que lo instala.
2. Para un mensaje, indicá su `Function` en `QueuedMessageDefinition` y revisá `ResolvedBy` con la tabla de abajo. La señal o el turno ya dicen cuándo alcanza otra ejecución de la organización. Si hace falta identificar el mismo trabajo o la misma difusión, prevalece esa condición más específica.
3. Para un horario, copiá `Infrastructure/Modules/Forms/Retention/FormDocumentRetentionJob.cs`. Declarale `Function` y `Texts` a su `IScheduledJob`. El registro habitual con `AddScheduledJob` lo lleva al calendario.
4. En los recursos en español e inglés del área, completá `WorkFunction.<clave>.*` con nombre, qué incluye, qué se mide, efecto, qué hacer y unidad. Para `Job.<id>.*` agregá el nombre, para qué sirve, efecto, por qué no se edita y unidad. Usá `UnitOne` para una unidad y `Unit` para las demás cantidades. En `Job.<id>.Result` contá qué hizo el trabajo con su verbo, `{0}` para la cantidad y `{1}` para la unidad. En `Job.<id>.Zero` explicá qué pasó cuando la cantidad fue cero. Conservá los nombres de los módulos en sus propios archivos.
5. Probá el alta y el retiro con `WorkFunctionCatalogTests`. El catálogo valida lo instalado al iniciar. Si llega trabajo de otra versión, «Otros» conserva la cantidad sin exponer el identificador técnico en el resumen.

**Próximas altas.** Soporte declara `helpdesk.sync-requests` y `helpdesk.daily` en S1. El historial de avisos declara `notifications.run-due` en N1 y Automatizaciones declara `automations.run-due` en N2. Exportar mis datos declara sus dos mensajes en KAN-65. Cada área lo hace al registrar el trabajo o mensaje, con su propia prueba. Las vistas leen el catálogo instalado.

## Funciones

La función une un trabajo con su cola. La declara cada módulo y se va con él. Las seis primeras son del núcleo y no nombran a ningún módulo: lo exige `CoreTextsNeutralTests`.

| Clave | Nombre | Incluye | ¿Se nota? | Trabajos por horario | Mensajes |
|---|---|---|---|---|---|
| `deliveries` | Correos y mensajes | Códigos, invitaciones y avisos | Sí | 1 | `messaging.drain-outbox` |
| `accounts` | Cuentas y bajas | Recuperar el acceso y borrar una cuenta | Sí | 3 | `identity.notify-account-recovery` e `identity.process-account-deletion` |
| `invitations` | Invitaciones | El vencimiento de las invitaciones | No | 5 | `invitations.check-expiries` |
| `notifications` | Avisos de la campana | — | — | 6 | — |
| `limits` | Límites de uso | — | — | 7, 8 | — |
| `files` | Archivos | Fotos, audios y documentos que ya no se usan | No | 9 | `files.delete-stored-files` y `assistant.delete-released-files`: el segundo lo manda el Asistente, pero frenado no lo nota nadie |
| `integrations` | Integraciones | Credenciales por vencer | No | 10 | `integrations.check-credential-expiries` |
| `whatsapp.chats` | Chats de WhatsApp | Mensajes que llegan, sus fotos y audios, y los avisos de espera | Sí | 16 | `drain-inbound`, `download-chat-media`, `transcribe-chat-audios`, `transcribe-chat-audio`, `check-waiting-notices`, `recheck-waiting-notices` |
| `whatsapp.assistant` | Asistente en WhatsApp | Lo que contesta el Asistente en un chat | Sí | — | `run-assistant-turns`, `run-assistant-turn` |
| `whatsapp.broadcasts` | Difusiones | Promociones y envíos a muchos | Sí | — | `trigger-broadcast`, `check-broadcasts`, `recheck-broadcasts` |
| `whatsapp.templates` | Plantillas de WhatsApp | Los cambios que hace Meta | No | 15 | `sync-templates` |
| `whatsapp.forms` | Formularios por WhatsApp | Lo que un cliente contesta en un formulario | Sí | 14 | `check-flow-deprecation`, `resend-lost-flow-reply`, `prepare-form-document`, `copy-form-action-notices`, `copy-form-action-notice` |
| `forms.publications` | Publicación de formularios | Publicar y activar un formulario | Sí | — | `execute-publication`, `resume-activation` |
| `forms.actions` | Acciones de formularios | Lo que pasa después de aprobar una respuesta | Sí | — | `execute-action`, `reconcile-action`, `notify-stalled-action` |
| `forms.documents` | Documentos de Formularios | Leer una foto, un PDF o una planilla | Sí | 17 | `read-document`, `extract-document`, `auto-load-document`, `prepare-published-document-rereads` |
| `assistant.conversations` | Conversaciones del Asistente | Lo que se le pregunta al Asistente | Sí | 19, 20 | `execute-turn`, `transcribe-audio` |
| `assistant.budget` | Avisos del tope de IA | — | No | — | `recheck-budget-alerts` |

Son 17 funciones y cubren los 36 mensajes que hay al 27/12/2026. Lo que deja otra versión o un módulo quitado se junta en **«Otros»**, sin nombre técnico en la vista. **«¿Se nota?»** dice si alguien se queda sin algo mientras está frenada, y ordena la lista. **«Incluye» también lo leen el buscador y el Asistente:** quien atiende un reclamo escribe «código» y encuentra Correos y mensajes.

### Lo que cuenta cada una

Por defecto, los pedidos de su cola. Cuatro leen además lo suyo, y con algo para contar se ven al menos Demoradas:

| Función | Qué cuenta | Mientras tanto | Qué hacer |
|---|---|---|---|
| `deliveries` | Lo que espera salir hace más de 10 minutos y lo que, en las últimas 24 horas, venció sin salir o se cerró por una falla del servicio. Quedan afuera los rechazos por el destinatario y los correos que no se sabe si llegaron | Hay gente que no recibe códigos ni avisos | Avisarle ya a quien mantiene el servicio. Lo más común es que el servidor de correo haya rechazado la clave |
| `files` | Archivos liberados hace más de una hora que siguen en el almacén | Siguen ocupando lugar. No los ve nadie | Avisarle a quien mantiene el servicio |
| `whatsapp.broadcasts` | Difusiones en pausa, que siempre las pausa el sistema, y a cuántas personas les falta. Deja afuera las de una organización suspendida o con WhatsApp apagado: esperan a propósito y la organización no puede verlas | Esas personas no la recibieron, y no sigue sola | La organización la ve Pausada en WhatsApp › Difusiones, con el motivo y el botón |
| `assistant.budget` | Avisos del mes sin encolar ni vencer. Deja afuera los de una organización suspendida o con el Asistente apagado | El Asistente sigue andando. Nadie se enteró del aviso | Si la IA la paga la organización, que alguien suyo verifique su correo. Si la paga Plataforma, cargar el correo de soporte en Configuración |

Si una función tiene tanto pedidos en la cola como pendientes propios, muestra la cantidad, el desglose y la antigüedad de sus pendientes propios con el estado más grave de ambas fuentes. El detalle técnico conserva los pedidos por separado. Así, un aviso para procesar varios archivos no suma otro archivo. Si solo hay problemas en la cola, la unidad es «pedido». Los avisos del tope de IA no guardan cuándo se generaron. Su antigüedad llega sin dato, aunque se conozca el mes.

### Con qué se da por resuelto cada mensaje

| Mensajes | Se resuelve con |
|---|---|
| Los avisos que solo despiertan (`IsDrainSignal`), los cinco turnos por organización, `check-broadcasts` y `sync-templates` | Otro posterior del mismo mensaje y la misma organización que terminó |
| `execute-turn` y `execute-publication` | Otro pedido posterior del mismo turno o la misma publicación (`dispatch.work_id`) que terminó. Si los dos se pidieron a la misma hora exacta, el pendiente sigue visible |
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
| 9 · `files.safety-net` | Limpieza de cargas sin confirmar (Cargas sin confirmar) | Borra los archivos que alguien empezó a subir y no terminó | Nadie lo nota. Ocupan lugar | Después. Ya quedó separado del borrado |
| 10 · `integrations.feedback-retention` | Limpieza de comentarios de integraciones (Comentarios de integraciones) | Borra los comentarios viejos de las integraciones. El plazo se elige en Configuración | Nadie lo nota | Después. Ya quedó separado del aviso de credenciales |
| 14 · `whatsapp.flow-session-cleanup` | Limpieza de sesiones de formularios (Sesiones de formularios) | Borra las opciones y ubicaciones que quedaron de formularios ya contestados o vencidos | Nadie lo nota, pero quedan ubicaciones guardadas | **Entrega 2**, con pausa de hasta 7 días |
| 15 · `whatsapp.template-sync` | Revisión de plantillas de WhatsApp (Plantillas de WhatsApp) | Compara nuestras plantillas con las de Meta | Una que Meta cambió se ve como antes | Después. Las altas y bajas ya se recuperan solas |
| 16 · `whatsapp.message-retention` | Limpieza de mensajes de WhatsApp (Mensajes de WhatsApp) | Borra los chats que pasaron el plazo de cada organización | Quedan guardados más de lo prometido | Después. Pausa de hasta 7 días, nunca apagado |
| 17 · `forms.document-retention` | Limpieza de documentos de Formularios (Documentos de Formularios) | Vence las propuestas y borra los documentos que pasaron el plazo de cada organización | Quedan guardados más de lo prometido | Después, con advertencia |
| 19 · `assistant.retention` | Limpieza de conversaciones del Asistente (Conversaciones del Asistente) | Borra las conversaciones y adjuntos que pasaron el plazo de la configuración del Asistente | Quedan guardadas más de lo prometido | Después, con advertencia |
| 20 · `assistant.snapshot-retention` | Limpieza de copias del Asistente (Copias temporales del Asistente) | Vacía las copias de trabajo de más de un día | Nadie lo nota | Después. Cada 1 a 24 horas |

**Ya no tienen horario:** el 13 (retiro de formularios en WhatsApp) y el 18 (avisos del tope de IA), desde el 25/12, y el 2 (baja de cuentas), el 4 (vencimiento de invitaciones), el 11 (chats esperando) y el 12 (difusiones), desde el 26/12. Cada uno se sigue por su función. Si alguno queda, aparece solo en Horarios, protegido.

**Qué dice cada uno al terminar.** El detalle de quién se calla qué se levantó el 26/12 y va a cambiar con el punto 7. Lo que no cambia es la regla: cada falla que hoy se anota con `LogFailed`, `ExceptionLog.Write` o un `Result` ignorado suma una falla al resultado; un corte por tiempo de `CleanupDrain` marca trabajo pendiente; salir sin hacer nada dice por qué, y separa «no hacía falta» de «falta configurarlo». La cantidad lleva su unidad: «Borró 48 mensajes».

| Qué calla hoy | Trabajos |
|---|---|
| La falla de una organización o de una parte | 1, 3, 5, 9, 10, 14, 15, 16, 17, 19 y 20 |
| Solo la que vuelve como resultado con error. La que lanza una excepción sí deja la corrida fallida, sin decir cuántas | 6, 7 y 8 |
| Que se acabó el tiempo con trabajo pendiente | todos los que usan `CleanupDrain`. Desde el 26/12 queda en el log (`LogUnfinished`), y falta en el resultado |
| Que esta copia pasó las cuentas pendientes a la cola porque el proceso estaba apagado o sus claves no coincidían | 15 |
