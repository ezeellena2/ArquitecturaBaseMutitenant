# N2 · Recordatorios y demoras (spec)

**Estado:** pendiente · rehecha el 26/12/2026 contra `34a43b6ec` · [plan](plan.md) · [spec del área](../../spec.md)

Son dos entregas. **A · Recordatorios:** propios y gratis, en el núcleo. **B · Demoras:** «avisame si una aprobación se demora dos horas», en el módulo Automatizaciones y campañas.

## Qué leer

1. **Antes:** [N1](../n01-bandeja/spec.md), que da dónde guardar el aviso, y D4 a D7 en [decisiones](../../spec-parte-decisiones.md).
2. **Código:** `FormActionTurnWriter` (turno por organización), `WhatsAppWaitingNoticeTriggerIssuer` (esperas que se cancelan), `WhatsAppFlowRetirementSafetyNetParticipant` (volver a agendar al arrancar), `FormApprovalService`, `FormApprovalAccessGuard` y `FormApprovalQueryFilters` (qué ve quien aprueba).
3. **Fichas:** [trabajos-de-fondo](../../../../rules/trabajos-de-fondo.md) y [0080](../../../../decisions/0080-turno-por-organizacion-en-las-colas.md), [fechas-y-zonas](../../../../rules/fechas-y-zonas.md), [concurrencia](../../../../rules/concurrencia.md), [modulos](../../../../rules/modulos.md), [modulos-habilitados](../../../../rules/modulos-habilitados.md), [permisos](../../../../rules/permisos.md) y [lo que va en pantalla](../../../../despliegue/en-pantalla.md).

## Qué se construye

### A · Recordatorios

- Desde un aviso o una solicitud, «Recordarme»: día, hora y zona. Muestra cuándo va a avisar antes de guardar. Sin texto libre: el asunto es la solicitud elegida (decidido el 16/12). Una sola vez: no se repite.
- Llegada la hora, una sola novedad, con lo que pasa ahora: «Recordatorio: S-094. Sigue esperando desde el 25/12» o «…Ya se aprobó ayer a las 16:10». Si para entonces no la puede abrir, no avisa.
- Se cambia o se cancela mientras no pasó. Moverlo del lunes al martes y otra vez al lunes deja un solo aviso.
- Una hora que no existe por el cambio de horario se corre a la primera que sí y se avisa antes de guardar. Una repetida usa la primera.
- Funciona sin módulos pagos. Personal, con «Revisar mis pendientes» como asunto fijo, va después: hoy no tiene dónde guardar una novedad.

### B · Demoras

Una regla dice: **si una solicitud de [formulario] sigue sin decidirse después de [2 horas], avisar a [mí · un rol].**

| | A mí | A un rol |
|---|---|---|
| Quién la crea | quien puede ver esas solicitudes: porque un rol suyo las aprueba, o con `formrecords.read` | `automations.manage`, más `formrecords.read` para el formulario y `roles.read` para elegir el rol |
| Quién la ve y la cambia | solo esa persona | quien tiene `automations.read` y `.manage` |
| Dónde | en Avisos → Mis recordatorios, y por el chat | en Administración → Automatizaciones |
| Cómo empieza | andando, al confirmarla | en borrador. La activa una persona en la pantalla, después de probarla |
| Cuándo termina | cuando la borra o deja la organización | sigue aunque se vaya quien la hizo (D4) |

- **«Avisame» es la regla para uno mismo.** «Avisale a Supervisión» es la de un rol. Se adelanta de N8: la regla personal ya está aprobada en `NA-Condiciones`.
- **Lo propio no se mezcla con lo de la organización.** Va en tablas aparte. No aparece en Agenda, en Reglas, en un reporte, en una exportación, por MCP ni en la auditoría.
- **Los formularios que se ofrecen salen de lo que esa persona ve,** también cuando hay uno solo, y «hoy hay 3 esperando» cuenta solo esas. Si nombra otro, se contesta lo mismo que si no existiera.
- **Vale para las solicitudes que lleguen desde que empieza.** Al crearla se dice cuántas hay esperando hoy, con su enlace, y que esas no cuentan. Incluirlas (D7) va en la segunda vuelta de B.
- **A quién le llega,** en un rol: a quienes lo tienen y pueden ver esa solicitud en ese momento. Nunca a quien la cargó. Si no queda nadie, la regla muestra «Sin destinatarios habilitados» y no se desvía a otro.
- **Qué dice.** «S-091 de Solicitud de compra pasó 2 horas sin que nadie la decida. Lo pediste vos.» o «…Tu organización le avisa a Supervisión.» El motivo lo arma el sistema: nunca lleva el nombre de la regla, que es texto libre.
- **Se corta sola** si la deciden, la corrigen o la anulan antes. Corregida, empieza otra espera.
- **Un aviso por solicitud y persona** (D5). Si otra regla salta después, ese aviso se actualiza, suma el motivo y vuelve a figurar sin leer.
- **Al pausar,** se cancelan los avisos pendientes que todavía pueden detenerse. Al reanudar, solo se consideran solicitudes nuevas. Es el texto aprobado de la 06.
- **La propia que dejó de andar se ve,** con su motivo: «En pausa: estos avisos se apagaron en tu organización el 03/01/2027», con «Reanudar», o «No te podemos avisar: ya no ves esas solicitudes».
- **Probar sin enviar** toma una solicitud real y dice qué pasaría y a cuántos les llegaría, nunca a quiénes ni sus preferencias. Hace falta poder ver esa solicitud. No guarda ni avisa.
- Son horas corridas: cuentan la noche y el fin de semana, y se dice. Las hábiles llegan con el calendario de [N8](../n08-secuencias/spec.md).

**El permiso de Automatizaciones nunca alcanza solo.** Cada solicitud, formulario y cantidad pide además el del área. Con `automations.read` y sin `formrecords.read` se ve la regla y la hora, y no la S-091 ni cuántas hay. Vale igual para una credencial.

**El módulo** se llama `automations`, arranca apagado y lo prende Plataforma por organización, como hoy Formularios. No espera el cobro. Al apagarlo, las reglas quedan en pausa, sus avisos pendientes se cancelan y los recordatorios siguen. Al volver a prenderlo no manda atrasados, y cada una se reanuda a mano.

### Los topes

Los fija Plataforma en Configuración, al lado del plazo del historial que dejó [N1](../n01-bandeja/spec.md#datos).

| Qué | De quién | Empieza en | Se puede |
|---|---|---|---|
| Recordatorios pendientes por persona | núcleo: `PlatformSettings` | 100 | 10 a 500 |
| Meses para adelante | núcleo | 12 | 1 a 12 |
| Reglas propias por persona | Automatizaciones: su aporte de límites y su sección en esa página, como WhatsApp | 20 | 1 a 100 |
| Reglas por organización | Automatizaciones | 50 | 1 a 500 |

Al llegar, 409 con el tope. Bajarlo no borra lo que ya está. Sin el de reglas, una persona haría abrir cientos de esperas por cada solicitud que cargan los demás.

## Pantallas

Aprobadas, menos `NT2-Demora`. La lista compacta manda sobre la fila y V3B, sobre lo demás.

| Tablero | Entrega |
|---|---|
| `LC2-V3B-Recordatorios` · `V3B-Recordatorios` | A |
| `V3B-Recordatorio` | A. Es un diálogo |
| `NT2-Demora` · `M-NT2-Demora` | B, la regla para uno mismo: un diálogo corto. **Falta que la apruebe Ezequiel** |
| `LC3-V3B-Reglas` · `V3B-Reglas` | B |
| `V3B-Regla` | B, la de un rol. Queda como está |
| `V3B-Simulacion` · `V3B-Agenda` (`LC2-V3B-Agenda`) | B |
| `NA-Condiciones` · `NA-Impacto` | B, solo el autor que se fue. El impacto, en la segunda vuelta |

A Mis recordatorios se llega con un botón en Avisos. Las listas van por páginas y se usan con teclado. Ahí van los recordatorios y, si el módulo está prendido, «Si algo se demora»: quien no administra no entra al editor de reglas, y así encuentra lo suyo. Reglas y Agenda, en Administración → Automatizaciones. Los topes usan el patrón de Configuración que ya existe.

## Contrato

**A,** en `/api/organization/me/notifications/reminders`: `GET` (paginado, con `state?`), `POST` con `Idempotency-Key`, `PUT /{id}` y `DELETE /{id}` con `version`. Entran `subject` (tipo e identificador), `localDate`, `time` y `zone`. Sale además `dueAtUtc`, `state` y `text`. Sin permiso propio. Sus topes, en `GET` y `PUT /api/platform/settings`, como el plazo de N1.

**B,** en `/api/organization/automations`, con el módulo prendido:

| Ruta | Permiso |
|---|---|
| `GET rules`, `GET rules/{id}`, `GET schedule` | `automations.read`. La solicitud y las cantidades, solo con `formrecords.read` |
| `POST rules`, `PUT rules/{id}`, `POST rules/preview` | `automations.manage`, `formrecords.read` y `roles.read` |
| `DELETE rules/{id}` (solo borrador); `POST rules/{id}/activate`, `/pause` y `/resume`, con `version` y motivo | `automations.manage` |
| `GET me/delay-alerts/forms`: los formularios que puede elegir y cuántas ve esperando, por páginas y con `search?` | ver esas solicitudes |
| `GET`, `POST`, `PUT` y `DELETE me/delay-alerts`, y `POST me/delay-alerts/{id}/resume` | ídem |
| `GET` y `PUT /api/platform/automations/settings`: sus dos topes, con `version` y motivo. No pide el módulo prendido | `platform.settings.manage`, como los de Formularios |

**Errores:** `Notifications.Reminder.Past` (422), `Notifications.Reminder.SubjectNotFound` (404), `Notifications.Reminder.LimitReached` y `Notifications.Rule.LimitReached` (409), `Notifications.Rule.Duplicate` (409), `Notifications.Rule.FormNotFound` (404: no existe o no la ve), `Notifications.Rule.InvalidRole` (422) y `General.ConcurrencyConflict` (409).

**Entre módulos.** Formularios no conoce Automatizaciones. Al abrir y al cerrar una aprobación avisa a `IWaitingEpisodeObserver`, del núcleo. Automatizaciones pregunta si sigue abierta y quién puede verla por `IWaitingEpisodeSource`. Sin alguno de los dos módulos, el otro sigue andando. Los tres puertos van en `Interfaces/Integrations/Notifications/`.

## Datos

Todas operativas menos la última, con `ITenantOwned`, filtro, RLS, su fila en el inventario y en `TableRetention.txt`, y su cruce en `StorageCrossings.txt`.

| Tabla | Qué guarda | Claves |
|---|---|---|
| `NoticeReminders` (A) | período, asunto y sus etiquetas, fecha local, hora, zona, `DueAtUtc`, revisión y estado | por período y fecha |
| `AutomationDelayAlerts` y `AutomationDelayAlertWaits` (B, propias) | período, formulario, demora y estado; y cada solicitud que espera, con su `DueAtUtc` | una por período, formulario y demora; una espera por solicitud |
| `AutomationRules` y `AutomationRuleRevisions` (B, de la organización) | nombre, revisión activa y en borrador, y estado; formulario, demora y rol de cada revisión, que no se edita | una activa por misma condición y destino |
| `AutomationWaits` (B, de la organización) | regla y revisión, solicitud, `DueAtUtc`, estado e intentos | una por regla y solicitud |
| `AutomationPlatformSettings` (B) | los dos topes de Automatizaciones. **Central,** de Plataforma | una fila |

**Quién despierta.** Un solo **despertador por organización** ([0080](../../../../decisions/0080-turno-por-organizacion-en-las-colas.md)): un turno, `notifications.run-due`, agendado para lo más próximo. Al llegar hace lo vencido de a tandas y se agenda para lo que sigue. Si alguien pide algo antes, el nuevo reemplaza al agendado. Los recordatorios son del núcleo; las esperas y, en N3, los resúmenes se suman por un puerto, `INoticeDueSource`.

- **Por qué no un mensaje por recordatorio.** Serían miles esperando meses en la cola. Si RabbitMQ la pierde, no llegan y nadie se entera: hoy solo hay un procedimiento a mano de hasta cien, y [Mensajería](../../../trabajos-de-fondo/10-mensajeria/plan.md) pide resolverlo antes de habilitar demoras largas. Con el despertador, lo pendiente está en la tabla.
- **Reposición.** Al arrancar una copia, y nunca por reloj, se vuelve a agendar el turno de cada organización que tiene algo pendiente. Repetirlo no hace nada. Lo de un módulo, solo donde está prendido.
- **La ruta.** `messaging.route_message` y `messaging.hold_turn` tienen una lista cerrada. Va una sola migración, en A, que suma este turno a la versión vigente de las dos funciones. B y N3 no necesitan otra.
- Nada mira el reloj cada tanto.

**Datos personales.** Al terminar la membresía se borran los recordatorios y las reglas propias de ese período, **con sus esperas.** Una prueba busca el período terminado en todas las tablas y exige cero. Las reglas de la organización quedan, sin nombre de autor si borra su cuenta. Nada propio es auditable.

**Dos versiones.** El turno se consume un despliegue antes de emitirse. La copia vieja no abre esperas: una solicitud que entró por ahí durante el despliegue no avisa.

**Volumen.** Una espera por solicitud y regla del mismo formulario. Se borran con el mismo plazo del historial.

## Pasos

Están en el [plan](plan.md#back).

## Acciones del asistente

La matriz completa, en [canales](../../spec-parte-canales.md). Toda tarjeta que crea un aviso dice **dónde va a llegar**, en su `Effect`: «Te va a aparecer en la campana de la app. Por WhatsApp todavía no te podemos avisar». Lo propio va con el requisito `Self` de la base. Las lecturas de recordatorios y de reglas devuelven `id` y `version`: sin eso no se puede cambiar ninguno por el chat. Si hay varios formularios, van como `Choices`, para tocar.

| Clave | Confirma con | MCP externo |
|---|---|---|
| `my_reminders@1`, `my_delay_alerts@1` | es una lectura. La segunda dice desde cuándo vale cada una y si dejó de andar: así se contesta «¿por qué no me avisaste de la 91?» | no: es de la persona |
| `reminders.create@1`, `reminders.edit@1`, `delayalerts.create@1`, `delayalerts.edit@1`, `delayalerts.resume@1`, `notices.save@1` | botón: es propio y se deshace | no |
| `reminders.cancel@1`, `delayalerts.remove@1` | pantalla: quita algo | no |
| `org_automation_rules@1`, `org_automation_schedule@1`, `org_automation_preview@1` y el reporte `automation_waits@1` | es una lectura, solo de lo de la organización. El reporte y la prueba piden `formrecords.read` | sí |
| `automations.rules.create@1`, `automations.rules.edit@1` | botón. Queda en borrador, sin avisar a nadie, y la descripción lo dice | sí, el borrador |
| `automations.rules.remove@1`, activar, pausar y reanudar | pantalla: avisa a muchos o quita | no: lo decide una persona |

## Aceptación de contrato

### AV-02A · Un recordatorio, un aviso

**Cambio.** Modificado

**Prueba.** Crear para el lunes a las 9, pasarlo al martes y volver al lunes. Repetir con dos copias, perdiendo el permiso antes de la hora, con la solicitud ya aprobada y con una ajena. Crear uno a 30 días, borrar la cola de RabbitMQ y reiniciar.

**Resultado exigido.** Una sola novedad, el lunes, con el estado de ese momento. Sin permiso, ninguna. La ajena da 404 y no agenda nada. El de 30 días llega una vez y a su hora.

### AV-02B · La demora se corta

**Cambio.** Modificado

**Prueba.** Con una regla de dos horas, decidir una solicitud a la hora y 59, otra justo al vencer desde otra copia, corregir una tercera y pausar la regla con una cuarta esperando.

**Resultado exigido.** Avisa solo por la que sigue abierta. La que se decide en el mismo instante tiene un solo resultado. La corregida espera de nuevo. Al reanudar, la cuarta no avisa.

### AV-02C · De quién es la regla

**Cambio.** Modificado

**Prueba.** Que se vaya quien hizo una regla de rol y quien hizo una para sí con treinta esperas. Vaciar el rol. Hacer coincidir una regla propia y una de rol sobre la misma solicitud. Mirar Agenda, Reglas, el reporte, la auditoría y las herramientas de una credencial.

**Resultado exigido.** La de rol sigue. De la propia no queda nada, tampoco sus esperas. Sin nadie en el rol no se desvía. La coincidencia deja un aviso con los dos motivos. En ninguna vista de la organización aparece que existe una propia.

### AV-02D · «Avisame si se demora dos horas»

**Cambio.** Agregado

**Prueba.** Decirlo en el Asistente, por WhatsApp y con una credencial MCP. Repetirlo aprobando dos formularios, sin el permiso, con el módulo apagado, con un formulario que aprueba otro rol, sobre una sola solicitud, y tocando el botón dos veces. Después, «cambialo a 3 horas».

**Resultado exigido.** En los dos primeros, una regla propia andando, y se dice que llega a la campana. Con dos formularios, pregunta cuál. El ajeno se contesta como si no existiera. Con la credencial, la personal no existe y la de rol queda en borrador. Sin permiso o sin módulo lo dice y ofrece recordarle una solicitud. Dos toques, una regla.

### AV-02E · Sin módulo no se rompe nada

**Cambio.** Agregado

**Prueba.** Apagar Automatizaciones con reglas y esperas vivas, y después sacarlo del código con la base vacía.

**Resultado exigido.** Los recordatorios, el historial y Formularios siguen. Las rutas del módulo dan 404. Al prenderlo de nuevo no llegan atrasados, y cada regla propia muestra que está en pausa y se puede reanudar.

### AV-02F · Automatizaciones no abre Formularios

**Cambio.** Agregado

**Prueba.** Con una persona y con una credencial que tienen solo `automations.read`, pedir la agenda, el reporte y la prueba de una regla. Con `automations.manage` y sin `roles.read`, crear una.

**Resultado exigido.** Se ve la regla y su hora. Ni la solicitud, ni el número, ni cuántas hay. No se puede elegir un rol ni saber a cuántos les llega.

## Cómo se cierra

«Recordame» y «avisame si se demora» se piden desde la pantalla, el Asistente y WhatsApp, y llegan una sola vez a la campana. La demora se corta si alguien decide antes; el recordatorio llega igual y dice qué pasó. Una regla para un rol nace en borrador y la activa una persona. Sin el módulo, los recordatorios siguen. El recorrido está en el [plan](plan.md#verificación).

## Qué verificar al arrancar

| Qué | Qué asume esta spec |
|---|---|
| Acciones propias en Empresa | la base común de IA ya sumó `AssistantActionRequirement.Self` (E1a) y el botón (E3). Hoy una acción de Empresa sin permiso no pasa `AssistantActionDeclarationTests`. Sin eso, A sale con su lectura y su pantalla |
| Las dos funciones de la cola | la última migración que las reescribió. La nueva parte de esa: si no, borra lo que sumó otro |
| Demora máxima de RabbitMQ | se prueba con la versión instalada. Si no llega al tope, el turno se agenda en tramos |
| `PlatformSettings` | nadie más la tiene abierta |
| Módulos | cómo se declara un módulo para poder venderlo |

## Decisiones tomadas

- `automations.rules.*` y no `rules.*`: Formularios ya habla de reglas.
- Un despertador para todo lo que tiene fecha: menos rutas, y una sola forma de recuperarlo.
- Las reglas propias son más simples que las de un rol: sin borrador, revisiones ni activación.

## Fuera de esta etapa

Correo ([N3](../n03-correo/spec.md)), avisar por WhatsApp ([N7](../n07-whatsapp/spec.md)), horas hábiles, varios pasos y reglas por empresa ([N8](../n08-secuencias/spec.md)). Recordatorios que se repiten o con texto libre.
