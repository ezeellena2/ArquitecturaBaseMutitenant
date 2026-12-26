# N2 · Recordatorios y demoras (spec)

**Estado:** pendiente · rehecha el 26/12/2026 contra `34a43b6ec` · [plan](plan.md) · [spec del área](../../spec.md)

Son dos entregas. **A · Recordatorios:** propios y gratis, en el núcleo. **B · Demoras:** «avisame si una aprobación se demora dos horas», en el módulo Automatizaciones y campañas.

## Qué leer

1. **Antes:** [N1](../n01-bandeja/spec.md), que da dónde guardar el aviso, y D4 a D7 en [decisiones](../../spec-parte-decisiones.md).
2. **Código:** `WhatsAppBroadcastTriggerIssuer` (una fecha y su revisión), `WhatsAppWaitingNoticeTriggerIssuer` (esperas que se cancelan), `FormActionTurnWriter` (turno por organización), `FormApprovalService` y `FormApprovalAccessGuard`.
3. **Fichas:** [trabajos-de-fondo](../../../../rules/trabajos-de-fondo.md), [fechas-y-zonas](../../../../rules/fechas-y-zonas.md), [concurrencia](../../../../rules/concurrencia.md), [modulos](../../../../rules/modulos.md), [modulos-habilitados](../../../../rules/modulos-habilitados.md) y [permisos](../../../../rules/permisos.md).

## Qué se construye

### A · Recordatorios

- Desde un aviso o una solicitud, «Recordarme»: día, hora y zona. Muestra cuándo va a avisar antes de guardar. Sin texto libre: el asunto es la solicitud elegida (decidido el 16/12).
- Llegada la hora, una sola novedad: «Hora de revisar la solicitud S-082», con su enlace. Si para entonces no la puede abrir, no avisa.
- Se cambia o se cancela mientras no pasó. Moverlo del lunes al martes y otra vez al lunes deja un solo aviso.
- Una hora que no existe por el cambio de horario se corre a la primera que sí y se avisa antes de guardar. Una repetida usa la primera.
- Hasta un año adelante y cien pendientes por persona.
- Funciona sin módulos pagos. Personal, con «Revisar mis pendientes» como asunto fijo, va después: hoy no tiene dónde guardar una novedad.

### B · Demoras

Una regla dice: **si una solicitud de [formulario] sigue sin decidirse después de [2 horas], avisar a [mí · un rol].**

| | A mí | A un rol |
|---|---|---|
| Quién la crea | quien puede ver esas solicitudes: `formapprovals.decide` o `formrecords.read` | `automations.manage` |
| Quién la ve y la cambia | solo esa persona | quien tiene `automations.read` y `.manage` |
| Cómo empieza | andando, al confirmarla | en borrador. La activa una persona en la pantalla, después de probarla |
| Cuándo termina | cuando la borra o deja la organización | sigue aunque se vaya quien la hizo (D4) |

- **«Avisame» es la regla para uno mismo.** «Avisale a Supervisión» es la de un rol. Se adelanta de N8: la regla personal ya está aprobada en `NA-Condiciones`.
- **Vale para las solicitudes que lleguen desde que empieza.** Al crearla se dice cuántas hay esperando hoy, con su enlace. Incluir las que ya esperaban (D7) va en la segunda vuelta de B.
- **A quién le llega,** en un rol: a quienes lo tienen y pueden ver esa solicitud en ese momento. Nunca a quien la cargó. Si no queda nadie, la regla muestra «Sin destinatarios habilitados» y no se desvía a otro.
- **Se corta sola** si la deciden, la corrigen o la anulan antes. Corregida, empieza otra espera.
- **Un aviso por solicitud y persona** (D5). Si otra regla salta después, ese aviso se actualiza, suma el motivo y vuelve a figurar sin leer.
- **Al pausar,** se cancelan los avisos pendientes que todavía pueden detenerse. Al reanudar, solo se consideran solicitudes nuevas. Es el texto aprobado de la 06.
- **Probar sin enviar** toma una solicitud real que la persona puede ver y dice qué pasaría. No guarda ni avisa.
- Son horas corridas. Las hábiles llegan con el calendario de [N8](../n08-secuencias/spec.md).

**El módulo** se llama `automations`, arranca apagado y lo prende Plataforma por organización, como hoy Formularios. No espera el cobro. Al apagarlo, las reglas quedan en pausa, sus avisos pendientes se cancelan y los recordatorios siguen. Al volver a prenderlo no manda atrasados.

## Pantallas

Aprobadas, menos `NT2-Demora`. La lista compacta manda sobre la fila y V3B, sobre lo demás.

| Tablero | Entrega |
|---|---|
| `LC2-V3B-Recordatorios` · `V3B-Recordatorios` | A |
| `V3B-Recordatorio` | A. Es un diálogo |
| `LC3-V3B-Reglas` · `V3B-Reglas` | B |
| `NT2-Demora` · `M-NT2-Demora` | B, la regla para uno mismo: un diálogo corto. **Falta que la apruebe Ezequiel** |
| `V3B-Regla` | B, la de un rol. Queda como está |
| `V3B-Simulacion` · `V3B-Agenda` (`LC2-V3B-Agenda`) | B |
| `NA-Condiciones` · `NA-Impacto` | B, solo el autor que se fue. El impacto, en la segunda vuelta |

Lo propio va en Avisos → Mis recordatorios: los recordatorios y, si el módulo está prendido, «Si algo se demora». Quien no administra no entra al editor de reglas, y así encuentra lo suyo. Reglas y Agenda, en Administración → Automatizaciones.

## Contrato

**A,** en `/api/organization/me/notifications/reminders`: `GET` (paginado, con `state?`), `POST` con `Idempotency-Key`, `PUT /{id}` y `DELETE /{id}` con `version`. Entran `subject` (tipo e identificador), `localDate`, `time` y `zone`. Sale además `dueAtUtc`, `state` y `text`. Sin permiso propio.

**B,** en `/api/organization/automations`, con el módulo prendido:

| Ruta | Permiso |
|---|---|
| `GET rules`, `GET rules/{id}`, `GET schedule` | `automations.read` |
| `POST rules`, `PUT rules/{id}`, `DELETE rules/{id}` (solo borrador), `POST rules/preview` | `automations.manage` |
| `POST rules/{id}/activate`, `/pause` y `/resume`, con `version` y motivo | `automations.manage` |
| `GET`, `POST`, `PUT` y `DELETE me/delay-alerts` | el de ver esas solicitudes |

**Errores:** `Notifications.Reminder.Past` (422), `Notifications.Reminder.SubjectNotFound` (404), `Notifications.Reminder.LimitReached` (409), `Notifications.Rule.Duplicate` (409), `Notifications.Rule.InvalidRole` (422) y `General.ConcurrencyConflict` (409).

**Entre módulos.** Formularios no conoce Automatizaciones. Al abrir y al cerrar una aprobación avisa a `IWaitingEpisodeObserver`, del núcleo. Automatizaciones pregunta si sigue abierta y quién puede verla por `IWaitingEpisodeSource`. Sin alguno de los dos módulos, el otro sigue andando.

## Datos

Todas operativas, con `ITenantOwned`, filtro, RLS y su fila en el inventario y en `TableRetention.txt`.

| Tabla | Qué guarda | Claves |
|---|---|---|
| `NoticeReminders` (A) | período, asunto y sus etiquetas, fecha local, hora, zona, `DueAtUtc`, `ScheduleRevision` y estado | por período y fecha |
| `AutomationRules` (B) | nombre, revisión activa y en borrador, estado y `OwnerPeriodId`, vacío si es de la organización | una activa por misma condición y destino |
| `AutomationRuleRevisions` (B) | formulario, demora y rol. No se editan | regla y número |
| `AutomationWaits` (B) | regla y revisión, solicitud, `DueAtUtc`, estado, intentos | una por regla y solicitud. Índice por lo que vence |

**Quién despierta.** A: un mensaje con demora por recordatorio, guardado en la misma transacción, con la revisión. El que llega con una revisión vieja no hace nada. B: un turno por organización que se agenda para la espera más próxima ([0080](../../../../decisions/0080-turno-por-organizacion-en-las-colas.md)), porque una carga de mil solicitudes abre mil esperas. Nada mira el reloj cada tanto.

**Datos personales.** Al terminar la membresía se borran los recordatorios y las reglas propias de ese período. Las de la organización quedan, sin nombre de autor si borra su cuenta.

**Dos versiones.** Los mensajes nuevos se consumen un despliegue antes de emitirse. La copia vieja no abre esperas: una solicitud que entró por ahí durante el despliegue no avisa.

**Volumen.** Una espera por solicitud y regla del mismo formulario. Se borran 90 días después de resueltas.

## Pasos

Están en el [plan](plan.md#back).

## Acciones del asistente

La matriz completa, en [canales](../../spec-parte-canales.md).

| Clave | Confirma con | MCP externo |
|---|---|---|
| `my_reminders@1`, `my_delay_alerts@1` | es una lectura | no: es de la persona |
| `reminders.create@1`, `reminders.edit@1`, `delayalerts.create@1`, `notices.save@1` | botón: es propio y se deshace | no |
| `reminders.cancel@1`, `delayalerts.remove@1` | pantalla: quita algo | no |
| `org_automation_rules@1`, `org_automation_schedule@1`, `org_automation_preview@1` y el reporte `automation_waits@1` | es una lectura | sí |
| `automations.rules.create@1`, `automations.rules.edit@1` | botón. Queda en borrador, sin avisar a nadie | sí, el borrador |
| `automations.rules.remove@1`, activar, pausar y reanudar | pantalla: avisa a muchos o quita | no: lo decide una persona |

## Aceptación de contrato

### AV-02A · Un recordatorio, un aviso

**Cambio.** Modificado

**Prueba.** Crear para el lunes a las 9, pasarlo al martes y volver al lunes. Dejar llegar los tres mensajes, en dos copias. Repetir perdiendo el permiso antes de la hora, y con una solicitud ajena.

**Resultado exigido.** Una sola novedad, el lunes. Sin permiso, ninguna. La ajena da 404 y no agenda nada.

### AV-02B · La demora se corta

**Cambio.** Modificado

**Prueba.** Con una regla de dos horas, decidir una solicitud a la hora y 59, otra justo al vencer desde otra copia, corregir una tercera y pausar la regla con una cuarta esperando.

**Resultado exigido.** Avisa solo por la que sigue abierta. La que se decide en el mismo instante tiene un solo resultado. La corregida espera de nuevo. Al reanudar, la cuarta no avisa.

### AV-02C · De quién es la regla

**Cambio.** Modificado

**Prueba.** Que se vaya quien hizo una regla de rol y quien hizo una para sí. Vaciar el rol. Hacer coincidir una regla propia y una de rol sobre la misma solicitud.

**Resultado exigido.** La de rol sigue y la propia termina. Sin nadie en el rol no se desvía. La coincidencia deja un aviso con los dos motivos.

### AV-02D · «Avisame si se demora dos horas»

**Cambio.** Agregado

**Prueba.** Decirlo en el Asistente, por WhatsApp y con una credencial MCP. Repetirlo sin el permiso, con el módulo apagado, y tocando el botón dos veces.

**Resultado exigido.** En los dos primeros, una regla propia andando. Con la credencial, la personal no existe y la de rol queda en borrador. Sin permiso o sin módulo lo dice y ofrece recordarle una solicitud puntual. Dos toques, una regla.

### AV-02E · Sin módulo no se rompe nada

**Cambio.** Agregado

**Prueba.** Apagar Automatizaciones con reglas y esperas vivas, y después sacarlo del código con la base vacía.

**Resultado exigido.** Los recordatorios, el historial y Formularios siguen. Las rutas del módulo dan 404. Al prenderlo de nuevo no llegan atrasados.

## Cómo se cierra

«Recordame» y «avisame si se demora» se piden desde la pantalla, el Asistente y WhatsApp, llegan una sola vez y se cortan si alguien resuelve antes. Una regla para un rol nace en borrador y la activa una persona. Sin el módulo, los recordatorios siguen. El recorrido está en el [plan](plan.md#verificación).

## Qué verificar al arrancar

| Qué | Qué asume esta spec |
|---|---|
| Acciones propias en Empresa | la base común de IA suma un requisito «de la propia persona». Hoy una acción de Empresa sin permiso no pasa `AssistantActionDeclarationTests`. Sin eso, A sale con su lectura y su pantalla |
| Demora máxima de RabbitMQ | se prueba un año con la versión instalada. Si no llega, se parte en tramos |
| Módulos | cómo se declara un módulo para poder venderlo |

## Decisiones tomadas

- `automations.rules.*` y no `rules.*`: Formularios ya habla de reglas.
- Los recordatorios no usan el turno por organización: son de a uno y los pide una persona.

## Fuera de esta etapa

Correo ([N3](../n03-correo/spec.md)), horas hábiles, varios pasos y reglas por empresa ([N8](../n08-secuencias/spec.md)).
