# E10 · Job 2 · Bajas y retenciones por RabbitMQ

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs). La forma de trabajo, el contrato JP2, el front y las pruebas comunes están en el plan.

**Migración aprobada, pendiente.** Sustituir ambas consultas horarias de `identity.account-deletion` (`ClaimNextAsync` y `ListExpiredRetentionsAsync`) por eventos diferidos. Mantener el job protegido hasta demostrar equivalencia.

**Producto aprobado.** Configurar desde Plataforma la gracia de 7 a 90 días (30 iniciales) y hasta cinco recordatorios para bajas nuevas. Aplicar el [contrato de avisos, canales, simulador y pruebas](../../despliegue/10-contrato/plan.md#bajas-de-cuenta-y-simulador). Conservar fechas y avisos ya acordados y retenciones de cada módulo. Tras cancelar, una nueva solicitud toma la política vigente.

**JP2 · Contratos internos.** Registrar consumidores y rutas por destino según [ADR 0083](../../../decisions/0083-transporte-rabbitmq.md). Al aceptar, programar cierre y recordatorios por separado con `IMessageQueue.SendAsync` en la misma transacción. Una reversión descarta todo. Al confirmar, `DispatchMessageQueue` deja el contenido en PostgreSQL y `DispatchWire` publica referencias con `x-opt-delivery-time` en colas quorum compartidas de [RabbitMQ 4.4](https://www.rabbitmq.com/docs/quorum-queues#delayed-messages). Entrega por suscripción desde la fecha UTC, sin sondeo.

**Avisos.** Reutilizar `AccountDeletionNotifier` y `AccountNoticeIssuer`. Al entregar, revalidar solicitud, revisión, fecha, estado, canal y destinatario. Descartar recordatorios de bajas canceladas, sustituidas, vencidas o completadas. Deduplicar por solicitud, aviso y destino. Independizar el cierre de la entrega. Coordinar con el [Centro de avisos](../../notificaciones/plan-maestro.md) sin depender de etapas posteriores.

| Origen | Qué programar | Qué validar al recibir |
|---|---|---|
| `AccountDeletionScheduler`, común a la persona y a Plataforma | Guardar una identidad única por solicitud y encolar la baja global para `DeletionScheduledForUtc`. Conservar autorización, bloqueos, gracia, revocaciones y avisos vigentes. La cancelación invalida esa identidad y una nueva solicitud recibe otra. | Reclamar bajo bloqueo solo esa cuenta y solicitud. Verificar identidad, fecha vigente ya alcanzada y estado `PendingDeletion` o `Suspended` con baja programada. Descartar entregas canceladas, sustituidas o ya completadas, incluso si coincide la fecha. Diferir de nuevo una entrega anticipada vigente. |
| `EngagementDeletionParticipant`, al crear cada fila de `ConsumerDataRetentions` | Encolar por ID de retención y organización personal para su propio `RetainUntilUtc`. Respetar la fecha persistida aunque cambie la política o ya se haya cerrado la cuenta. | En el alcance personal, bloquear y verificar ID, organización, vencimiento y `CopyReplacedAtUtc` nulo. Mantener en una transacción el reemplazo de la copia y su marca. Ante una entrega anticipada conservar el vencimiento. |

**Continuidad.** Mantener en `AccountDeletionProcessingService` el reclamo, el plan de las organizaciones con algo de la cuenta, una transacción por organización con `ITenantScope` que renueva la reserva y el cierre global separado tras completar todas. Revalidar solicitud, vencimiento y reserva en cada paso. Registrar el avance por solicitud y organización junto con sus efectos. Ante un corte, retomar lo pendiente sin repetir limpieza, retenciones, avisos ni cierre. Si hay contención o una reserva vigente, asegurar la reentrega antes de confirmar el mensaje. Al vencer la reserva, permitir un nuevo reclamo y rechazar al titular anterior. Acotar reintentos y dejar los agotados en revisión.

**Pérdida del broker con fechas lejanas.** El publicador entrega a RabbitMQ en el momento eventos con fecha de hasta 90 días y marca `published_at`. Si se pierde la cola, hoy solo los repone el procedimiento manual de [colas](../../../despliegue/base-de-datos.md). Antes del corte, aplicar la [recuperación tras pérdida del broker](../10-mensajeria/plan.md#contrato-técnico-v1) a bajas y retenciones: inventario por contrato de los efectos no terminados, reposición sin adelantar fechas y sin ejecución por calendario.

**Retenciones en disputa.** `ConsumerDataRetentionRepository` usa `SKIP LOCKED` y el servicio devuelve éxito si no obtuvo fila. Con el barrido horario, la pasada siguiente la toma. Una entrega por evento tiene que distinguir una fila ocupada de una ya procesada: si la transacción que tiene el bloqueo revierte, otra entrega completa el reemplazo sin depender del barrido.

**Corte y reversión (B6).** Habilitar primero lectores compatibles y comprobar rutas. Migrar por lotes reanudables las solicitudes y retenciones abiertas, futuras y vencidas, respetando reservas y deduplicando por identidad. Conciliar las altas de copias antiguas antes del corte. Probar el relevo con un único responsable por efecto. Para revertir, pausar consumidores, conciliar entregas en curso y restablecer el barrido compatible desde el estado persistido. Conservar contratos y pendientes para reanudar.

**Aceptación (JP6, B6 e I1).** Ampliar `AccountDeletionProcessingTests`, `PlatformAccountDeletionTests` y `AccountDeletionSharedTests`.

- Con dos réplicas, probar ambos orígenes, cancelación y nueva solicitud, duplicados, caída entre organizaciones y antes del cierre, reserva vencida y retenciones con distintas fechas y bloqueos concurrentes.
- Probar entrega diferida con 30 días, plazos configurados menores y mayores, cambio de configuración entre solicitudes y distintos vencimientos de retención. Simular reinicio, desconexión antes de confirmar y pérdida del broker con entregas confirmadas. Inventariar y conciliar por contrato antes de reponer solo faltantes, sin adelantar fechas.
- Comparar efectos y pendientes con el job horario y medir en reposo con el job deshabilitado en la prueba. Exigir cero consultas periódicas para descubrir bajas o retenciones. Solo entonces retirar el cron y actualizar el catálogo.
