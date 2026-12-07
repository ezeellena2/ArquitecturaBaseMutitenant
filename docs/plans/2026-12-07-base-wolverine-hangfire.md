# Base de mensajería y trabajos programados (Wolverine y Hangfire) · plan ejecutable

**Estado:** pendiente · Decisión: [ADR 0076](../decisions/0076-mensajeria-y-trabajos-programados.md), que es la 310 de la [hoja de ruta de formularios](2026-10-12-formularios-dinamicos-hoja-de-ruta.md). Va antes de la [E18](2026-11-08-etapa-18-fotos-y-documentos.md), que nace sobre esta base y sobre la [0075](../decisions/0075-archivos-en-el-nucleo.md). En Jira, la épica es KAN-398 y los tickets son KAN-436 a KAN-439. El informe de la revisión de Antigravity, cuya §0 es la que manda, está en `.local/antigravity/revision/migracion-mensajeria-y-trabajos.md`. Solo la base: los 23 `PeriodicWorker` siguen como están hasta KAN-398.

| Parte | Tareas | Estado |
| --- | --- | --- |
| Contrato | K0, K1 | Pendiente |
| Back | B1–B7 | Pendiente |
| Front | F1 | Pendiente |

## Forma de trabajo

**Modo rápido** ([etapa en paralelo](../guides/etapa-en-paralelo.md) y [ADR 0071](../decisions/0071-conductor-en-carriles.md)):
- primero el contrato, y después el back y el front a la vez;
- la revisión, los arreglos, la última revisión y el cierre son del conductor (`etapa.js`, modo `cerrar`);
- la verificación va abajo.

Esta base no tiene pantallas propias. El tablero es el de Hangfire, sin lienzo.

**La programa Antigravity,** en `main` (`.local/antigravity/desarrollo.md`), y Claude la cierra. La clave de los commits es `2026-12-07-base-wolverine-hangfire`, así que cada commit lleva la línea `Tarea: 2026-12-07-base-wolverine-hangfire/<id>`.

**Reglas de cada chat:**
- todo en `main`, sin ramas, worktrees, stash, reset ni push;
- commits propios con `git commit -- <rutas>`, en español y con conventional commits;
- TDD donde hay lógica: cada tarea corre su test dirigido y el build, con `node scripts/arneses/verificar.mjs` o `node scripts/verificar.mjs`; los tests enteros corren una vez, en la revisión;
- los tests de arquitectura viajan con la tarea que crea lo que frenan (§0.8 del informe);
- el contrato no cambia sin anotarlo en «Cambios al contrato»;
- ninguna clave real pasa por vos, y al usuario se le pregunta solo lo de producto.

Las tareas **(R)** llevan un revisor adversarial por tema de riesgo en la revisión.

**Los paquetes** van con versión exacta, publicada hace al menos dos semanas, en `Directory.Packages.props`, y solo en Infrastructure y Api:
- WolverineFx, WolverineFx.Postgresql y WolverineFx.EntityFrameworkCore: 6.67.1, la que leyó la revisión, o la última de la serie 6 que cumpla las dos semanas;
- Hangfire.Core y Hangfire.AspNetCore 1.8.25, y Hangfire.PostgreSql 1.21.1.

## Qué se verificó al arrancar

Contra el código del 2026-12-07 (`f5dd0e63`):

| Qué | Qué se encontró | Qué cambia |
| --- | --- | --- |
| Conexiones | EF usa `appdb` sin tope (`PersistenceRegistration.cs:88-103`). `IdempotencyStore` (`DependencyInjection.cs:111`) y `FormWorkLeaseStore` (`FormsModule.cs:43`) abren con la misma cadena y comparten su pool de 100. La salud tiene su data source con `MaxPoolSize=1` (`:192-197`) | B1: una sola pieza arma las cuatro cadenas con su tope |
| Roles | `mt_owner` crea la base y corre las migraciones en `DatabaseBootstrapExtensions.BootstrapAsync` (Development y `ApiFactory:112`). Fuera de Development corre `RuntimeRoleValidator`. Los permisos de `mt_app` se dan con `GRANT` explícitos en cada migración (`InitialSchema.cs:487-491`) | B2 y B5: los esquemas `hangfire` y `messaging`, con sus `GRANT` |
| Esquemas | `Schemas.All` lista platform, identity, tenant, public_site y engagement. No hay `messaging` ni `hangfire`. `RlsPolicyInventoryTests` mira solo tenant, public_site y engagement | quedan afuera de `Schemas.All` y del modelo de EF |
| Unidad de trabajo | `UnitOfWork` abre `ReadCommitted`, fija `app.tenant_id` con `set_config(…, true)` y rechaza las transacciones anidadas y las ajenas. `IAfterCommit` corre después del commit con el token del pedido y descarta lo suyo en el rollback | B6 se alista ahí y despacha con su propio token |
| Trabajos de fondo | 23 `BackgroundService` heredan de `PeriodicWorker` (`PeriodicWorkerArchitectureTests`), que no corre con `GetDocument.Insider`. `TenantJobRunner` entra a cada organización con `ITenantScope.Enter`. Los workers del núcleo y el outbox no se registran en `Testing`, y `ApiFactory:199` borra todo `IHostedService` salvo con `BackgroundJobs` | la lista de los 23 queda cerrada (B3); Wolverine se salva del borrado de `ApiFactory` (B5) |
| Nombres que chocan | cinco clases terminan en `Handler`; el outbox de correo y WhatsApp vive en `Infrastructure/Messaging/`, con el meter `ArquitecturaBaseMultitenant.Messaging` | `DisableConventionalDiscovery()`; lo nuevo va en `Infrastructure/Queues/` y `Infrastructure/Scheduling/` |
| Plataforma | la cookie `.AspNetCore.Identity.Platform` es el esquema `BrowserSessionKeys.PlatformScheme`, con `mt_session_id`. `PlatformSessionService.FindValidSessionAsync` valida la sesión, `PlatformFactorCookie` tiene `IsMainHost` y `HasPublicOrigin`, y `IPlatformPermissionService.HasPermissionAsync` lee el permiso en vivo | B4 copia esas piezas |
| Prefijos | `SpaExtensions.BackendPrefixes` no tiene `/ops` (`SpaHostingTests`), y el proxy de Vite tampoco (`vite.config.ts:14-28`, `src/test/proxy-prefixes.test.ts`) | K1 y F1 |
| Cuotas | `RateLimitMiddleware` deja pasar sin cuota lo que no es `/api` y no tiene `[RateLimit]` | el tablero no gasta cuota |
| Reglas | la línea 22 de [concurrencia](../rules/concurrencia.md) dice que `PeriodicWorker` suma el lease en la E10. `HarnessTests` exige que cada test de «Lo verifica» de una ficha exista. `AGENTS.md` tiene 138 de sus 140 líneas | K1 enmienda la ficha. La fila «programar un trabajo de fondo» de `AGENTS.md` se cambia en su lugar |

## Contrato

No hay rutas HTTP nuevas ni cambia `openapi.json`. El contrato son los nombres de la base, que la E18 usa en su K0.

### K0 · Lo que se confirma contra los paquetes

El chat confirma esta lista contra el código de los paquetes con la versión fijada. Lo que difiera va a «Cambios al contrato» antes de programar.

1. **Wolverine:**
   - `AddWolverine` sobre `IServiceCollection`;
   - `Discovery.DisableConventionalDiscovery()` e `IncludeType` con un genérico cerrado, por ejemplo `QueuedMessageConsumerAdapter<T>`. Si no lo admite, cada mensaje lleva una clase sellada de una línea que hereda del adaptador;
   - el transporte PostgreSQL con `EnableQueueNotifications()`, la cola `work` y `AutoCreate.None`;
   - `Durability.OutboxStaleTime`, el sondeo de respaldo, lo agendado y los intervalos de las métricas, la salud y los huérfanos;
   - `IDbContextOutbox<T>` con el alistado en un `DbContext` que ya tiene la transacción abierta (`Enroll`) y `FlushOutgoingMessagesAsync`;
   - la identidad estable de un tipo sin atributo en el mensaje (el registro de tipos de su `HandlerGraph`);
   - `IMissingHandler`;
   - la política de reintentos por mensaje (`ScheduleRetry` con esperas) y el número de intento en el `Envelope`;
   - volver a agendar el mensaje actual sin gastar un intento;
   - `TypeLoadMode`, `codegen write`, `db-dump` y `db-assert`;
   - `DurabilityMode.Solo`;
   - el nombre de su `ActivitySource` y de su `Meter`.
2. **Hangfire:**
   - `PostgreSqlObjectsInstaller.Install(conexión, "hangfire")`;
   - `PostgreSqlStorageOptions`: `SchemaName`, `PrepareSchemaIfNecessary` y `QueuePollInterval`;
   - `BackgroundJobServerOptions`: `WorkerCount`, `SchedulePollingInterval`, `HeartbeatInterval`, `CancellationCheckInterval` y `ServerTimeout`;
   - `IRecurringJobManager` desde DI, `UseSimpleAssemblyNameTypeSerializer` y `UseRecommendedSerializerSettings`;
   - el lock distribuido con plazo 0 (`IStorageConnection.AcquireDistributedLock`) y `PerformingContext.Canceled`;
   - `DashboardOptions`: `IsReadOnlyFunc`, `AppPath`, `DisplayStorageConnectionString`, `Authorization` e `IgnoreAntiforgeryToken`;
   - `IDashboardAsyncAuthorizationFilter`.
3. **Lo que dejó la E17,** sin cambios: `IAfterCommit`, `UnitOfWork`, `TenantJobRunner`, `ExceptionLog`, `IKeyRingReadiness`, `PlatformSessionService.FindValidSessionAsync`, `PlatformFactorCookie` e `IPublicOrigin`.

### K1 · Los nombres de la base

**Application, en `Application/Interfaces/Integrations/Messaging/`:**
- `IQueuedMessage`, con `Guid? TenantId { get; }`. El valor nulo es Plataforma.
- `IMessageQueue`: `Task SendAsync<TMessage>(TMessage message, CancellationToken cancellationToken) where TMessage : class, IQueuedMessage`.
- `IQueuedMessageConsumer<in TMessage>`:
  - `Task<Result> ConsumeAsync(TMessage message, CancellationToken ct)`;
  - `Task GiveUpAsync(TMessage message, CancellationToken ct)`, que por defecto no hace nada.
- `IQueuedMessageContributor`: `IEnumerable<QueuedMessageDefinition> Messages { get; }`.

**El modelo de un mensaje,** en `Application/Models/Messaging/QueuedMessageDefinition.cs`:
- `QueuedMessageDefinition(Type MessageType, string Identity, IReadOnlyList<TimeSpan> RetryDelays, bool RequiresKeyRing)`, que se arma con `For<TMessage>(…)`;
- `QueuedMessageDefinition.DoublingDelays(first, max, total)`, que da las esperas de la 0075 §8 con `DoublingDelays(30 s, 1 h, 1 día)`.

**Las opciones:**
- `DatabasePoolOptions`, en la sección `Database:Pools`: `App` 5, `Messaging` 3, `Jobs` 2 y `Health` 1;
- `QueueOptions`, en la sección `Queues`: los intervalos de la 0076 §6, el `OutboxStaleTime`, el reintento del tipo desconocido (cada 5 min, hasta 1 h) y el `TypeLoadMode` (`Static` en `appsettings.json`; `Dynamic` en `appsettings.Development.json` y en Testing);
- `ScheduledJobOptions`, en la sección `ScheduledJobs`: los intervalos de Hangfire.

Las tres van en `Application/Configuration/`, en una carpeta `Background/` nueva, con su validador de rango.

**Infrastructure:**
- **`Infrastructure/Persistence/DatabaseConnections.cs`:** `App`, `Messaging`, `Jobs` y `Health`.
- **`Infrastructure/Queues/`:**
  - `QueuesRegistration.cs`, `WolverineMessageQueue.cs`, `QueuedMessageRunner.cs`, `QueuedMessageConsumerAdapter.cs`, `QueuedMessageMissingHandler.cs` y `QueuedMessageFailedException.cs`;
  - el esquema `messaging` y la cola `work`.
- **`Infrastructure/Scheduling/`:**
  - `IScheduledJob`, con `static abstract string Id`, `static abstract string Cron` (UTC) y `Task RunAsync(CancellationToken)`;
  - `ScheduledJobRegistration.cs`, con `AddScheduledJob<TJob>()`;
  - `ScheduledJobDispatcher.cs` y `SkipWhenRunningAttribute.cs`;
  - `ScheduledJobCatalogSync.cs`, `ScheduledJobFailedException.cs`, `HangfireSchemaInstaller.cs` y `SchedulingRegistration.cs`;
  - el esquema `hangfire`.

**Api:**
- `Api/Hosting/OpsDashboardExtensions.cs` y `Api/Authentication/OpsDashboardGate.cs`;
- `/ops` en `SpaExtensions.BackendPrefixes`, con su caso en `SpaHostingTests`.

**Las identidades** de los mensajes son `<área>.<qué>`, en minúsculas y con guiones, únicas y para siempre. Los ids de los trabajos siguen la misma forma.

**La ficha nueva, `docs/rules/trabajos-de-fondo.md`,** con la forma de las demás (Regla, Cómo se hace, Prohibido, Copiá de, Lo verifica):
- **Regla:** lo de §1, §3, §4 y §5 de la 0076.
- **Prohibido:** un `PeriodicWorker` o un `BackgroundService` nuevo; columnas de turno o de reintento; un texto en un mensaje; `BackgroundJob.Enqueue`, `[DisableConcurrentExecution]` y lo estático de Hangfire; los cuatro de Wolverine de la 0076 §3, y encolar fuera de una unidad de trabajo.
- **Lo verifica:** solo los tests que ya existen al commitearla (`HarnessTests`): `PeriodicWorkerArchitectureTests` y `ApplicationPackagesTests`. Cada tarea B suma el suyo y su archivo a «Copiá de» cuando los crea.

**Las otras fichas** (la lista W3.1 a W3.6 de `.local/antigravity/revision/e18-wolverine.md`, verificada contra el código; la 0060 y la 0066 ya se precisaron con esta ADR):
- **`AGENTS.md`, sin sumar líneas:**
  - la fila «programar un trabajo de fondo (worker)» apunta a la ficha nueva;
  - la regla 1 aclara, en su misma línea, que un mensaje lo consume un `I<X>Service` que implementa `IQueuedMessageConsumer<T>`, y que lo único que ve Wolverine es el adaptador de la base en Infrastructure: eso no es un handler ni CQRS.
- `docs/rules/README.md` suma la ficha.
- **[Concurrencia](../rules/concurrencia.md):**
  - la línea 22: un trabajo nuevo corre una vez entre copias por Hangfire o por Wolverine (la ficha de trabajos de fondo), y la reserva por fila, el lease e `IExclusiveSlots` por ciclo quedan solo para los 23 de hoy, hasta KAN-398;
  - la línea 25: con Wolverine, el anillo de claves lo mira el ejecutor por mensaje (`RequiresKeyRing`) y vuelve a agendar sin gastar el intento.
- **[Guardado](../rules/guardado.md):**
  - una viñeta nueva: un mensaje se encola con `IMessageQueue` dentro de `ExecuteInTransactionAsync`, se guarda con el commit y sale después, y el outbox de correo y WhatsApp no cambia (0066 §8);
  - en «Prohibido», `[Transactional]`, `AutoApplyTransactions`, `SaveChangesAndFlushMessagesAsync` y encolar fuera de la unidad de trabajo.
- **[Capas y flujo](../rules/capas-y-flujo.md):**
  - una viñeta: Wolverine y Hangfire solo en Infrastructure y Api, el mensaje con ids y su identidad en el contribuidor, y el consumidor, un servicio;
  - «Prohibido» precisa que lo prohibido son CQRS y los mediadores, y suma un `PeriodicWorker` nuevo y un consumidor con lógica en Infrastructure.
- **El `AGENTS.md` de Infrastructure** deja de mandar a copiar `AccountDeletionWorker.cs`, que es un `PeriodicWorker`: para un trabajo de fondo manda a leer la ficha nueva y a copiar `TenantJobRunner.cs`. Son tres líneas como mucho (`HarnessTests`).

**Texto para el chat del contrato**

```text
Leé AGENTS.md, este plan, la ADR 0076 y la §0 de .local/antigravity/revision/migracion-mensajeria-y-trabajos.md. Primero K0: confirmá cada nombre contra el código de los paquetes con la versión fijada; lo que difiera anotalo en «Cambios al contrato». Después K1: los nombres de la base (las interfaces, el modelo y las opciones vacías, sin lógica), /ops en BackendPrefixes con su caso en SpaHostingTests, la ficha docs/rules/trabajos-de-fondo.md y las enmiendas de «Las otras fichas»: AGENTS.md (la fila y la regla 1, sin sumar líneas), concurrencia, guardado, capas-y-flujo, rules/README y el AGENTS.md de Infrastructure. No programes la lógica ni toques el front. Reglas: las de «Forma de trabajo» de este plan.
```

## Back

Las tareas van en orden: B1 primero, y después las dos ramas (B2 → B3 → B4 y B5 → B6 → B7), con un solo agente que las hace una detrás de otra. Ninguna toca el modelo de EF salvo la migración de B5.

1. **B1 · El presupuesto de conexiones (R: datos).**
   - `DatabaseConnections` lee `appdb` una sola vez y arma cuatro cadenas con `NpgsqlConnectionStringBuilder.MaxPoolSize`, que sale de `DatabasePoolOptions`. Con los valores de `appsettings.json`, eso da 5, 3, 2 y 1.
   - EF, `IdempotencyStore`, `FormWorkLeaseStore` y el outbox usan `App`; la salud usa `Health`. `Messaging` y `Jobs` quedan listos para B5 y B2.
   - Nada fuera de esa pieza llama a `GetConnectionString("appdb")`, salvo el arranque de `Program.cs`, que es el que valida el rol.
   - Copia: el data source de la salud, en `PersistenceRegistration.cs:192-197`.
   - Tests: `ConnectionBudgetTests` (copia `HealthCheckTests`), con el tope efectivo de cada uso y un recorrido de `src` que falla si otro archivo lee `appdb`. `HealthCheckTests` sigue en verde.
   - KAN-436.
2. **B2 · El esquema y el servidor de Hangfire (R: datos y aislamiento).**
   - **El esquema:** `HangfireSchemaInstaller.InstallAsync(conexiónDeAdministrador, ct)` corre `PostgreSqlObjectsInstaller` como `mt_owner` y después da los `GRANT` a `mt_app`, tabla por tabla y secuencia por secuencia (0076 §2).
     - Se llama desde `DatabaseBootstrapExtensions.BootstrapAsync`, después de `MigrateAsync`, y queda público para el paso de migraciones de la E10.
     - `RuntimeRoleValidator` suma que existan los dos esquemas, con sus permisos, para que una copia sin el paso de migraciones no arranque.
   - **El almacenamiento** se registra con `DatabaseConnections.Jobs`, `PrepareSchemaIfNecessary = false`, `UseSimpleAssemblyNameTypeSerializer` y los intervalos de `ScheduledJobOptions`.
   - **El servidor** se registra con 2 workers y no corre en `Testing` ni con `GetDocument.Insider`.
   - **Nada estático de Hangfire:** `JobStorage`, `IRecurringJobManager` y el tablero salen de DI, y los filtros van como atributos del despachador (B3). En un proceso corren varias fábricas de test a la vez. `BannedSymbols.txt` suma `RecurringJob`, `BackgroundJob`, `JobStorage.Current`, `GlobalJobFilters` y `DisableConcurrentExecutionAttribute`.
   - Copia: `DatabaseBootstrapExtensions.cs` y los `GRANT` de `20260929172034_IdentityRlsAndGrants.cs`.
   - Tests: `BackgroundSchemaGrantsTests` (copia `RuntimeRoleTableGrantsTests`), que en `hangfire` revisa que el dueño sea `mt_owner`, que `mt_app` tenga solo DML y que `pg_default_acl` esté en 0. `RuntimeRoleTests` sigue en verde.
   - KAN-436.
3. **B3 · Los trabajos recurrentes (R: aislamiento: trabajos de fondo).**
   - `AddScheduledJob<TJob>()` registra el trabajo con su `Id` y su `Cron`; dos ids iguales son un error de arranque.
   - **`ScheduledJobDispatcher.RunAsync(string jobId, CancellationToken)`:**
     - lleva `[AutomaticRetry(Attempts = 0)]` y `[SkipWhenRunning]`;
     - busca el trabajo por su id y lo corre en un scope propio;
     - un id desconocido se registra y se saltea, sin fallar;
     - una falla se registra con `ExceptionLog` y se relanza como `ScheduledJobFailedException`, con el id y el tipo de la falla, sin su mensaje;
     - su nombre y su firma no cambian nunca (0060).
   - **`SkipWhenRunningAttribute`** (`IServerFilter`) toma el lock `scheduled-job:<id>` sin esperar. Si no lo consigue, la vez termina salteada, con `Canceled`, sin fallar ni ocupar el worker.
   - **`ScheduledJobCatalogSync`** es un `IHostedService` de un solo paso, fuera de `Testing`. Al arrancar agrega o actualiza los trabajos declarados (`TimeZoneInfo.Utc`) y borra con `RemoveIfExists` los que ya no están.
   - **La lista cerrada:** `PeriodicWorkerArchitectureTests` suma la lista de los 23 `PeriodicWorker` de hoy, por nombre, y falla con uno nuevo.
   - Esta base no declara ningún trabajo real: el primero es el de la E18. Los tests registran uno propio.
   - Copia: `TenantJobRunner.cs`, para el scope, y `AccountDeletionWorker.cs`, para la forma de un trabajo.
   - Tests: `ScheduledJobClusterTests`, de integración, con dos `BackgroundJobServer` sobre la misma base:
     - cada vez corre una sola vez;
     - con una vez en curso, la segunda se saltea;
     - un id desconocido no falla;
     - la sincronización borra lo no declarado;
     - la excepción guardada en `hangfire` no tiene el mensaje original.
   - KAN-436.
4. **B4 · El tablero `/ops/hangfire` (R: permisos y aislamiento).**
   - **`OpsDashboardGate`** es un middleware en la rama `/ops`, después de la autenticación; sus pedidos no pasan por cuotas, aceptación legal ni módulos. Hace, en orden:
     1. si el host no es exactamente el del origen público (`IPublicOrigin`), 404;
     2. autentica `PlatformScheme`; sin la cookie o sin una sesión vigente (`FindValidSessionAsync` con `mt_session_id`), 302 a `/plataforma`;
     3. lee `platform.audit.read` en vivo con `IPlatformPermissionService`; sin él, 404;
     4. un `POST` sin el `Origin` del origen público, 404.
   - **El filtro del tablero** (`IDashboardAsyncAuthorizationFilter`) deja pasar solo lo que aprobó el gate.
   - **`DashboardOptions`:** `IsReadOnlyFunc` siempre verdadero, `AppPath = "/plataforma"`, `DisplayStorageConnectionString = false` y la antifalsificación activa. La CSP no cambia.
   - Copia: `PlatformFactorCookie.cs` (`IsMainHost` y `HasPublicOrigin`) y `OpenIdPrincipalFactory.cs:30-36` (la sesión).
   - Tests: `OpsDashboardTests`:
     - un operador con el permiso, 200;
     - sin el permiso, 404, también si se lo sacan con la sesión abierta;
     - una cuenta de empresa o una sesión vencida, 302;
     - el subdominio de una organización, 404;
     - un `POST` sin `Origin` o con otro, 404;
     - «Trigger» y «Delete» no corren nada, porque es de solo lectura;
     - la página no muestra la cadena de conexión.
   - KAN-437.
5. **B5 · El esquema y el transporte de Wolverine (R: datos).**
   - **`QueuesRegistration`:**
     - `AddWolverine`, con `DisableConventionalDiscovery()`, persistencia y transporte PostgreSQL sobre `DatabaseConnections.Messaging` y el esquema `messaging`;
     - la cola `work` con `EnableQueueNotifications()`, `AutoCreate.None` y los intervalos y el `OutboxStaleTime` de `QueueOptions`;
     - `TypeLoadMode` de las opciones;
     - `DurabilityMode.Solo` en `Testing` y `Balanced` en lo demás.
   - **Dónde corre:** no corre con `GetDocument.Insider`; el export de `openapi.json` sigue sin conexiones. `ApiFactory` ya no borra el servicio de Wolverine, así cada fábrica lo levanta.
   - **La migración `<fecha>_MessagingSchema.cs`:** el DDL que da `db-dump` de la versión fijada, como SQL, más los `GRANT` a `mt_app` de la 0076 §2. Anota la excepción de la 0060 que no hace falta, porque solo agrega.
     - Las 11 tablas `wolverine_*` son las de la librería, con las columnas que fija `db-dump`: la spec no las repite y `MessagingSchemaDriftTests` las controla. Se suma `expires`, con su índice, en la cola de muertos, para que venza a los `Queues:DeadLetterRetentionDays`.
     - El Down se niega si queda un sobre, y `MessagingSchemaMigrationTests` lo prueba de ida y vuelta.
   - **La telemetría:** `AddSource` y `AddMeter` de Wolverine en `ServiceDefaults/Extensions.cs`, sin etiquetas de organización. Los logs de `Wolverine` y `Hangfire`, en `Warning`.
   - Copia: la migración `20260929172034_IdentityRlsAndGrants.cs`, para los `GRANT` en SQL.
   - Tests:
     - `MessagingSchemaDriftTests`, con el `db-assert` de la librería contra la base migrada;
     - `BackgroundSchemaGrantsTests` suma `messaging`;
     - `MessagingCodegenTests`, que compila el código de todos los adaptadores registrados;
     - `MetricTagsTests` y `ApplicationPackagesTests` siguen en verde.
   - KAN-439.
6. **B6 · El outbox en la unidad de trabajo (R: datos).**
   - **`WolverineMessageQueue`** (scoped) es el `IMessageQueue`:
     - si no hay una transacción de `UnitOfWork` en curso, lanza `InvalidOperationException`;
     - con ella, alista el outbox de Wolverine en el `ApplicationDbContext` y su transacción, y guarda el sobre en la misma transacción;
     - registra en `IAfterCommit` el despacho, que corre con un token propio con plazo, no con el del pedido;
     - lo que quedó en memoria de una transacción revertida se descarta antes de alistar la siguiente.
   - `SaveChangesAndFlushMessagesAsync`, `[Transactional]`, `AutoApplyTransactions` y `AddDbContextWithWolverineIntegration` van a `BannedSymbols.txt`.
   - Copia: `AfterCommitInterceptor.cs` y el uso de `IAfterCommit` en el código de hoy.
   - Tests: `MessageQueueOutboxTests`, con un mensaje y un consumidor de test:
     - con el commit, el consumidor lo recibe por el aviso, en menos de 2 s, lejos del sondeo de 30 s;
     - con el rollback, no hay fila ni consumo;
     - un rollback y después un commit en el mismo scope: sale solo el segundo;
     - fuera de una unidad de trabajo, lanza;
     - sin el despacho, porque la copia se cayó después del commit, lo recupera el agente de durabilidad, con el `OutboxStaleTime` del test.

     `TransactionBoundaryTests` y `UnitOfWorkTests` siguen en verde.
   - KAN-439.
7. **B7 · El consumidor y su ejecutor (R: aislamiento: trabajos de fondo y cifrado).**
   - **`QueuesRegistration`** lee todos los `IQueuedMessageContributor`:
     - registra el tipo con su identidad;
     - lo manda a `work`;
     - le pone su política de reintentos con las esperas declaradas;
     - incluye un `QueuedMessageConsumerAdapter<T>` por mensaje (K0).
   - **`QueuedMessageRunner`** hace lo de la 0076 §4:
     - abre un scope propio y entra con `ITenantScope.Enter(TenantId)` antes de abrir una conexión;
     - con `RequiresKeyRing`, si una `IKeyRingReadiness` dice que no, vuelve a agendar el mensaje 30 s después sin gastar un intento;
     - resuelve `IQueuedMessageConsumer<T>`;
     - un `Result` fallido se registra y termina;
     - una excepción se registra con `ExceptionLog` y se relanza como `QueuedMessageFailedException`, con la identidad y el tipo de la falla;
     - en el último intento, llama a `GiveUpAsync` en un scope propio antes de relanzar.
   - **`QueuedMessageMissingHandler`** vuelve a agendar un tipo desconocido cada 5 min, hasta una hora, y después lo deja ir a la cola de muertos.
   - **Los logs** van con `[LoggerMessage]`: la identidad, el intento y la organización como id, nunca el contenido.
   - Copia: `TenantJobRunner.cs` y `OutboxDispatcherScopeTests` (el anillo de claves).
   - Tests:
     - `QueuedMessageRunnerTests`, de integración, con mensajes de test:
       - el de la organización A ve solo lo de A bajo RLS, y el de `TenantId` nulo es de Plataforma;
       - sin el anillo de claves, se vuelve a agendar sin gastar el intento, y corre cuando el anillo está;
       - el `Result` fallido no se reintenta;
       - la excepción se reintenta con las esperas, cortas en el test, y llega saneada a la cola de muertos;
       - `GiveUpAsync` corre una vez;
       - el tipo desconocido se vuelve a agendar y después muere.
     - `QueuedMessageShapeTests`:
       - cada `IQueuedMessage` de los ensamblados tiene solo `Guid`, `Guid?`, enums, números, `bool`, `DateTime` y `IReadOnlyList<Guid>`;
       - cada identidad es única y tiene la forma de K1;
       - cada definición tiene su consumidor en DI.
   - KAN-439.

**Texto para el chat del Back**

```text
Leé AGENTS.md, este plan, la ADR 0076, la §0 de .local/antigravity/revision/migracion-mensajeria-y-trabajos.md y las fichas que nombra cada tarea, más docs/rules/trabajos-de-fondo.md cuando K1 la deje. Después de K1, hacé B1 a B7 en orden, con la copia y los tests de cada una; cada tarea suma su test a «Lo verifica» de la ficha y su archivo a «Copiá de». Paquetes solo en Infrastructure y Api; nada estático de Hangfire; ningún PeriodicWorker nuevo; nada de Wolverine o Hangfire en Application. No toques el front ni edites la tabla de estado. Reglas: las de «Forma de trabajo» de este plan.
```

## Front

1. **F1 · `/ops` en el proxy.**
   - `vite.config.ts` suma `"/ops": backend` a `backendProxy`, en los dos modos, con `changeOrigin: false` como los demás. Así el `Host` que ve la Api es el del origen público.
   - Test: `src/test/proxy-prefixes.test.ts` suma `/ops` a la lista de los dos modos.
   - Espera a K1.
   - KAN-438.

**Texto para el chat del Front**

```text
Leé AGENTS.md del front y este plan (../ArquitecturaBaseMutitenant/docs/plans/2026-12-07-base-wolverine-hangfire.md). Esperá K1 y hacé F1: /ops en backendProxy de vite.config.ts, en los dos modos, con su caso en src/test/proxy-prefixes.test.ts. Nada más. Reglas: las de «Forma de trabajo» de este plan.
```

## IA, reportes y MCP de la etapa

Ninguna acción, lectura ni reporte: la base no tiene pantallas ni datos de negocio. El tablero no se expone por MCP.

## Revisión y cierre

Sin tareas: los hace el conductor ([conducir una etapa](../guides/conducir-una-etapa.md)).

**La revisión suma a su lista:**
- **Lo que se rompe:**
  - un mensaje que sale sin commit, o que no sale con él;
  - un trabajo que corre dos veces o se superpone;
  - una copia vieja que pierde un mensaje nuevo.
- **Entradas hostiles:**
  - el tablero desde un subdominio, desde otro origen o sin el permiso;
  - un texto con datos personales en un mensaje o en una excepción guardada.
- **Volumen:**
  - las consultas por minuto de las dos librerías en reposo, con los intervalos de la 0076 §6;
  - el pool de 5 de la app, con pedidos en paralelo;
  - lo que queda guardado en `hangfire` y en la cola de muertos.
- **Aislamiento:**
  - el consumidor de una organización que lee otra;
  - un `ITenantScope` que sigue abierto después del mensaje;
  - lo estático de Hangfire entre fábricas.

**El cierre suma a la documentación:**
- `docs/architecture/backend.md`: una sección «Trabajos de fondo», con el ejemplo de un mensaje y de un trabajo, y el presupuesto de conexiones;
- [`docs/architecture/estandares.md`](../architecture/estandares.md): la P19 queda definida;
- el `AGENTS.md` de Infrastructure: «Copiá de» pasa al adaptador y a un trabajo de la base, con los archivos que dejó B3 y B7;
- `docs/operations/`: el tablero, cómo se entra y qué mirar;
- [configuración](../operations/configuracion.md): las secciones `Database:Pools`, `Queues` y `ScheduledJobs`.

**Lo que queda para la E10:**
- `codegen write` en el paso de imagen;
- el instalador de Hangfire y la migración de `messaging`, en el paso de migraciones;
- el número final de conexiones y de copias (B7 de la E10).

## Verificación de la etapa

Corre sobre una copia del corte, mientras se programa la E18 (`verificar-etapa.js`). No hay pantallas nuevas, así que no hay galería ni pasos de recorrido.

- **El contrato:** `openapi.json` sin cambios.
- **El E2E real:** el de hoy sigue en verde, con Wolverine levantado en `Testing`.
- **El tablero,** con la app levantada en Development y en el Chrome del usuario (lo hace el agente):
  - un operador con `platform.audit.read` entra a `https://localtest.me:5174/ops/hangfire` (el host exacto del origen público; en otro host da 404) y ve «Servers» con su copia y «Recurring jobs» vacío;
  - una cuenta de empresa va a `/plataforma`;
  - un operador sin el permiso ve el 404.
- **En reposo, 10 minutos** con `pg_stat_statements`:
  - las consultas por minuto de `messaging` y de `hangfire` se anotan en la tabla del cierre, sin umbral, porque lo fija la E10 B7;
  - un mensaje de test llega en menos de 200 ms desde el commit.
- **Dos copias de verdad** van en la I1 de la E10, con el despliegue: acá las cubren `ScheduledJobClusterTests` y el modo `Solo` de los tests.

## Relación con otras etapas

**Usa de las anteriores:**
- `UnitOfWork`, `IAfterCommit`, `TenantJobRunner`, `ITenantScope`, `IKeyRingReadiness` y `ExceptionLog`;
- la sesión de Plataforma (E9), con `PlatformFactorCookie` y `platform.audit.read`;
- `DatabaseBootstrapExtensions` y `RuntimeRoleValidator`.

**Deja para las siguientes:**
- **E18:**
  - `IMessageQueue`, `IQueuedMessage`, `IQueuedMessageConsumer<T>`, `IQueuedMessageContributor`, `QueuedMessageDefinition` (con `DoublingDelays`) e `IScheduledJob` con `AddScheduledJob<T>()`;
  - los usa para `DeleteStoredFiles`, `DownloadChatMedia`, el reenvío de la 300 y `StoredFileSafetyNetJob`;
  - su K0 confirma estos nombres.
- **KAN-398:** migrar los 23 `PeriodicWorker`, y decidir si mudan el outbox de correo y WhatsApp y la entrada de WhatsApp (KAN-422).
- **E10:** el paso de imagen, el de migraciones y el presupuesto final de conexiones.

## Cambios al contrato

- **K0 · Versiones con dos semanas cumplidas y compilador de código generado:** `WolverineFx`, `WolverineFx.Postgresql` y `WolverineFx.EntityFrameworkCore` `6.67.1` se publicaron el 2026-12-06 (menos de dos semanas), así que se fija **`6.65.1`** (publicada el 2026-11-23, última de la serie 6 con dos semanas cumplidas), junto con **`JasperFx.RuntimeCompiler` `5.1.0`** (publicada el 2026-11-05, MIT, serie 2.x de `JasperFx`) en Infrastructure/Api porque `WolverineFx 6.x` separó Roslyn de su paquete principal y `TypeLoadMode.Dynamic` requiere `AddRuntimeCompilation()`.
- **K0 · APIs verificadas de Wolverine y Hangfire:** (a) `Discovery.IncludeType(typeof(QueuedMessageConsumerAdapter<>).MakeGenericType(type))` admite el genérico cerrado sin clase derivada por mensaje si `QueuedMessageConsumerAdapter<T>` expone `HandleAsync` de instancia sin constructor primario (cumpliendo además `CA1000`, y `AssertAllGeneratedCodeCanCompile()` corre sobre un `IHost` dedicado en `MessagingCodegenTests`), mientras que `WolverineMessageNaming.InsertFirst<QueuedMessageTypeNaming>()` (`IMessageTypeNaming`) fija la identidad estable `<área>.<qué>` en `Envelope.MessageType` y en `HandlerGraph` sin atributos de Wolverine en `Application`; (b) el `Meter` de Wolverine se publica como `"Wolverine:" + ServiceName` (`"Wolverine:ArquitecturaBaseMultitenant"`); (c) en Hangfire `1.8.25`, `IDashboardAsyncAuthorizationFilter` se registra en `DashboardOptions.AsyncAuthorization` dejando `Authorization = []`.
- **K1 · Espera transaccional en `IMessageQueue`:** se agrega la sobrecarga `SendAsync<TMessage>(TMessage message, TimeSpan delay, CancellationToken cancellationToken)` para que E18 B16 (`ResendLostFlowReply`) pueda agendar con espera dentro de la `UnitOfWork` sin ampliar el puerto después.
- **B2 · Transitiva fijada por seguridad:** `Hangfire.Core 1.8.25` declara `Newtonsoft.Json >= 11.0.1` (`GHSA-5crp-9r3c-p9vr`, `NU1903`), así que se fija `Newtonsoft.Json` `13.0.4` en el grupo «Transitivas fijadas por seguridad» de `Directory.Packages.props`.

## Para decidir

Nada abierto.

- **D1 · El tablero, ¿de solo lectura o con botones?** Lo decidió el usuario el 2026-12-07: **de solo lectura**. Un operador ve los trabajos, sus fallas y los servidores, pero no dispara, reencola ni borra nada. Los botones de KAN-437 (`platform.settings.manage`, el segundo factor de los últimos 10 minutos y un `SecurityEvent`) quedan fuera, porque hoy el tablero no tiene cómo pedir ese factor. Si alguna vez hacen falta, van en una decisión aparte.
