# E10 · Job 18 · Avisos de presupuesto del Asistente

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Falta decidir dónde ve una persona los avisos trabados. Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs).

**Retirado el 25/12/2026.** El barrido de `assistant.budget-alerts` cada diez minutos salió del calendario. Siguen igual el cálculo al cerrar el consumo, los avisos del 80 % y del 100 % y el envío inmediato por Outbox. El aviso que nace sin quién lo reciba espera por RabbitMQ, en la familia `work`: [cómo funciona](../../../features/asistente-configuracion.md#cupos-topes-y-uso). El [Centro de avisos](../../notificaciones/etapas/n08-secuencias/spec-parte-armador-y-origenes.md#orígenes-y-hechos) comparte el historial y los resultados de entrega.

## Quién despierta lo que retomaba el barrido

| Por qué estaba pendiente | Qué lo despierta ahora |
|---|---|
| Nadie podía recibirlo | Un correo verificado, una cuenta, una membresía o una organización que vuelve a estar activa (también la que gestiona el correo), un rol nuevo o el correo de soporte. La señal va en la transacción de ese cambio y no consulta si hay avisos. |
| El Asistente estaba apagado o vencido | Plataforma lo prende. |
| Se guardó a la vez que el cambio | La señal que el aviso deja sobre sí mismo al crearse. |
| Falló al mandarse | Los reintentos de su mensaje, de 30 segundos a una hora, durante un día. |
| Venía de antes, se perdió la cola o lo dejó la versión anterior | El arranque de una copia y una segunda vuelta una hora después. |
| Cerró el mes | Vence en la próxima mirada, sin mandarse. |

**Lo prueban** `AssistantBudgetSignalTests`, `AssistantBudgetRaceTests`, `AssistantBudgetRecoveryTests` y `AssistantBudgetSupportEmailTests`, con RabbitMQ real y sin ningún trabajo por reloj.

**Volver atrás.** La versión anterior recorre la misma tabla y retoma sola lo pendiente. Revertí la migración `AssistantBudgetRecheckRoute` recién cuando no quede ninguna copia nueva: sin esa ruta, un cambio que deja la señal no se guarda.

## Pendiente

- **Revisión visible.** Un aviso que agota un día de reintentos queda en `failed.work`, con su efecto en `failed` y su registro. El correo incierto o agotado queda en el Outbox, con su resultado por destinatario en `AssistantBudgetDeliveries`. No está decidido en qué pantalla los ve una persona. Al definirla, no repetir la tanda ni reenviar los aceptados. Los reintentos siguen siendo del Outbox, por mensaje: no agregar contadores propios ([trabajos de fondo](../../../rules/trabajos-de-fondo.md)).
- **En destino.** Repetir con la imagen final y dos revisiones activas lo que ya se probó en local, dentro de [I1–I2](../10-mensajeria/plan.md#escala-revisión-y-verificación).
