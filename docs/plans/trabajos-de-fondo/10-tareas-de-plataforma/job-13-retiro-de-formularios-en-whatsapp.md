# E10 · Job 13 · Retiro de formularios en WhatsApp

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Falta borrar una función en el próximo despliegue y comprobarlo en destino. Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs).

**Retirado el 25/12/2026.** El barrido de `whatsapp.flow-deprecation` cada 15 minutos salió del calendario. Volvía a preguntar por todos los formularios publicados, aunque siguieran en uso. Ahora cada espera tiene su propia señal: [cómo funciona](../../../features/whatsapp-flows.md#formularios-por-whatsapp). La limpieza de sesiones conserva su calendario ([job 14](job-14-limpieza-de-sesiones-de-formularios-de-whatsapp.md)).

## Quién retoma cada espera

| Por qué estaba pendiente | Qué lo retoma |
|---|---|
| Cambió un formulario: una versión reemplazada, una publicación que falló o se descartó, una baja o un borrado | La señal de ese formulario, en la transacción del cambio. Revisa solo sus versiones. |
| Alguien todavía lo puede contestar | Una señal para el último vencimiento, no una por destinatario. |
| Venció, y una respuesta que llegó a tiempo sigue en la cola | Quien cierra la última de esas respuestas: guardada, rechazada, agotada, sin reconocer o de una cuenta que se borró. Mientras tanto no se agenda nada. |
| Meta lo rechazó o no se sabe si salió | Una señal para la fecha del próximo intento. |
| La copia se cayó con el turno tomado | Una señal para el fin de la reserva. |
| Quedan más de 200 versiones o de 20 retiros, pasó el minuto, o lo tenía tomado otra transacción | Una continuación, solo mientras quede algo identificado. |
| WhatsApp estaba apagado en la organización | Plataforma lo prende. |
| Ya estaba marcado y se perdió la cola, venía de antes o lo dejó la versión anterior | El arranque de una copia y una segunda vuelta una hora después. |
| Un cambio de formulario se perdió con la cola antes de que alguien lo mirara | El [procedimiento de recuperación](../../../despliegue/base-de-datos.md#pérdida-de-las-colas-con-publicaciones-confirmadas), que vuelve a publicar el evento guardado. Al arrancar no se distingue de una versión en uso. |

**Lo prueban** `WhatsAppFlowRetirementSignalTests`, `WhatsAppFlowRetirementRaceTests`, `WhatsAppFlowRetirementRecoveryTests`, `WhatsAppFlowRetirementJourneyTests` y `WhatsAppFlowRetirementMessageTests`, con RabbitMQ real y sin ningún trabajo por reloj. `WhatsAppFlowRetirementLoadTests` se corre a mano: mil personas contestan justo antes del vencimiento, con dos copias y la limpieza de sesiones a la vez.

## Decisiones

- **El que espera una respuesta conserva su fecha vencida.** Si quedara sin fecha, al volver a la versión anterior su barrido no lo encontraría nunca ([ADR 0060](../../../decisions/0060-dos-versiones-conviven.md)).
- **Toda señal de algo vencido lleva la fecha que espera, también si ya pasó.** Quien la deja y quien la toma son copias distintas. Con el reloj apenas atrasado, la segunda no vería nada vencido y la daría por hecha. Así se vuelve a agendar en lugar de perderse. Lo prueba `WhatsAppFlowRetirementClockTests`.
- **Una respuesta de una cuenta borrada despierta el retiro al minuto.** Sin el contacto no se sabe a qué envíos retenía, así que la señal espera lo que otra copia pudo haber visto vencido.
- **Al arrancar reparte la misma copia.** La versión anterior no sabe leer una señal sin organización, así que la única es la de una hora después.
- **`messaging.route_message` sigue sin clave de efecto ni revisión.** Cada señal vuelve a mirar las filas con su bloqueo: una repetida o vieja no hace nada. Las [difusiones](job-12-difusiones-de-whatsapp.md#decisiones) tampoco la necesitaron.

## Un retiro trabado

- **Meta no lo confirma o lo rechaza.** Queda «No se pudo deprecar en WhatsApp», que ya se ve en el detalle del formulario. No frena nada: a una versión retirada no se le puede mandar un envío nuevo.
- **La señal falla durante un día entero.** Queda en `failed.whatsapp`, con su efecto en `failed` y su registro. Todavía no está decidido en qué pantalla lo ve una persona. Lo ya marcado se retoma con la próxima señal de esa organización o al arrancar una copia.

**Los turnos sin confirmar de la versión anterior cuentan para los tres días.** Se cuentan por número de turno, y ella los repetía cada quince minutos: uno con muchos puede pasar a «No se pudo» con el primer intento nuevo. No se corrige, porque todavía no hay producción.

**Volver atrás.** La versión anterior recorre la misma tabla y encuentra lo pendiente, también lo que espera una respuesta. La migración `WhatsAppOpenFlowDeprecationDiscovery` solo suma una función: se puede revertir cuando no quede ninguna copia nueva.

## Pendiente

- **Texto del front.** `forms.json` (es y en, `needsAttentionHelp`) dice «WhatsApp lo rechazó después de cuatro intentos». Ahora también se llega sin un rechazo, después de tres días sin confirmación: hay que cambiarlo.
- **Carga con catálogo y archivos.** La medición de mil respuestas usa envíos con ubicación. No midió catálogo ni archivos, que pedía J13.5.
- **Borrar la función vieja.** `tenant.list_whatsapp_organizations_with_due_flow_deprecations` la lee la versión anterior mientras conviven. Se borra en el despliegue siguiente.
- **En destino.** Comprobar en I1 qué hace Meta con una respuesta mandada antes del vencimiento y procesada después del retiro, y repetir con la imagen final y dos revisiones activas lo que ya se probó en local ([I1–I2](../10-mensajeria/plan.md#escala-revisión-y-verificación)).
