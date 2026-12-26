# E10 · Job 2 · Bajas y retenciones por RabbitMQ

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · La migración a RabbitMQ está hecha desde el 26/12/2026 y el trabajo salió del calendario. Queda lo que se elige desde Plataforma, parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs). La forma de trabajo, el contrato JP2, el front y las pruebas comunes están en el plan.

## Cómo funciona

Cada baja y cada copia retenida dejan un [aviso con fecha](../../../architecture/trabajos-de-fondo.md#avisos-con-fecha) en la misma transacción. Nadie recorre las cuentas por reloj.

| Origen | Qué deja | Qué pasa cuando llega |
|---|---|---|
| `AccountDeletionScheduler`, común a la persona y a Plataforma | `ProcessAccountDeletion` para `DeletionScheduledForUtc` | Se relee la cuenta. Si la baja venció y sigue pedida, `AccountDeletionRunner` la reclama y la cumple por pasos, como antes. |
| `EngagementDeletionParticipant`, al retener copias compartidas | Uno por fecha de retención y espacio personal, sean cuantas sean las copias | Se reemplazan las vencidas de ese espacio, de a 100, cada una en su transacción. |

- **Una baja empezada no se cancela,** aunque el reloj de la copia que atiende atrase y todavía no haya llegado a la fecha: otra copia ya la tomó y pudo limpiar una organización (`AccountDeletionLoginTests`).
- **Cancelar no toca el aviso.** Al llegar no encuentra nada que hacer. El de una baja cancelada tampoco adelanta otra que se pida después: manda la fecha que está en la cuenta. Por eso no hace falta una identidad por solicitud.
- **La reserva y su aviso van juntos.** Tomar una cuenta la reserva por 15 minutos y deja un aviso para cuando venza. Los dos se corren mientras avanza. Si la copia se corta, ese aviso la retoma. Uno repetido la encuentra tomada y termina sin dejar otro.
- **Si algo falla,** se registra y vuelve a la hora, sin límite de veces: algunas fallas se destraban con lo que haga una persona, como sumar otro Dueño. Hay un solo intento por hora, por más avisos que lleguen. La fecha del próximo queda en la reserva de la cuenta o, para las copias retenidas que fallaron, en `RetryAtUtc`, con un aviso para todas.
- **Cada aviso tiene cinco minutos.** El que se corta por tiempo queda en el registro. Lo que ya limpió queda hecho, y otro intento repasa esas organizaciones, donde no queda nada, y sigue. Una sola organización que no entrara volvería a empezar cada vez, así que lo que una persona junta de a miles se cambia de una sola vez. Medido en una máquina de GitHub el 26/12/2026 (`CleanupCapacityTests`), todo en una organización: 36.500 consultas habladas al Asistente, cada una con su grabación, y 1.500 conversaciones con un archivo en 10 segundos, 20.000 respuestas de formularios en 7 y 20.000 mensajes vinculados de WhatsApp en 2. En una máquina más lenta tardó hasta el doble.
- **Agotar los intentos no la abandona.** Si en un día no se pudo ni tomar la cuenta, queda otro aviso.
- **Lo que pidió la versión anterior y lo que se pierda con la cola** se vuelve a dejar al arrancar, una hora después y al volver RabbitMQ. Volver atrás no necesita conciliar: el estado está en la cuenta, y la versión anterior lo recorre por reloj.

Lo prueban `AccountDeletionNoticeTests` con RabbitMQ de verdad, `AccountDeletionProcessingTests`, `AccountDeletionSharedTests` y `DispatchOutboxMigrationTests`.

## Pendiente

**Producto aprobado.** Configurar desde Plataforma la gracia de 7 a 90 días (30 iniciales) y hasta cinco recordatorios para bajas nuevas. Aplicar el [contrato de avisos, canales, simulador y pruebas](../../despliegue/10-contrato/plan.md#bajas-de-cuenta-y-simulador). Conservar fechas y avisos ya acordados y retenciones de cada módulo. Tras cancelar, una nueva solicitud toma la política vigente.

**Recordatorios.** Programarlos con el mismo aviso con fecha, separados del cierre. Reutilizar `AccountDeletionNotifier` y `AccountNoticeIssuer`. Al entregar, revalidar solicitud, fecha, estado, canal y destinatario. Descartar los de bajas canceladas, vencidas o completadas. Deduplicar por solicitud, aviso y destino. Coordinar con el [Centro de avisos](../../notificaciones/plan.md) sin depender de etapas posteriores.
