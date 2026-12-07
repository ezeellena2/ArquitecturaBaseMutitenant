# Trabajos de fondo: Wolverine y Hangfire

**Regla:** lo que dispara un hecho se encola como `IQueuedMessage` en Wolverine dentro de la misma unidad de trabajo que guarda el cambio, y lo que corre por reloj es un trabajo recurrente `IScheduledJob` de Hangfire que corre una vez entre copias sin superponerse ([ADR 0076](../decisions/0076-mensajeria-y-trabajos-programados.md)). No se cruzan y no nace ningún `PeriodicWorker` nuevo.

## Cómo se hace
- **Encolar en la transacción (0076 §3):** un servicio llama `IMessageQueue.SendAsync(mensaje, ct)` (o con `delay`) solo dentro de `IUnitOfWork.ExecuteInTransactionAsync`. El sobre se persiste en `messaging` con el commit de `UnitOfWork` (o desaparece con el rollback) y `IAfterCommit` lo despacha después con un token propio; si la copia cae antes, el agente de durabilidad lo recupera pasado `OutboxStaleTime`. Desde una organización solo se encola para ella o para Plataforma; Plataforma encola para una organización dentro de `ITenantScope.Enter`.
- **Mensaje y declaración (0076 §4):** el mensaje implementa `IQueuedMessage` (`Guid? TenantId`, nulo en Plataforma) y lleva **solo** `Guid`, `Guid?`, enums, números, `bool`, `DateTime` UTC e `IReadOnlyList<Guid>`. Se declara en un `IQueuedMessageContributor` con `QueuedMessageDefinition.For<T>(identidad, esperas, requiresKeyRing)` e identidad estable `<área>.<qué>` en minúsculas con guiones, que nunca se reusa ([0060](../decisions/0060-dos-versiones-conviven.md)).
- **Consumidor y ejecutor (0076 §4):** el consumidor es un `I<X>Service` de Application que implementa `IQueuedMessageConsumer<T>` (`ConsumeAsync` y `GiveUpAsync` optativo), con su `OperationLog` y su `IUnitOfWork`. Wolverine solo ve el adaptador genérico de Infrastructure sobre la cola `work` con `LISTEN/NOTIFY`. El ejecutor abre un scope propio, entra con `ITenantScope.Enter(TenantId)` antes de abrir conexión, posterga sin gastar intento si falta `IKeyRingReadiness`, no reintenta un `Result` fallido, registra fallas con `ExceptionLog` y relanza una excepción saneada sin el texto original. La cola de muertos vence a los 14 días (`Queues:DeadLetterRetentionDays`).
- **Entrega «al menos una vez» (0076 §4, [idempotencia](idempotencia.md)):** el mismo mensaje puede volver a llegar (una excepción se reintenta, y una copia que se cae entre el commit del consumidor y la marca del sobre lo deja al barrido de huérfanos). `ConsumeAsync` comprueba en su unidad de trabajo, con el lock de lo que toca, si ya lo hizo, y un efecto con un proveedor cuyo resultado no se sabe (un plazo vencido después de mandar) no se relanza: queda como «no se sabe si salió» ([0066](../decisions/0066-lo-que-no-se-sabe-si-salio.md)) y devuelve un `Result` fallido, que no se reintenta. Un trabajo recurrente también puede repetirse en la vez siguiente después de una falla.
- **Trabajo recurrente (0076 §5):** implementa `IScheduledJob` en Infrastructure (`Id` `<área>.<qué>` y `Cron` en UTC) y se registra con `AddScheduledJob<T>()`; si recorre organizaciones usa `TenantJobRunner`. Hangfire persiste siempre `ScheduledJobDispatcher.RunAsync(id, ct)` con `[AutomaticRetry(Attempts = 0)]` y `[SkipWhenRunning]`: un advisory lock de sesión de PostgreSQL por id, tomado sin esperar en una conexión propia sin pool (`ScheduledJobLocks`), que dura lo que dure la corrida y se suelta solo si la copia se cae; nunca el lock distribuido de Hangfire, que vence a los 10 minutos y ocupa su pool. Hangfire corre con `UseSlidingInvisibilityTimeout`, para que una corrida de más de 30 minutos no vuelva a la cola. Un id desconocido en una copia vieja se saltea sin fallar y al arrancar se sincroniza el catálogo.
- **Esquemas y paquetes (0076 §2, §6 y §9):** `messaging` y `hangfire` son de `mt_owner` con `GRANT` DML explícitos a `mt_app`, fuera del modelo de EF y de `Schemas.All`, con pools separados. Los paquetes viven solo en Infrastructure y Api.
- **Tablero operativo (0076 §7):** `/ops/hangfire` es de solo lectura, responde únicamente en el host exacto de `IPublicOrigin` con sesión vigente de Plataforma, `platform.audit.read` leído en vivo y `Origin` exacto más antifalsificación en `POST`, sin abrir la CSP ni mostrar cadenas de conexión.

## Prohibido
- Un `PeriodicWorker` o `BackgroundService` nuevo (lista cerrada de 23 hasta KAN-398), o columnas propias de turno, lease o reintento.
- Un texto, nombre, correo o teléfono en un `IQueuedMessage`, o guardar mensajes crudos de excepciones de proveedores en `messaging` o `hangfire`.
- `BackgroundJob.Enqueue`, `[DisableConcurrentExecution]`, trabajos con argumentos propios, `PrepareSchemaIfNecessary = true` o las APIs estáticas de Hangfire (`RecurringJob`, `BackgroundJob`, `JobStorage.Current`, `GlobalJobFilters`).
- `SaveChangesAndFlushMessagesAsync`, `[Transactional]`, `AutoApplyTransactions`, `AddDbContextWithWolverineIntegration`, el descubrimiento por convención, el `TenantId` del sobre de Wolverine o `AutoCreate` distinto de `None`.
- Encolar fuera de `ExecuteInTransactionAsync`, o tocar desde esta base `OutboxMessage` (correo y WhatsApp, [0066](../decisions/0066-lo-que-no-se-sabe-si-salio.md)) o el SSE del Asistente.

## Copiá de
- `Application/Interfaces/Integrations/Messaging/IMessageQueue.cs` y `Application/Models/Messaging/QueuedMessageDefinition.cs` (E17).
- `Infrastructure/Persistence/DatabaseConnections.cs` (E17), `Infrastructure/BackgroundJobs/TenantJobRunner.cs` (E5) y `Infrastructure/Persistence/Migrations/20261207185900_MessagingSchema.cs` (E17).
- `Infrastructure/Queues/QueuesRegistration.cs`, `Infrastructure/Queues/WolverineMessageQueue.cs`, `Infrastructure/Queues/QueuedMessageConsumerAdapter.cs`, `Infrastructure/Queues/QueuedMessageRunner.cs` y `Infrastructure/Queues/QueuedMessageMissingHandler.cs` (E17).
- `Infrastructure/Scheduling/HangfireSchemaInstaller.cs`, `Infrastructure/Scheduling/SchedulingRegistration.cs`, `Infrastructure/Scheduling/ScheduledJobDispatcher.cs`, `Infrastructure/Scheduling/SkipWhenRunningAttribute.cs`, `Infrastructure/Scheduling/ScheduledJobLocks.cs` y `Infrastructure/Scheduling/ScheduledJobRegistration.cs` (E17).
- `Api/Authentication/OpsDashboardGate.cs` y `Api/Hosting/OpsDashboardExtensions.cs` (E17).

## Lo verifica
- `PeriodicWorkerArchitectureTests` (E0), `ApplicationPackagesTests` (E0), `TransactionBoundaryTests` (E0), `UnitOfWorkTests` (E2)
- `QueuedMessageContractTests` (E17, KAN-436), `SpaHostingTests` (E0), `ConnectionBudgetTests` (E17, KAN-436)
- `BackgroundSchemaGrantsTests` (E17, KAN-436), `RuntimeRoleTests` (E0), `ScheduledJobClusterTests` (E17, KAN-436)
- `OpsDashboardTests` (E17, KAN-437), `MessagingSchemaDriftTests` (E17, KAN-439), `MessagingCodegenTests` (E17, KAN-439), `MetricTagsTests` (E9), `MessageQueueOutboxTests` (E17, KAN-439)
- `QueuedMessageRunnerTests` (E17, KAN-439), `QueuedMessageShapeTests` (E17, KAN-439), `MessagingSchemaMigrationTests` (E17, KAN-439)

## Detalle
[ADR 0076](../decisions/0076-mensajeria-y-trabajos-programados.md) · [concurrencia](concurrencia.md) · [guardado](guardado.md) · [multitenancy](multitenancy.md)
