# N2 · Recordatorios y demoras (spec)

**Estado:** pendiente · rehecha el 26/12/2026 contra `34a43b6ec` · [plan](plan.md) · [spec del área](../../spec.md)

Son dos entregas, y pueden ir a la par. **A · Recordatorios:** propios y gratis, en el núcleo. **B · Demoras:** «avisame si una aprobación se demora dos horas», en el módulo Automatizaciones y campañas.

## Qué leer

1. **Antes:** [N1](../n01-bandeja/spec.md), que da dónde guardar el aviso, y D4 a D7 en [decisiones](../../spec-parte-decisiones.md).
2. **Código:** `FormActionTurnWriter` e `IOrganizationTurnWork` (turno por organización), `OrganizationTurnQueue` con `messaging.hold_turn` (la marca del turno), `WhatsAppFlowRetirementSafetyNetParticipant` (volver a agendar al arrancar), `FormApprovalService`, `FormApprovalAccessGuard` y `FormApprovalQueryFilters` (qué ve quien aprueba).
3. **Fichas:** [trabajos-de-fondo](../../../../rules/trabajos-de-fondo.md) y [0080](../../../../decisions/0080-turno-por-organizacion-en-las-colas.md), [fechas-y-zonas](../../../../rules/fechas-y-zonas.md), [concurrencia](../../../../rules/concurrencia.md), [modulos](../../../../rules/modulos.md), [modulos-habilitados](../../../../rules/modulos-habilitados.md), [permisos](../../../../rules/permisos.md) y [lo que va en pantalla](../../../../despliegue/en-pantalla.md).

## Qué se construye

### Quién ve qué

Vale para las dos entregas. Una persona **ve las solicitudes de un formulario** si tiene `formrecords.read`, o si un rol suyo las aprueba según las reglas vigentes de ese formulario, haya o no alguna esperando. Hoy la cola de quien aprueba trae solo las abiertas: con eso, el formulario desaparecería cada vez que termina de decidir.

Quien solo aprueba **deja de poder abrir una solicitud cuando se decide.** Por eso lo que se le avisa después no dice el resultado ni lleva enlace.

### A · Recordatorios

- Desde un aviso o una solicitud que puede abrir, «Recordarme»: día, hora y zona. Muestra cuándo va a avisar antes de guardar. Sin texto libre: el asunto es la solicitud elegida (decidido el 16/12). Una sola vez: no se repite.
- Llegada la hora, una sola novedad, con lo que pasa en ese momento:

| Pasa esto | Dice |
|---|---|
| Sigue esperando | «Recordatorio: S-094. Sigue esperando desde el 25/12/2026, 15:20.» |
| Se decidió y la puede abrir | «Recordatorio: S-094. Se aprobó el 26/12/2026, 16:10.» |
| Se decidió y solo la aprobaba | «Recordatorio: S-094 ya no espera tu decisión.» |
| Perdió el permiso sobre ese formulario | no llega |

- Se cambia o se cancela mientras no pasó. Moverlo del lunes al martes y otra vez al lunes deja un solo aviso.
- Una hora que no existe por el cambio de horario se corre a la primera que sí y se avisa antes de guardar. Una repetida usa la primera.
- Funciona sin módulos pagos. Personal, con «Revisar mis pendientes» como asunto fijo, va después: hoy no tiene dónde guardar una novedad.

### B · Demoras

Una regla dice: **si una solicitud de [formulario] sigue sin decidirse después de [2 horas], avisar a [mí · un rol].**

| | A mí | A un rol |
|---|---|---|
| Quién la crea | quien ve esas solicitudes | `automations.manage`, `formrecords.read` para el formulario y `roles.read` para elegir el rol |
| Quién la ve y la cambia | solo esa persona | quien tiene `automations.read` o `.manage`, y `formrecords.read` |
| Dónde | en Avisos → Mis recordatorios, y por el chat | en Administración → Automatizaciones |
| Cómo empieza | andando, al confirmarla | en borrador. La activa una persona en la pantalla, después de probarla |
| Cuándo termina | cuando la borra o deja la organización | sigue aunque se vaya quien la hizo (D4) |

- **«Avisame» es la regla para uno mismo.** «Avisale a Supervisión» es la de un rol: tiene un solo destino, así que «a Supervisión y a mí» son dos. Se adelanta de N8: la regla personal ya está aprobada en `NA-Condiciones`.
- **Lo propio no se mezcla con lo de la organización.** Va en tablas aparte. No aparece en Agenda, en Reglas, en un reporte, en una exportación, por MCP ni en la auditoría.
- **Los formularios que se ofrecen salen de lo que esa persona ve,** también cuando hay uno solo, y «hoy hay 3 esperando» cuenta solo esas. Si nombra otro, se contesta lo mismo que si no existiera. A quien no ve ninguno, como Lucía, «Si algo se demora» no le aparece.
- **Vale para las solicitudes que lleguen desde que empieza.** Al crearla se dice cuántas hay esperando, con su enlace, y que esas no cuentan. Incluirlas (D7) va en la segunda vuelta de B. Cambiar la demora también vale para las que lleguen después: las que ya esperan siguen con el plazo de antes.
- **A quién le llega,** en un rol: a quienes lo tienen y ven ese formulario en ese momento. Nunca a quien la cargó. Si no queda nadie, la regla muestra «Sin destinatarios habilitados» y no se desvía a otro.
- **Qué dice.** «S-091 de Solicitud de compra pasó 2 horas sin que nadie la decida. Lo pediste vos.», «…Tu organización le avisa a Supervisión.» o las dos cosas, si coinciden. El motivo lo arma el sistema: nunca lleva el nombre de la regla, que es texto libre. Queda en Novedades mientras esa persona vea el formulario, sin enlace si ya no la puede abrir.
- **Se corta sola** si la deciden, la corrigen o la anulan antes. Corregida, empieza otra espera.
- **Un aviso por solicitud y persona** (D5). Si otra regla salta después, ese aviso se actualiza, suma el motivo y vuelve a figurar sin leer.
- **Al pausar,** se cancelan los avisos pendientes que todavía pueden detenerse. Al reanudar, solo se consideran solicitudes nuevas. Es el texto aprobado de la 06.
- **La propia que dejó de andar se ve,** con su motivo: «En pausa: estos avisos se apagaron en tu organización el 03/01/2027», con «Reanudar», o «No te podemos avisar: ya no ves esas solicitudes». **«Reanudar» va en el ⋮,** como «Reactivar» en toda la app (261). `NT2-Demora` lo dibuja a la vista: antes de programarlo se le pregunta a Ezequiel cuál va.
- **Probar sin enviar** toma una solicitud real y dice qué pasaría y a cuántos les llegaría, nunca a quiénes ni sus preferencias. No guarda ni avisa.
- Son horas corridas: cuentan la noche y el fin de semana, y se dice. Las hábiles llegan con el calendario de [N8](../n08-secuencias/spec.md).

**El permiso de Automatizaciones nunca alcanza solo.** Todo lo de B pide además `formrecords.read`: las reglas, la agenda, la prueba, el reporte, activar y pausar. Con `automations.read` solo, la hora de un aviso ya diría cuándo entró una solicitud y cuándo la resolvieron. Vale igual para una credencial. El rol se nombra solo con `roles.read`; si no, dice «un rol».

**El módulo** se llama `automations`, arranca apagado y lo prende Plataforma por organización, como hoy Formularios. No espera el cobro. Apagado o vencida su prueba, no sale ningún aviso. Que se apague no le avisa a nadie, y una prueba vence sola: por eso el primer turno que llega con el módulo apagado pausa las reglas y cancela sus esperas. Lo que haya quedado se pausa al prenderlo de nuevo, con un mensaje. Nada atrasado sale, y cada regla se reanuda a mano (NOT-054). Los recordatorios siguen siempre.

### Los topes

Los fija Plataforma en Configuración, al lado del plazo del historial que dejó [N1](../n01-bandeja/spec.md#datos).

| Qué | De quién | Empieza en | Se puede |
|---|---|---|---|
| Recordatorios pendientes por persona | núcleo: `PlatformSettings` | 100 | 10 a 500 |
| Meses para adelante | núcleo | 12 | 1 a 12 |
| Reglas propias por persona | Automatizaciones: su aporte de límites y su sección en esa página, como WhatsApp | 20 | 1 a 100 |
| Reglas por organización | Automatizaciones | 50 | 1 a 500 |

Al llegar, 409 y «Llegaste a 20. Quitá una para agregar otra.» Bajarlo no borra lo que ya está. Sin el de reglas, una persona haría abrir cientos de esperas por cada solicitud que cargan los demás.

## Pantallas

Todas aprobadas. La lista compacta manda sobre la fila y V3B, sobre lo demás. Las fechas van completas, como en todo el sistema.

| Tablero | Entrega |
|---|---|
| `LC2-V3B-Recordatorios` · `V3B-Recordatorios` | A |
| `V3B-Recordatorio` | A. Es un diálogo |
| `NT2-Demora` · `M-NT2-Demora` | B, la regla para uno mismo: pedirla, cambiarla, quitarla, el tope y cuando dejó de andar. Aprobada el 26/12 |
| `LC3-V3B-Reglas` · `V3B-Reglas` | B |
| `V3B-Regla` | B, la de un rol. Dice «Borrar borrador» y no «Eliminar», que ya no se usa |
| `V3B-Simulacion` · `V3B-Agenda` (`LC2-V3B-Agenda`) | B |
| `NA-Condiciones` · `NA-Impacto` | B, solo el autor que se fue. El impacto, en la segunda vuelta |

A Mis recordatorios se llega con un botón en Avisos. Ahí van los recordatorios y, si el módulo está prendido, «Si algo se demora»: quien no administra no entra al editor de reglas, y así encuentra lo suyo. Reglas y Agenda, en Administración → Automatizaciones.

## Contrato

Todas las listas van por cursor. **A,** en `/api/organization/me/notifications/reminders`:

| Ruta | Entra | Sale |
|---|---|---|
| `GET` | `state?`, `after?` | `id`, `subject` (tipo, identificador, número y formulario), `dueAtUtc`, `zone`, `state`, `text` y `version` |
| `POST` con `Idempotency-Key` · `PUT /{id}` con `version` | `subject`, `localDate`, `time` y `zone` | lo mismo, y `shifted` si la hora no existía |
| `DELETE /{id}` con `version` | — | 204 |

Sin permiso propio. Sus topes, en `GET` y `PUT /api/platform/settings`, como el plazo de N1.

**B,** en `/api/organization/automations`, con el módulo prendido:

| Ruta | Permiso | Sale |
|---|---|---|
| `GET rules` y `rules/{id}` | `automations.read` y `formrecords.read` | nombre, formulario, demora, rol (vacío sin `roles.read`), estado, si tiene borrador y `version` |
| `GET schedule` | ídem | regla, solicitud con su número y `dueAtUtc` |
| `POST rules`, `PUT rules/{id}` | `automations.manage`, `formrecords.read` y `roles.read` | la regla |
| `POST rules/preview` | ídem | la solicitud, si avisaría, cuándo y a cuántos |
| `DELETE rules/{id}` (solo borrador); `POST rules/{id}/activate`, `/pause` y `/resume`, con `version` y motivo | `automations.manage` y `formrecords.read` | la regla |
| `GET me/delay-alerts/forms`, con `search?` | ver esas solicitudes | formulario y cuántas ve esperando |
| `GET`, `POST`, `PUT` y `DELETE me/delay-alerts`, y `POST me/delay-alerts/{id}/resume` | ídem | formulario, demora, estado, desde cuándo vale, desde cuándo está en pausa y `version` |
| `GET` y `PUT /api/platform/automations/settings`, con `version` y motivo. No pide el módulo prendido | `platform.settings.manage`, como los de Formularios | sus dos topes |

**Errores:** `Notifications.Reminder.Past` (422), `Notifications.Reminder.SubjectNotFound` (404), `Notifications.Reminder.LimitReached` y `Notifications.Rule.LimitReached` (409), `Notifications.Rule.Duplicate` (409), `Notifications.Rule.FormNotFound` (404: no existe o no la ve), `Notifications.Rule.InvalidRole` (422) y `General.ConcurrencyConflict` (409).

**Entre módulos.** Formularios no conoce Automatizaciones. Al abrir y al cerrar una aprobación avisa a `IWaitingEpisodeObserver`, del núcleo. Automatizaciones pregunta por `IWaitingEpisodeSource` si sigue abierta, quién ve ese formulario y qué formularios ve una persona. Sin alguno de los dos módulos, el otro sigue andando. Los puertos van en `Interfaces/Integrations/Notifications/`.

## Datos

Todas operativas menos la última, con `ITenantOwned`, filtro, RLS, su fila en el inventario y su cruce en `StorageCrossings.txt`. Las que crecen llevan `IGrowsWithoutBound`.

| Tabla | Qué guarda | Claves |
|---|---|---|
| `NoticeReminders` (A) | período, asunto y sus etiquetas, fecha local, hora, zona, `DueAtUtc`, revisión y estado | por período y fecha |
| `NoticeEntries` (A, de N1) | suma `Outcome` y `OutcomeAtUtc`: en qué estaba el caso cuando avisó, y desde cuándo | — |
| `AutomationDelayAlerts` y `AutomationDelayAlertWaits` (B, propias) | período, formulario, demora y estado; y cada solicitud que espera, con su `DueAtUtc` | una por período, formulario y demora; una espera por solicitud |
| `AutomationRules` y `AutomationRuleRevisions` (B, de la organización) | nombre, revisión activa y en borrador, y estado; formulario, demora y rol de cada revisión, que no se edita | una activa por misma condición y destino |
| `AutomationWaits` (B, de la organización) | regla y revisión, solicitud, `DueAtUtc` y estado | una por regla y solicitud |
| `AutomationNoticeReasons` (B, propia) | qué regla o alerta aportó cada motivo de un aviso | aviso y regla |
| `AutomationPlatformSettings` (B) | los dos topes de Automatizaciones. **Central,** de Plataforma | una fila |

**Quién despierta.** Un turno por organización para cada dueño, como ya hacen Formularios y WhatsApp ([0080](../../../../decisions/0080-turno-por-organizacion-en-las-colas.md)): `notifications.run-due` para los recordatorios y `automations.run-due` para las demoras. Se agenda para lo más próximo, hace lo vencido de a tandas y se vuelve a agendar. Si alguien pide algo antes, el nuevo reemplaza al agendado. Va por la cola común, `work`: no espera a ningún proveedor.

- **Lo pendiente está en la tabla,** y no un mensaje por recordatorio: serían miles esperando meses en la cola. Cada fila que espera lleva además `Attempts` y `NextAttemptAtUtc`, aparte de su `DueAtUtc`: una que falla se reintenta sola y no frena a las demás.
- **Nunca se agenda a más de un día.** Si lo próximo está más lejos, el turno llega, no encuentra nada y se agenda otra vez. Así no importa cuánta demora admite RabbitMQ. No busca pendientes: existe solo donde hay algo con fecha.
- **Si se pierde la cola, se repone al arrancar,** nunca por reloj. Una función `SECURITY DEFINER` dice en qué organizaciones hay algo, y se agenda un turno en cada una. Hoy `hold_turn` no lo dejaría: la marca del turno perdido sigue viva en PostgreSQL. Suma una operación que la toma igual. El turno de más termina sin hacer nada y dura un día como mucho. Lo de un módulo, solo donde está prendido.
- **La lista de mensajes** de `messaging.route_message` y `messaging.hold_turn` es cerrada: cada entrega suma el suyo en una migración que parte de la última. La operación de reponer la suma la primera que entre.

**Datos personales.** Al terminar la membresía se borran los recordatorios, las reglas propias, **sus esperas** y los motivos de ese período. Una prueba busca el período terminado en todas las tablas y exige cero. Las reglas de la organización quedan, sin nombre de autor si borra su cuenta. Nada propio es auditable.

**Limpieza.** Lo cumplido, cancelado o cortado se borra con el plazo del historial: los recordatorios, en `notifications.read-cleanup`; lo de Automatizaciones, en `automations.cleanup`. Mientras está, contesta «¿por qué no me avisaste?».

**Dos versiones.** Un mensaje nuevo se consume un despliegue antes de emitirse. La copia vieja no abre esperas: una solicitud que entró por ahí durante el despliegue no avisa.

**Volumen.** Una espera por solicitud y regla del mismo formulario.

## Pasos

Están en el [plan](plan.md#back).

## Acciones del asistente

La [matriz completa](../../spec-parte-canales.md#matriz-por-operación) está en Canales. Toda tarjeta que crea un aviso dice **dónde va a llegar**, en su `Effect`: «Te va a aparecer en la campana de la app. Por WhatsApp todavía no te podemos avisar». Lo propio va con el requisito `Self` de la base. Las lecturas de recordatorios y de reglas devuelven `id` y `version`: sin eso no se puede cambiar ninguno por el chat. Si hay varios formularios, van como `Choices`, para tocar.

| Clave | Confirma con | MCP externo |
|---|---|---|
| `my_reminders@1`, `my_delay_alerts@1` | es una lectura. La segunda dice desde cuándo vale cada una y si dejó de andar: así se contesta «¿por qué no me avisaste de la 91?» | no: es de la persona |
| `reminders.create@1`, `reminders.edit@1`, `delayalerts.create@1`, `delayalerts.edit@1`, `delayalerts.resume@1`, `notices.save@1` | botón: es propio y se deshace. Cada una deja su recibo (`BindReceipt`) | no |
| `reminders.cancel@1`, `delayalerts.remove@1` | pantalla: quita algo | no |
| `org_automation_rules@1`, `org_automation_schedule@1`, `org_automation_preview@1` y el reporte `automation_waits@1` | es una lectura, solo de lo de la organización, con los mismos permisos que su pantalla | sí |
| `automations.rules.create@1`, `automations.rules.edit@1` | botón, con su recibo. Queda en borrador, sin avisar a nadie, y la descripción lo dice | sí, el borrador |
| `automations.rules.remove@1`, activar, pausar y reanudar | pantalla: avisa a muchos o quita | no: lo decide una persona |

## Aceptación de contrato

### AV-02A · Un recordatorio, un aviso

**Cambio.** Modificado

**Prueba.** Crear para el lunes a las 9, pasarlo al martes y volver al lunes. Repetir con dos copias, perdiendo el permiso antes de la hora, con la solicitud ya decidida, vista por quien la cargó y por quien solo aprueba, y con una ajena. Crear uno a 30 días, borrar la cola de RabbitMQ sin tocar la base y reiniciar.

**Resultado exigido.** Una sola novedad, el lunes, con el estado de ese momento. A quien solo aprueba le dice que ya no espera su decisión, sin el resultado. Sin permiso, ninguna. La ajena da 404 y no agenda nada. El de 30 días llega una vez y a su hora.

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

**Prueba.** Decirlo en el Asistente, por WhatsApp y con una credencial MCP. Repetirlo aprobando dos formularios, sin nada esperando, sin el permiso, con el módulo apagado, con un formulario que aprueba otro rol, sobre una sola solicitud, y tocando el botón dos veces. Después, «cambialo a 3 horas». Vaciar la cola y esperar otra.

**Resultado exigido.** En los dos primeros, una regla propia andando, y se dice que llega a la campana. Con dos formularios, pregunta cuál. Sin nada esperando, también se puede, y sigue andando al vaciar la cola. El ajeno se contesta como si no existiera. Con la credencial, la personal no existe y la de rol queda en borrador. Sin permiso o sin módulo lo dice y ofrece recordarle una solicitud. Dos toques, una regla.

### AV-02E · Sin módulo no se rompe nada

**Cambio.** Agregado

**Prueba.** Apagar Automatizaciones con reglas y esperas vivas. Repetir dejando vencer la prueba con una espera que cumple esa noche, y extenderla dos días después. Al final, sacarlo del código con la base vacía.

**Resultado exigido.** Los recordatorios, el historial y Formularios siguen. Las rutas del módulo dan 404. Al volver no llega nada atrasado, y cada regla está en pausa, con la fecha en que se apagó, y se puede reanudar.

### AV-02F · Automatizaciones no abre Formularios

**Cambio.** Agregado

**Prueba.** Con una persona y con una credencial que tienen solo `automations.read`, pedir las reglas, la agenda, el reporte y la prueba. Con `automations.manage` solo, activar y pausar. Con los permisos de Formularios y sin `roles.read`, mirar una regla y crear otra.

**Resultado exigido.** 403 en todo, y por MCP ninguna de esas herramientas figura. En la última, se ve la regla con «un rol» y no se puede elegir ninguno.

## Cómo se cierra

«Recordame» y «avisame si se demora» se piden desde la pantalla, el Asistente y WhatsApp, y llegan una sola vez a la campana. La demora se corta si alguien decide antes; el recordatorio llega igual y dice lo que esa persona puede saber. Una regla para un rol nace en borrador y la activa una persona. Sin el módulo, los recordatorios siguen. El recorrido está en el [plan](plan.md#verificación).

## Qué verificar al arrancar

| Qué | Qué asume esta spec |
|---|---|
| Acciones propias en Empresa | la base común de IA ya sumó `AssistantActionRequirement.Self` (E1a) y el botón (E3). Hoy una acción de Empresa sin permiso no pasa `AssistantActionDeclarationTests`. Sin eso, A sale con su lectura y su pantalla |
| Las dos funciones de la cola | la última migración que las reescribió. La nueva parte de esa: si no, borra lo que sumó otro |
| Una organización suspendida | su turno llega, no avisa y se vuelve a agendar. No lo traba |
| `PlatformSettings` | nadie más la tiene abierta |
| Módulos | cómo se declara un módulo para poder venderlo |

## Decisiones tomadas

- `automations.rules.*` y no `rules.*`: Formularios ya habla de reglas.
- Un turno por dueño y no uno para todos: el núcleo no puede nombrar las filas de un módulo, y una copia vieja no puede tomar un turno que no conoce entero.
- Las reglas propias son más simples que las de un rol: sin borrador, revisiones ni activación.

## Fuera de esta etapa

Correo ([N3](../n03-correo/spec.md)), avisar por WhatsApp ([N7](../n07-whatsapp/spec.md)), horas hábiles, varios pasos, varios destinos y reglas por empresa ([N8](../n08-secuencias/spec.md)). Recordatorios que se repiten o con texto libre.
