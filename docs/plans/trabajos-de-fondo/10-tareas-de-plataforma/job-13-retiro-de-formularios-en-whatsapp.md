# E10 · Job 13 · Retiro de formularios en WhatsApp

_Fecha de origen · 2026-12-18_

**Estado:** en curso · El retiro avanza por señales de RabbitMQ y el barrido queda de respaldo. Falta el corte. Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs).

`whatsapp.flow-deprecation` recorre cada 15 minutos los Flows que ya no se usan. Desde el 25/12/2026 cada espera tiene su propia señal y ese recorrido no hace falta para avanzar: [cómo funciona](../../../features/whatsapp-flows.md#formularios-por-whatsapp). La limpieza de sesiones conserva su calendario ([job 14](job-14-limpieza-de-sesiones-de-formularios-de-whatsapp.md)).

## Quién retoma cada espera

| Por qué estaba pendiente | Qué lo retoma |
|---|---|
| Cambió un formulario: una versión reemplazada, una publicación que falló o se descartó, una baja o un borrado | La señal de ese formulario, en la transacción del cambio. Revisa solo sus versiones. |
| Alguien todavía lo puede contestar | Una señal para el último vencimiento, no una por destinatario. |
| Venció, y una respuesta que llegó a tiempo sigue en la cola | Quien cierra esa respuesta: guardada, rechazada, agotada, sin reconocer o de una cuenta que se borró. Mientras tanto no se agenda nada. |
| Meta lo rechazó o no se sabe si salió | Una señal para la fecha del próximo intento. |
| La copia se cayó con el turno tomado | Una señal para el fin de la reserva. |
| Quedan más de 200 versiones o de 20 retiros, pasó el minuto, o lo tenía tomado otra transacción | Una continuación, solo mientras quede algo identificado. |
| WhatsApp estaba apagado en la organización | Plataforma lo prende. |
| Venía de antes, se perdió la cola o lo dejó la versión anterior | El arranque de una copia y una segunda vuelta una hora después. |

**Lo prueban** `WhatsAppFlowRetirementSignalTests`, `WhatsAppFlowRetirementRaceTests`, `WhatsAppFlowRetirementRecoveryTests`, `WhatsAppFlowRetirementJourneyTests` y `WhatsAppFlowRetirementMessageTests`, con RabbitMQ real y sin ningún trabajo por reloj.

## Decisiones

- **El que espera una respuesta conserva su fecha vencida.** Si quedara sin fecha, al volver a la versión anterior su barrido no lo encontraría nunca ([ADR 0060](../../../decisions/0060-dos-versiones-conviven.md)).
- **La señal con fecha la lleva adentro.** Si llega antes, porque el reloj de la copia y el de la base no coinciden, se vuelve a agendar en lugar de perderse.
- **Al arrancar reparte la misma copia.** La versión anterior no sabe leer una señal sin organización, así que la única es la de una hora después.
- **`messaging.route_message` sigue sin clave de efecto ni revisión.** Cada señal vuelve a mirar las filas con su bloqueo: una repetida o vieja no hace nada. Las difusiones la siguen necesitando (J12.4).

## Pendiente

- **Corte.** Retirar `WhatsAppFlowDeprecationJob`, su horario, `MarkRetiredAsync` y `ListOrganizationIdsWithDueFlowDeprecationsAsync`, y pasar a señales las pruebas que hoy llaman al trabajo. La función `tenant.list_whatsapp_organizations_with_due_flow_deprecations` la lee la versión anterior: se borra un despliegue después.
- **Carga.** 1.000 envíos y respuestas en el límite, con catálogo, ubicación y archivos y la limpieza de sesiones a la vez: una sola captura por respuesta y ningún retiro prematuro.
- **En destino.** Comprobar en I1 qué hace Meta con una respuesta mandada antes del vencimiento y procesada después del retiro, y repetir con la imagen final y dos revisiones activas lo que ya se probó en local ([I1–I2](../10-mensajeria/plan.md#escala-revisión-y-verificación)).
