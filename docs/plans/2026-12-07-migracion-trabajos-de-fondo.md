# Migración de los trabajos de fondo a Wolverine y Hangfire · plan ejecutable

**Estado:** en curso · código listo el 2026-12-08; falta la verificación. El cierre, con los tests enteros, la revisión y los cambios al contrato, está en la [ADR 0076](../decisions/0076-mensajeria-y-trabajos-programados.md#el-código-listo-de-la-migración-kan-398). Este plan se retira cuando su «Verificación de la etapa» pase al [backlog](../backlog.md). Decisión: la 314 de la [hoja de ruta de formularios](2026-10-12-formularios-dinamicos-hoja-de-ruta.md): va antes de la [E18](2026-11-08-etapa-18-fotos-y-documentos.md), sobre la base de la [ADR 0076](../decisions/0076-mensajeria-y-trabajos-programados.md). En Jira, la épica es KAN-398, con KAN-399 a KAN-404 y sus subtareas KAN-405 a KAN-428 y KAN-440. Manda el código de hoy: donde un ticket dice otra cosa, lo explica «Qué se verificó al arrancar».

| Parte | Tareas | Estado |
| --- | --- | --- |
| Contrato | K0, K1 | Hecha |
| Back | B1–B18 | Hecha |
| Front | — | Sin tareas |

## Forma de trabajo

**Modo rápido** ([etapa en paralelo](../guides/etapa-en-paralelo.md) y [ADR 0071](../decisions/0071-conductor-en-carriles.md)): primero el contrato, después el back por carriles; la revisión, los arreglos, la última revisión y el cierre son del conductor (`etapa.js`, modo `cerrar`), y la verificación va abajo. No hay pantallas.

**La programa Antigravity** en `main` (`.local/antigravity/desarrollo.md`), y Claude la cierra. La clave es `2026-12-07-migracion-trabajos-de-fondo`: cada commit lleva `Tarea: 2026-12-07-migracion-trabajos-de-fondo/<id>`.

**Reglas de cada chat:**
- todo en `main`, sin ramas, worktrees, stash, reset ni push, con commits propios (`git commit -- <rutas>`);
- cada tarea corre su test dirigido y el build; las suites enteras, una vez, en la revisión;
- **dos versiones conviven** ([0060](../decisions/0060-dos-versiones-conviven.md)): durante un despliegue, la copia vieja sigue corriendo su `PeriodicWorker` al lado del trabajo nuevo. Lo que avisa, manda a Meta, manda un correo o llama a la IA conserva el reclamo por fila de hoy, sin tocar su SQL;
- cada tarea saca su worker de la lista cerrada de `PeriodicWorkerArchitectureTests` (o de su parcial del módulo), de `TenantScopeUsageTests` y de `PersonalDataPurgeTests` en el mismo commit que lo borra;
- cada tarea suma sus filas a `BackgroundCatalogTests` y su test a «Lo verifica» de [trabajos de fondo](../rules/trabajos-de-fondo.md);
- **ningún trabajo que corre cada minuto entra a cada organización:** primero hace una sola consulta para todas, que devuelve las organizaciones con algo vencido, y entra solo a esas (B14). Con cientos de organizaciones y nada pendiente, corre una consulta por minuto, no cientos. Los rescates hacen lo mismo: una consulta sobre su tabla;
- el contrato no cambia sin anotarlo en «Cambios al contrato».

Las tareas **(R)** llevan un revisor adversarial por tema de riesgo en la revisión.

**Carriles:** después de K1, B1 y B2, van seis a la vez, cada uno en orden: núcleo (B3, B4, B7), mensajería (B5, B6), Asistente (B8, B9, B10), Formularios (B11, B12), WhatsApp (B13 a B17). B18 va al final, con todo lo demás commiteado. B3, B4, B8, B13, B14 y B17 no esperan a B1.

## Qué se verificó al arrancar

Contra el código del 2026-12-07 (`a9a52acb`):

| Qué | Qué se encontró | Qué cambia |
| --- | --- | --- |
| Los 23 | Núcleo, 10: `DependencyInjection.cs:122-132` y `MessagingRegistration.cs:38-41` (fuera de `Testing`, salvo `IdempotencyCleanupWorker`). Asistente, 4: `AssistantModule.cs:24,32,40,77`. Formularios, 1: `FormsModule.cs:37`. WhatsApp, 8: `WhatsAppInfrastructureModule.cs:30-36,86` | cada uno tiene destino en K1 |
| Reposo | `AssistantTurnWorker` cada 100 ms y `FormPublicationWorker` cada 200 ms; `OutboxDispatcher` hasta 10 s; entrada, recuperación y canal de Plataforma, 30 s; seis por minuto; el resto, por hora o por día. Unas 920 consultas por minuto por copia sin hacer nada (cerca de 3.000 sentencias con `BEGIN`, `set_config` y `COMMIT`), 9 de cada 10 de los dos primeros | la verificación lo mide |
| Reclamo por fila | outbox (`OutboxDispatchStore.ClaimNextAsync`, `SKIP LOCKED` y lease), entrada (`ClaimAsync`), turnos (`AssistantTurnRepository.ReserveReadyAsync`), publicaciones (`FormPublicationWork.Claim`), recuperación (`NotifyAccountsAsync` con `SKIP LOCKED` y `NOT EXISTS`), bajas de cuenta (`ClaimNextAsync`), alertas de presupuesto (advisory lock) | se conservan todos: son la protección entre copias y entre versiones. Ninguna columna de lease o de turno queda sin uso, así que no hay nada que borrar después |
| Reserva por ciclo | `ExclusiveCycle` en `OutboxRetentionWorker`, `WhatsAppMessageRetentionWorker`, `WhatsAppFlowSessionCleanupWorker` y `WhatsAppTemplateSyncWorker`. `IExclusiveSlots` lo usan además `FormPublicationChannelGuard` y `AssistantUploadSlotAttribute` | sale de las tres limpiezas; queda en la sincronización de plantillas un despliegue más; `IExclusiveSlots` se queda |
| Ejecutor | `QueuedMessageRunner` entra con `ITenantScope.Enter(TenantId)`. `ExecutionActorContext.cs:28-29` no deja entrar un actor con una organización ya activa. `WolverineMessageQueue` exige que el `TenantId` del mensaje sea el del alcance y, sin alcance, solo acepta `allowsSystemRouting` | turnos y publicaciones viajan con `TenantId` nulo y entran con su actor; K1 suma `runsAsPlatform` |
| Señales de hoy | el webhook (`WhatsAppWebhookService.cs:47-49`) y `WhatsAppDeliveryObserver.cs:53` avisan a `IWhatsAppInboundSignal`, en memoria y después del commit. El outbox y la recuperación no tienen señal | todo pasa a un mensaje en la misma unidad de trabajo |
| Tests | `ApiFactory` apaga `WhatsApp:ProcessInboundInBackground`, `Assistant:TurnWorkerEnabled` y `Forms:PublicationWorkerEnabled`; `Testing` no registra `OutboxDispatcher`; Wolverine corre en cada fábrica | los consumidores respetan esas banderas, y se suma `Messaging:Outbox:DrainInBackground` |
| Nombres en tests | `PeriodicWorkerArchitectureTests` tiene `Assert.NotEmpty(workers)`; `TenantScopeUsageTests` lista quién llama a `TenantJobRunner`; `PersonalDataPurgeTests` busca cada worker por nombre; 18 archivos piden `WhatsAppInboundProcessor` a `IHostedService`, y los de Formularios llaman `RunIterationAsync` por reflexión | K1 saca el `NotEmpty`; cada tarea apunta sus tests a la pieza nueva |
| Barridos por minuto | `WhatsAppWaitingNoticeWorker`, `WhatsAppBroadcastWorker` y `WhatsAppFlowDeprecationWorker` listan todas las organizaciones con canal (`IWhatsAppChannelReader.ListOrganizationIdsAsync` y `ListOrganizationIdsWithNumbersAsync`) y entran a cada una con `TenantJobRunner` cada minuto, haya o no algo vencido: con 500 organizaciones son 1.500 entradas por minuto, cada una con su `BEGIN`, `set_config`, consulta y `COMMIT` | B14: una consulta para todas y entrar solo donde hay algo vencido |
| Front | nada en `src/` nombra un worker | sin tareas |
| Docs | [trabajos de fondo](../rules/trabajos-de-fondo.md) líneas 3, 15 y 19; [concurrencia](../rules/concurrencia.md) «Varias copias»; [logs](../rules/logs.md) 12 y 26; [multitenancy](../rules/multitenancy.md) 22; [módulos habilitados](../rules/modulos-habilitados.md) 24; [configuración](../operations/configuracion.md) 201; `quitar-whatsapp.md:39`; `quitar-formularios.md:37`; la B2 y la B6 de la [E10](2026-10-16-etapa-10-despliegue.md) | K1, B18 y el cierre |

**Donde los tickets no coinciden con el código:**
- KAN-399 y KAN-404 nombran `HangfireMaintenanceJob<T>`, `IScheduledJobContributor`, `[DisableConcurrentExecution]`, botones con TOTP y un pool de 5; la base dejó `IScheduledJob`, `IQueuedMessageContributor`, `[SkipWhenRunning]`, un tablero de solo lectura y `App = 10`.
- KAN-418 borra `ExclusiveCycle` ya, pero la copia vieja sigue creando plantillas en Meta con su ranura: se borra un despliegue después.
- KAN-426 y KAN-427 piden `mt-assistant` y `mt-forms`; la 0076 §4 dice una sola cola. K1 la enmienda con `assistant` y `forms`.
- KAN-425 (canal en `SharedCache`) pide dos despliegues ([caché](../rules/cache.md), KAN-288) y volver asíncronos `ILoginCodeChannel.IsAvailable` e `IInvitationChannel.IsAvailable`: acá se refresca al leer (B17).
- KAN-415: las alertas ya se encolan al crearse; el worker solo reintenta las que no tenían destinatarios.
- KAN-423 nombra solo el webhook; la señal la da también `WhatsAppDeliveryObserver`.
- KAN-427 pide un disparo al prender Formularios, que haría al núcleo avisarle a un módulo: lo cubre el rescate.
- KAN-428 suma un `MessagingHealthWatchdogJob`: es el vigía que la 0076 dejó abierto, no una migración. Su guarda tiene que permitir también `ScheduledJobCatalogSync`.
- KAN-413 y KAN-414 (1 h con filtro, 30 min) van cada 15 min, sin filtro; KAN-440 cambia cuándo sale algo, y el barrido por minuto se conserva.

## Contrato

No hay rutas HTTP nuevas y `openapi.json` no cambia. El contrato es la lista cerrada de trabajos, mensajes y claves.

### K0 · Lo que se confirma contra los paquetes

Contra Wolverine 6.65.1, Hangfire 1.8.25 y Hangfire.PostgreSql 1.21.1. Lo que difiera va a «Cambios al contrato» antes de programar.
1. Una cola PostgreSQL más con `ListenToPostgresqlQueue(nombre)` y `EnableQueueNotifications()`: si el `LISTEN` es una conexión para todas las colas o una por cola.
2. El tope por cola: `MaximumParallelMessages`, y cuántos sobres trae una copia por vez, para que una copia ocupada no se quede con turnos que otra podría tomar (`MaximumMessagesToReceive` o el modo del oyente). El paralelismo que trae `work` por defecto.
3. Las tablas de una cola nueva según `db-dump`.
4. `SendAsync(mensaje, delay, ct)` deja el sobre en la tabla agendada de la cola del mensaje.
5. Ids con punto y guion en `IRecurringJobManager.AddOrUpdate`, y crons con lista de minutos (`2,17,32,47 * * * *`).
6. Las conexiones de Wolverine con tres colas: si pasan de 3, `Database:Pools:Messaging` sube a 4 (21 por copia) y `ConnectionBudgetTests` cambia con el mismo commit.

### K1 · La lista cerrada

**La base, en `Application/Models/Messaging/QueuedMessageDefinition.cs`:** suma `string Queue` (por defecto `work`) y `bool RunsAsPlatform` (por defecto `false`), en `For<T>(identity, retryDelays, requiresKeyRing, allowsSystemRouting, runsAsPlatform, queue)`.
- **`runsAsPlatform`:** el mensaje lleva `TenantId` nulo y se encola desde cualquier alcance: una organización, Plataforma, un pedido anónimo o una ingesta de sistema. El ejecutor lo corre sin organización. Con `TenantId` no nulo es un error al encolar y al ejecutar. El consumidor no lee datos de una organización sin entrar por `TenantJobRunner` o por el actor de la fila.
- **Colas dedicadas:** Infrastructure suma `AddQueuedMessageListener(nombre, maxParallelMessages)`, que llama el módulo dueño. Una definición con una cola no declarada no arranca.
- `PeriodicWorkerArchitectureTests` pierde `Assert.NotEmpty(workers)`, para que cada tarea saque el suyo.
- `BackgroundCatalogTests` nace vacío, en `Api.IntegrationTests/Hosting/`, con un parcial por módulo: cada fila declarada tiene que estar registrada con ese id y ese cron (o esa identidad, cola y esperas), y al revés.

**Trabajos recurrentes** (`IScheduledJob`, cron en UTC). Los del núcleo, en `Infrastructure/BackgroundJobs/`; los de un módulo, en su carpeta, y cada uno se registra con `AddScheduledJob<T>()` donde hoy está su `AddHostedService`. Las horas y los minutos van escalonados para que dos largos no coincidan:

| Id | Cron | Clase (reemplaza a) |
| --- | --- | --- |
| `identity.account-deletion` | `5 * * * *` | `AccountDeletionJob` (`AccountDeletionWorker`) |
| `identity.retention` | `10 3 * * *` | `IdentityRetentionJob` |
| `identity.account-recovery-notices` | `* * * * *` | `AccountRecoveryNoticeJob`, rescate |
| `invitations.expiry` | `15 * * * *` | `InvitationExpiryJob` |
| `invitations.retention` | `20 3 * * *` | `InvitationRetentionJob` |
| `notifications.read-cleanup` | `25 * * * *` | `NotificationReadCleanupJob` |
| `messaging.outbox-retention` | `30 3 * * *` | `OutboxRetentionJob` |
| `messaging.outbox-rescue` | `* * * * *` | `OutboxRescueJob` (`OutboxDispatcher`) |
| `rate-limit.counter-cleanup` | `35 * * * *` | `RateLimitCounterCleanupJob` |
| `idempotency.cleanup` | `40 * * * *` | `IdempotencyCleanupJob` |
| `assistant.budget-alerts` | `*/10 * * * *` | `AssistantBudgetAlertJob` |
| `assistant.retention` | `2,17,32,47 * * * *` | `AssistantRetentionJob` |
| `assistant.snapshot-retention` | `7,22,37,52 * * * *` | `AssistantSnapshotRetentionJob` |
| `assistant.turn-rescue` | `* * * * *` | `AssistantTurnRescueJob` (`AssistantTurnWorker`) |
| `forms.publication-rescue` | `* * * * *` | `FormPublicationRescueJob` (`FormPublicationWorker`) |
| `whatsapp.message-retention` | `45 3 * * *` | `WhatsAppMessageRetentionJob` |
| `whatsapp.flow-session-cleanup` | `50 * * * *` | `WhatsAppFlowSessionCleanupJob` |
| `whatsapp.template-sync` | `55 * * * *` | `WhatsAppTemplateSyncJob` |
| `whatsapp.waiting-notice` | `* * * * *` | `WhatsAppWaitingNoticeJob` |
| `whatsapp.broadcast` | `* * * * *` | `WhatsAppBroadcastJob` |
| `whatsapp.flow-deprecation` | `* * * * *` | `WhatsAppFlowDeprecationJob` |
| `whatsapp.inbound-rescue` | `* * * * *` | `WhatsAppInboundRescueJob` (`WhatsAppInboundProcessor`) |

`WhatsAppPlatformChannelWorker` no pasa a un trabajo: queda un arranque de un paso, `WhatsAppPlatformChannelBootstrap`, y el refresco al leer (B17).

**Mensajes**, todos con `runsAsPlatform` y el anillo de claves:

| Identidad | Mensaje | Cola | Esperas | Lo encola |
| --- | --- | --- | --- | --- |
| `messaging.drain-outbox` | `DrainOutbox` | `work` | 5 s, 30 s, 2 min | `UnitOfWork`, antes de guardar, si la transacción agregó un `OutboxMessage`; el drenaje, al cortar o para una espera larga; el rescate |
| `whatsapp.drain-inbound` | `DrainWhatsAppInbound` | `work` | 5 s, 30 s, 2 min | el webhook y `WhatsAppDeliveryObserver`, en su unidad de trabajo; el drenaje al cortar; el rescate |
| `identity.notify-account-recovery` | `NotifyAccountRecovery` | `work` | 10 s, 1 min, 5 min | `AccountRecoveryService`, al guardar el pedido |
| `assistant.execute-turn` | `ExecuteAssistantTurn(Guid TurnId)` | `assistant`, con `Assistant:TurnsPerCopy` en paralelo | 10 s, 1 min | `AssistantTurnRequester`, al crear el turno; el rescate |
| `forms.execute-publication` | `ExecuteFormPublication(Guid PublicationId)` | `forms`, de a una | 10 s, 1 min | quien crea la publicación o reprograma su `NextCheckAtUtc` (con la espera hasta esa hora); el rescate |

`DrainOutbox`, `DrainWhatsAppInbound` y `NotifyAccountRecovery` no llevan nada más que `TenantId`. El trabajo largo va en su propia cola para no tapar a `work`: un turno puede tardar minutos, y una publicación espera a Meta.

**Claves**, con [configuración](../operations/configuracion.md) en el mismo commit:
- **Se suman:** `Messaging:Outbox:DrainInBackground` (`true`; `false` en `ApiFactory`) y `Queues:WorkParallelMessages` (4).
- **Siguen,** ahora como «esta copia consume»: `WhatsApp:ProcessInboundInBackground`, `Assistant:TurnWorkerEnabled`, `Forms:PublicationWorkerEnabled` y `WhatsApp:ChannelRefreshSeconds`.
- **Se quitan** (propiedades de las opciones, ausentes de `appsettings.json`): `Messaging:Outbox:PollIntervalSeconds`, `AccountDeletion:IntervalMinutes`, `Idempotency:CleanupIntervalMinutes`, `WhatsApp:InboundPollSeconds`, `Assistant:WorkerInterval`, `RetentionWorkerInterval`, `SnapshotRetentionWorkerInterval` y `BudgetAlertWorkerInterval`, y `Forms:PublicationWorkerInterval`.
- **`Logging:LogLevel`:** las entradas de `OutboxDispatchService`, `AssistantTurnDiscoveryService` y `AccountRecoveryNoticeService` siguen solo si su clase sigue y la llama un trabajo por minuto.

**Conexiones:** `ScheduledJobs:WorkerCount` queda en 2: de los 22 trabajos, 8 son por minuto y en reposo tardan menos de 100 ms; los horarios caen en minutos distintos y los diarios entre las 03:10 y las 03:45 UTC, así que un largo (plantillas, bajas) ocupa un worker y el otro hace los cortos. `App = 10` alcanza: hoy piden conexión hasta 27 lazos a la vez (23 workers y 4 turnos), y mañana a lo sumo 11 (2 trabajos, 4 de `work`, 4 turnos y 1 publicación), solo mientras dura cada sentencia. `Messaging`, según K0.6.

**Fichas** (las enmienda K1):
- [Trabajos de fondo](../rules/trabajos-de-fondo.md): «no queda ningún `PeriodicWorker`»; dos viñetas nuevas, el drenaje por señal (señal sin datos con `runsAsPlatform`, compuerta por copia, corte a los 30 s y rescate por minuto) la cola dedicada para el trabajo largo, y que un trabajo por minuto no entra a cada organización sin una consulta previa para todas; en «Prohibido», la lista de 23 pasa a «un `BackgroundService` o un `IHostedService` fuera de `BackgroundExecutionArchitectureTests`», y el SSE del Asistente sigue afuera.
- [Concurrencia](../rules/concurrencia.md) «Varias copias»: el reclamo por fila protege entre copias y versiones; `IExclusiveSlots` por ciclo queda solo en las plantillas, un despliegue.
- [Logs](../rules/logs.md) 12 y 26, [multitenancy](../rules/multitenancy.md) 22 (`WhatsAppInboundDrain`) y [módulos habilitados](../rules/modulos-habilitados.md) 24: el trabajo y el consumidor en vez del worker.
- [ADR 0076](../decisions/0076-mensajeria-y-trabajos-programados.md): §4, las colas dedicadas y `runsAsPlatform`; §6, la cuenta de arriba; «Lo que deja abierto»: KAN-422 decidido (el outbox y la entrada siguen en sus tablas, con su reclamo por fila, y se drenan por señal).

**Texto para el chat del contrato**

```text
Leé AGENTS.md, este plan, la ADR 0076 y docs/rules/trabajos-de-fondo.md. Primero K0: confirmá cada punto contra el código de los paquetes con la versión fijada y anotá lo que difiera en «Cambios al contrato». Después K1: los dos campos de QueuedMessageDefinition con su validación (sin la lógica de B1), los records de los cinco mensajes, sin consumidor, el Assert.NotEmpty fuera de PeriodicWorkerArchitectureTests, BackgroundCatalogTests vacío con sus parciales, y las enmiendas de fichas y de la ADR 0076. No programes trabajos ni consumidores. Reglas: las de «Forma de trabajo» de este plan.
```

## Back

Cada trabajo nuevo hace lo mismo que el `RunIterationAsync` de su worker, con los mismos servicios: el cambio es quién lo despierta. Se borra el worker, su registro y sus intervalos en el mismo commit.

1. **B1 · La base acepta colas dedicadas y mensajes de Plataforma (R: aislamiento).**
   - `WolverineMessageQueue`: con `RunsAsPlatform`, exige `TenantId` nulo y saltea la comparación con el alcance; sin él, nada cambia.
   - `QueuedMessageRunner` rechaza un `RunsAsPlatform` con organización.
   - `QueuedMessageContributorsExtension` manda cada mensaje a `definition.Queue`. `work` toma `Queues:WorkParallelMessages`, y cada oyente dedicado, su tope y lo que confirmó K0.2.
   - Archivos: `QueuedMessageCatalog.cs`, `QueuesRegistration.cs`, `WolverineMessageQueue.cs`, `QueuedMessageRunner.cs`, `QueueOptions.cs` con su validador, `appsettings.json`.
   - Copia: `QueuedMessageContributorsExtension`.
   - Tests:
     - `MessageQueueOutboxTests`: un `runsAsPlatform` se encola desde una organización, desde Plataforma y sin alcance, y con `TenantId` lanza;
     - `QueuedMessageRunnerTests`: corre sin organización y un actor puede entrar;
     - `QueuedMessageContractTests`: una cola no declarada no arranca.
   - KAN-422.
2. **B2 · Las tablas de `assistant` y `forms` (R: datos).**
   - La migración `<fecha>_DedicatedQueues.cs` trae el DDL de `db-dump` para las dos colas, con los `GRANT` DML a `mt_app`: `messaging.wolverine_queue_assistant`, `messaging.wolverine_queue_assistant_scheduled`, `messaging.wolverine_queue_forms` y `messaging.wolverine_queue_forms_scheduled`, con las columnas de las de `work` (`id`, `body`, `message_type`, `keep_until` y `timestamp`, y en las agendadas también `execution_time`). Solo agrega. El Down se niega si queda un sobre.
   - `quitar-asistente.md` y `quitar-formularios.md`: su migración de retiro borra también las tablas de su cola.
   - Copia: `20261207185900_MessagingSchema.cs`.
   - Tests: `MessagingSchemaDriftTests`, `BackgroundSchemaGrantsTests` y `MessagingSchemaMigrationTests` suman las dos colas.
   - KAN-426 y KAN-427.
3. **B3 · Identidad e invitaciones (R: datos).**
   - `AccountDeletionJob`, `IdentityRetentionJob`, `InvitationExpiryJob` e `InvitationRetentionJob`, en `DependencyInjection.cs`. Se quita `AccountDeletion:IntervalMinutes`.
   - Copia: `TenantJobRunner.cs` y el cuerpo de cada worker.
   - Tests: los que nombran a los cuatro workers llaman `RunAsync`, más sus filas de `BackgroundCatalogTests`. `PersonalDataPurgeTests` cambia los nombres.
   - KAN-405 a KAN-408.
4. **B4 · Limpiezas del núcleo (R: datos).**
   - `NotificationReadCleanupJob`, `RateLimitCounterCleanupJob`, `IdempotencyCleanupJob` y `OutboxRetentionJob`, este sin `ExclusiveCycle` porque repetir un borrado no hace daño. Se quita `Idempotency:CleanupIntervalMinutes`.
   - Tests: los suyos, con `RunAsync`; `PersonalDataPurgeTests`; `BackgroundCatalogTests`.
   - KAN-409 a KAN-412.
5. **B5 · El drenaje del outbox por señal (R: efectos y aislamiento).**
   - **El consumidor:** `IOutboxDrainService : IQueuedMessageConsumer<DrainOutbox>`, en `Application/Services/Messaging/`, llama al puerto `IOutboxDrain`. El puerto lo implementa `OutboxDrain`, en `Infrastructure/Messaging/`, con el cuerpo de `OutboxDispatcher`: el anillo, el lazo de lotes y `OutboxDeliveryProcessor`. Con `DrainInBackground` apagado, no hace nada.
   - **`DrainGate`,** en `Infrastructure/BackgroundJobs/`, una por copia:
     - si ya hay un drenaje en curso, marca «hay más» y vuelve;
     - el que drena, antes de salir, mira la marca con `Interlocked` y repite;
     - a los 30 s corta y encola otra señal.
   - **La fila que vence después:** si `FindNextDueAtUtcAsync` cae a 10 s o menos, la espera adentro, como hoy. Si cae más lejos, agenda una señal con `delay`, una vez por copia, y recuerda la más cercana.
   - **La señal en la unidad de trabajo:** `UnitOfWork`, antes de `SaveChangesAsync`, encola una sola `DrainOutbox` si el `ChangeTracker` tiene un `OutboxMessage` agregado (con `Lazy<IMessageQueue>` si hay un ciclo). El rollback no la deja.
   - `ApiFactory` fija `DrainInBackground=false`. `OutboxDispatcher` sigue hasta B6.
   - Copia: `OutboxDispatcher.cs` y `CacheGenerationInterceptor.cs`, para el `Lazy`.
   - Tests:
     - `OutboxDrainSignalTests`: con el commit sale una señal; dos filas en una transacción dan una sola; el rollback no deja ninguna; con la bandera prendida, el correo sale en menos de 1 s;
     - `OutboxReservationTests`: dos drenajes a la vez, como copia nueva y copia vieja, mandan cada fila una vez.
   - KAN-401 y KAN-422.
6. **B6 · El rescate del outbox y el retiro de `OutboxDispatcher` (R: efectos).**
   - `OutboxRescueJob`: con la bandera prendida y una fila ya vencida, encola una señal desde Plataforma.
   - Se borran `OutboxDispatcher` y `PollIntervalSeconds`.
   - `OutboxDispatcherTests`, `OutboxDispatcherScopeTests`, `OutboxIdleLoggingTests`, `WhatsAppBroadcastPacingTests`, `RecorridoEmailPump`, `PickupCodeReader` y `RecorridoUnifiedHostTests` pasan a `IOutboxDrain`.
   - Tests: `OutboxRescueTests` (una fila vencida sin señal sale con el rescate; en reposo hace una consulta) y `BackgroundCatalogTests`.
   - KAN-401.
7. **B7 · El aviso de recuperación al momento (R: efectos).**
   - `AccountRecoveryService` encola `NotifyAccountRecovery` en la unidad de trabajo que guarda el pedido (`:121`). `IAccountRecoveryNoticeService` lo consume con `NotifyAccountsAsync`, y `AccountRecoveryNoticeJob` llama a lo mismo cada minuto, como rescate.
   - Tests:
     - `AccountRecoveryTests`, `WhatsAppRecoveryTests`, `PlatformRecoveryTests` y `RecorridoUnifiedHostTests` ya no esperan los 30 s;
     - dos consumidores a la vez dejan un solo aviso;
     - `BackgroundCatalogTests`.
   - KAN-424.
8. **B8 · Los recurrentes del Asistente (R: datos).**
   - `AssistantBudgetAlertJob`, `AssistantRetentionJob` y `AssistantSnapshotRetentionJob`, en `AssistantModule.cs`. Se quitan sus tres intervalos.
   - Las retenciones van cada 15 min, sin el filtro de KAN-413: las retenciones de 5 min y los archivos sin confirmar no prometen menos.
   - Tests: los suyos, con `RunAsync`; `TenantScopeUsageTests.Assistant`; `BackgroundCatalogTests.Assistant`.
   - KAN-413 a KAN-415.
9. **B9 · El turno del Asistente por mensaje (R: efectos: IA; aislamiento).**
   - **El puerto:** `IAssistantTurnRunner.RunAsync(turnId, ct)` lo implementa `AssistantTurnRunner`, con el `ProcessAsync` de `AssistantTurnWorker`: revalida el actor, entra con `IExecutionActorScope`, reclama, `RecoverOnly`, el turno y el latido. Se mudan con él `TurnOutcome` y `CheckpointMaxCharacters`.
   - **La reserva:** `IAssistantTurnDiscoveryService.ReserveAsync(turnId)` es el SQL de `ReserveReadyAsync` con el id.
   - **El consumidor:** `IAssistantTurnExecutionService : IQueuedMessageConsumer<ExecuteAssistantTurn>`. Con `TurnWorkerEnabled` apagado, no hace nada.
   - `AssistantTurnRequester` (`:75`) encola en su unidad de trabajo. El oyente `assistant` se declara en `AssistantModule.cs`, con `TurnsPerCopy`.
   - Copia: `AssistantTurnWorker.cs`.
   - Tests:
     - `AssistantTurnExecutionTests`: un turno creado corre, con el cliente de IA falso, sin esperar un sondeo;
     - dos mensajes del mismo turno lo corren una vez;
     - el turno de la organización A corre con el actor de A;
     - `AssistantRuntimeTimingTests`, `AssistantTurnRateLimitRetryTests` y `AssistantTurnStreamCheckpointTests` pasan al runner.
   - KAN-426.
10. **B10 · El rescate de turnos y el retiro del worker (R: efectos: IA).**
    - `AssistantTurnRescueJob` toma los turnos listos (sin terminar, con el lease vacío o vencido) de hace más de 1 min, hasta `TurnsPerCopy × 10`, y vuelve a encolarlos desde Plataforma.
    - Se borran `AssistantTurnWorker`, `WorkerInterval` y `ReserveReadyAsync` si nadie más lo usa.
    - Tests: un turno varado y uno con el lease vencido vuelven a correr; los parciales de Asistente de las dos guardas.
    - KAN-426.
11. **B11 · La publicación de Formularios por mensaje (R: efectos: Meta; aislamiento).**
    - **El puerto:** `IFormPublicationRunner.RunAsync(publicationId, ct)` lo implementa `FormPublicationRunner`, con el cuerpo de `FormPublicationWorker`: revalida el actor, entra, mira el módulo `forms`, reclama, publica con latido, completa y `RecoverInvalidActorAsync`.
    - **El consumidor:** `IFormPublicationExecutionService : IQueuedMessageConsumer<ExecuteFormPublication>`. Con el módulo apagado, la fila queda lista y no se reclama.
    - Encolan, en su unidad de trabajo:
      - `FormVersionCreator` (`:45`) y `FormPublicationService` (`:290`);
      - cada escritura que llama `ScheduleNextCheck`, con la espera hasta `NextCheckAtUtc`;
      - `CheckPublicationAsync` y `ResolveAsync`, si dejan la fila lista.
    - El oyente `forms` va en `FormsModule.cs`, de a una.
    - Copia: `FormPublicationWorker.cs`.
    - Tests: `FormPublicationExecutionTests`:
      - publica con el Meta falso;
      - dos mensajes dan una sola llamada a Meta;
      - el próximo chequeo queda agendado a su hora.
    - KAN-427.
12. **B12 · El rescate de publicaciones y el retiro del worker (R: efectos: Meta).**
    - `FormPublicationRescueJob` toma las publicaciones listas desde hace más de 1 min, sin lease vivo y con el módulo prendido en su organización, y las vuelve a encolar. Así una organización que vuelve a prender Formularios sigue en menos de un minuto.
    - Se borran `FormPublicationWorker` y `PublicationWorkerInterval`. Los nueve tests que llaman `RunIterationAsync` pasan al runner, y se actualiza `quitar-formularios.md:37`.
    - Tests: con el módulo apagado no encola; al prenderlo, sí. Los parciales de Formularios.
    - KAN-427.
13. **B13 · WhatsApp por día y por hora (R: datos; efectos: Meta).**
    - `WhatsAppMessageRetentionJob` y `WhatsAppFlowSessionCleanupJob`, sin `ExclusiveCycle`: limpian, y repetir no daña.
    - `WhatsAppTemplateSyncJob` conserva `ExclusiveCycle` con la ranura de hoy, que toma y suelta en cada corrida. Así no crea dos veces en Meta mientras la copia vieja corre la suya.
    - Tests: los suyos, con `RunAsync`; los parciales de WhatsApp.
    - KAN-416 a KAN-418.
14. **B14 · WhatsApp por minuto, sin entrar a cada organización (R: efectos: Meta; aislamiento).**
    - `WhatsAppWaitingNoticeJob`, `WhatsAppBroadcastJob` y `WhatsAppFlowDeprecationJob`, con sus servicios y sus reservas intactos: hoy ya corren en todas las copias.
    - **Antes de entrar, una consulta para todas las organizaciones.** `IWhatsAppChannelReader` suma `FindDueWaitingNoticeTargetsAsync`, `ListOrganizationIdsWithDueBroadcastsAsync` y `ListOrganizationIdsWithDueFlowDeprecationsAsync`. Cada una devuelve solo las organizaciones con algo vencido a esa hora, con el mismo criterio que hoy usa la reserva de cada servicio (sin reservar nada). El trabajo entra con `TenantJobRunner` solo a esas. El aviso de espera de Plataforma (`NotifyPlatformAsync`) sale de la misma consulta: `FindDueWaitingNoticeTargetsAsync` dice también si Plataforma tiene alguno vencido.
    - Si el plan de la consulta lo pide, la migración suma un índice parcial sobre la columna de vencimiento. Solo agrega, así que convive con la versión vieja.
    - Copia: `IWhatsAppChannelReader.ListOrganizationIdsAsync` y su lector, que ya leen entre organizaciones.
    - Tests:
      - con 50 organizaciones con WhatsApp y nada vencido, ninguno de los tres trabajos entra a una organización: `TenantJobRunner` no corre, y es una consulta por trabajo;
      - con algo vencido en una sola, entra solo a esa y hace lo de hoy;
      - una conversación, una difusión o un flujo que vence entre la consulta y la entrada lo toma la vuelta siguiente;
      - los suyos, con `RunAsync`, más los parciales.
    - KAN-419 a KAN-421.
15. **B15 · La entrada de WhatsApp por señal (R: efectos; aislamiento).**
    - El webhook encola `DrainWhatsAppInbound` dentro de su unidad de trabajo, con la misma condición de `:47-49`. `WhatsAppDeliveryObserver` la encola en la suya, en lugar de `afterCommit`.
    - `IWhatsAppInboundDrain` lo implementa `WhatsAppInboundDrain`: el cuerpo del procesador, con `SetFromAccess`, `DrainGate` y el corte a los 30 s.
    - El consumidor es `IWhatsAppInboundDrainService`. Con `ProcessInboundInBackground` apagado, no hace nada.
    - Copia: `WhatsAppInboundProcessor.cs` y `OutboxDrain` (B5).
    - Tests: `WhatsAppInboundDrainTests`: un mensaje del webhook se procesa en menos de 1 s, y dos drenajes a la vez procesan cada fila una vez.
    - KAN-423.
16. **B16 · El rescate de la entrada y el retiro del procesador (R: efectos).**
    - `WhatsAppInboundRescueJob`: si hay una fila reclamable, encola la señal.
    - Se borran `WhatsAppInboundProcessor`, `IWhatsAppInboundSignal`, `WhatsAppInboundSignal` e `InboundPollSeconds`.
    - Los 18 archivos de tests pasan a `IWhatsAppInboundDrain.ProcessPendingAsync`, y `configuracion.md:201` y `quitar-whatsapp.md:39` se actualizan.
    - Tests: el rescate, más los parciales.
    - KAN-423.
17. **B17 · El canal de Plataforma sin sondeo (R: datos).**
    - `WhatsAppPlatformChannelBootstrap` es un `IHostedService` de un paso, con el `StartAsync` del worker: carga y `EnsurePlatformAsync`.
    - `WhatsAppPlatformChannelState.Current` devuelve lo que tiene. Si es más viejo que `ChannelRefreshSeconds`, larga un refresco asíncrono, uno solo a la vez. El webhook sigue refrescando como hoy.
    - En reposo no hay consultas, y con tráfico el atraso es el mismo de hoy. Se borra `WhatsAppPlatformChannelWorker`.
    - Tests: `WhatsAppPlatformChannelStateTests`: sin lecturas no consulta; un cambio de otra copia se ve en la lectura siguiente al plazo.
    - KAN-425.
18. **B18 · La guarda y el retiro de `PeriodicWorker` (R: aislamiento).**
    - Se borra `PeriodicWorker.cs`.
    - `PeriodicWorkerArchitectureTests` y sus tres parciales pasan a `BackgroundExecutionArchitectureTests`:
      - ningún `BackgroundService` en Infrastructure ni en Api;
      - los `IHostedService` propios son la lista cerrada `ScheduledJobCatalogSync`, `WhatsAppWebhookOffNotice` y `WhatsAppPlatformChannelBootstrap`, con un parcial por módulo.
    - «Lo verifica» de las fichas, el `AGENTS.md` de Infrastructure si nombra un worker y el [runbook](../operations/runbook.md).
    - Tests: la guarda y `HarnessTests`.
    - KAN-428.

**Texto para el chat del Back**

```text
Leé AGENTS.md, este plan, la ADR 0076 y docs/rules/trabajos-de-fondo.md, concurrencia.md, multitenancy.md y tests.md. Después de K1 hacé B1 y B2, y después tu carril en orden (núcleo B3, B4, B7; mensajería B5, B6; Asistente B8, B9, B10; Formularios B11, B12; WhatsApp B13 a B17). B18 va al final. Cada trabajo hace lo mismo que el worker que reemplaza: no toques el SQL de los reclamos por fila. Los trabajos de un módulo se registran en su módulo, y el núcleo nunca nombra *.Modules.*. Nada estático de Hangfire, ningún BackgroundService nuevo. Ningún trabajo por minuto entra a cada organización: primero una consulta para todas y después solo donde hay algo vencido (B14). Cada tarea borra su worker, sus intervalos y sus nombres en las guardas en el mismo commit. No toques el front ni la tabla de estado. Reglas: las de «Forma de trabajo» de este plan.
```

## Front

Sin tareas: nada del front nombra un worker y no cambia ningún contrato.

## IA, reportes y MCP de la etapa

Ninguna acción, lectura ni reporte: el turno corre igual y solo cambia quién lo despierta.

## Revisión y cierre

Sin tareas: los hace el conductor ([conducir una etapa](../guides/conducir-una-etapa.md)).

**La revisión suma a su lista:**
- **Lo que se rompe:** una señal sin commit o un `OutboxMessage` sin señal; la carrera entre «hay más» y la salida de `DrainGate`; un turno o una publicación que corre dos veces; una plantilla creada dos veces en Meta con las dos versiones; una copia vieja que recibe `messaging.drain-outbox` (la reprograma 5 min y su worker drena igual).
- **Entradas hostiles:** un `runsAsPlatform` con `TenantId`; un consumidor que lee una organización sin entrar.
- **Volumen:** las consultas en reposo; el rescate que reencola turnos con las copias saturadas (un duplicado por minuto hasta el plazo del turno); que ningún trabajo por minuto ni ningún rescate entre a cada organización sin algo vencido (B14).
- **Aislamiento:** el actor del turno y de la publicación; un `ITenantScope` abierto después del mensaje; los módulos retirados.

**El cierre suma a la documentación:** `backend.md`; las fichas de [Asistente](../features/asistente.md), [Formularios](../features/formularios.md) y [WhatsApp](../features/whatsapp.md); `estandares.md`; [configuración](../operations/configuracion.md); la línea 13 del plan de la E18; la B2 y la B6 de la E10 (la exportación de datos nace como mensaje con rescate y el lease de `PeriodicWorker` ya no existe), y la fila de KAN-398 en la [hoja de ruta](2026-09-27-plan-de-desarrollo.md).

## Verificación de la etapa

Sobre una copia del corte, mientras se programa la E18 (`verificar-etapa.js`). No hay galería ni pasos de recorrido nuevos.
- **El contrato:** `openapi.json` sin cambios.
- **El E2E real:** el de hoy en verde, y el de WhatsApp con los falsos ([e2e-whatsapp](../guides/e2e-whatsapp.md)): un mensaje entra, el flujo responde y la respuesta sale por el drenaje.
- **El correo del código de ingreso** sale en menos de 1 s desde el commit del pedido, medido entre el log del commit y el del envío.
- **`/ops/hangfire`,** con la app en Development y el Chrome del usuario (lo hace el agente): «Recurring jobs» lista los 22 de K1 con su cron.
- **En reposo, 10 minutos,** con `pg_stat_statements`: hoy se estiman 920 consultas por minuto por copia (unas 3.000 sentencias). Después quedan el sondeo de Wolverine (tres colas, respaldo de 30 s, agendados y durabilidad), el de Hangfire (cola, agendados, latido y los 8 trabajos por minuto) y las consultas de los trabajos por minuto, una por trabajo y no una por organización. La meta es menos de 300 sentencias por minuto con la base del recorrido, y el número va a la tabla del cierre. Que no crezca con las organizaciones lo prueba el test de B14 con 50.

## Relación con otras etapas

**Usa de las anteriores:** la base de la E17 (`IMessageQueue`, `IScheduledJob`, `QueuedMessageRunner`, `ScheduledJobDispatcher`, `TenantJobRunner`, `ExceptionLog` e `IKeyRingReadiness`), `IExecutionActorScope`, y los reclamos por fila de cada área.

**Deja para las siguientes:**
- **E18:** ningún `PeriodicWorker`, el patrón de drenaje y las colas dedicadas.
- **E10:** la B2 nace como mensaje con rescate, y en la B6 el lease de los workers ya no está.
- **Backlog:**
  - borrar `ExclusiveCycle` y la ranura de las plantillas en la primera etapa después del primer despliegue con esta;
  - el canal de Plataforma en `SharedCache` (KAN-425, dos despliegues);
  - los disparos agendados de KAN-440;
  - el filtro de KAN-413 y de KAN-419;
  - el vigía de la cola de muertos (KAN-428 y la 0076).
- **Columnas:** ninguna de lease o de turno queda sin uso. Siguen siendo el reclamo por fila.

## Cambios al contrato

- **K0 confirmado contra `WolverineFx 6.65.1`, `Hangfire.Core 1.8.25` y `Hangfire.PostgreSql 1.21.1`:**
  1. `PostgresqlQueueNotificationManager` comparte **una sola conexión `LISTEN wolverine_queue_wakeup`** por `NpgsqlDataSource` para todas las colas PostgreSQL.
  2. `PostgresqlQueue` admite `EndpointMode.Durable` (por defecto) y `BufferedInMemory` (no `Inline`), con `MaximumMessagesToReceive = 20`, `BufferingLimits(1000, 500)` y paralelismo por defecto `max(ProcessorCount, 5)`. Para que una copia ocupada no retenga turnos o publicaciones que otra podría tomar, cada oyente fija `MaximumParallelMessages(n)` (o `Sequential()` cuando `n == 1`), `MaximumMessagesToReceive(n)` y `UseDurableInbox(new BufferingLimits(n, Math.Max(0, n - 1)))`.
  3. Cada cola dedicada (`assistant`, `forms`) suma `messaging.wolverine_queue_<nombre>` y `messaging.wolverine_queue_<nombre>_scheduled` con las mismas columnas e índices que `work`; `SendAsync(mensaje, delay, ct)` deposita el sobre agendado en `wolverine_queue_<nombre>_scheduled`.
  4. `IRecurringJobManager.AddOrUpdate` acepta ids con punto y guion, y `Cronos` parsea listas de minutos (`2,17,32,47 * * * *` y `7,22,37,52 * * * *`).
  5. En `DurabilityMode.Balanced`, la réplica líder retiene 2 conexiones permanentes del pool `Messaging` (`LISTEN` y `Wolverine.Postgresql.AdvisoryLock`), por lo que con tres colas (`work`, `assistant`, `forms`) `Database:Pools:Messaging` sube de `3` a **`4`** (`21` conexiones con pool por copia, aplicado en B1 junto con `ConnectionBudgetTests`).

## Para decidir

Nada de producto. Lo técnico está decidido arriba: el aviso de recuperación sale al momento, porque la [0043](../decisions/0043-las-pantallas-dicen-si-hay-cuenta.md) reemplazó a la 0041 y no hay tiempo que disimular; una publicación sigue en menos de un minuto cuando se vuelve a prender Formularios, y las retenciones del Asistente corren cada 15 minutos.
