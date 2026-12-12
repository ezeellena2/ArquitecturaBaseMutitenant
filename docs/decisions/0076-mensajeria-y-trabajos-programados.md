# ADR 0076 · Mensajería con Wolverine y trabajos programados con Hangfire

**Estado:** aceptada el 2026-12-07. Es la decisión 310 de la [hoja de ruta de formularios](../plans/2026-10-12-formularios-dinamicos-hoja-de-ruta.md), que tomó el usuario ese día, puesta en reglas. La programó la base de mensajería y trabajos programados (KAN-436 a KAN-439), con el código listo el 2026-12-07 ([abajo](#el-código-listo-de-la-base)), antes de la E18, que nace sobre ella y sobre la [0075](0075-archivos-en-el-nucleo.md). Los 23 `PeriodicWorker` los migró la épica KAN-398, con el código listo el 2026-12-08 ([abajo](#el-código-listo-de-la-migración-kan-398)). Precisa, sin cambiarlas, la [0060](0060-dos-versiones-conviven.md) (§8) y la [0066](0066-lo-que-no-se-sabe-si-salio.md) (su punto 8), y precisa la regla de [concurrencia](../rules/concurrencia.md) sobre los trabajos de fondo. La [0080](0080-turno-por-organizacion-en-las-colas.md) precisa su §4 (2026-12-12): lo que una organización puede mandar en ráfaga se encola como un turno por organización.

## Contexto

- Hoy cada trabajo de fondo es un `PeriodicWorker`, y ya hay 23. Cada uno consulta la base sin parar y, para correr una vez entre las copias, se arma su propia reserva: un lease, `FOR UPDATE SKIP LOCKED`, columnas de turno y de reintento o un lugar de `IExclusiveSlots`. La regla de concurrencia decía que `PeriodicWorker` sumaría el lease en la E10, pero eso no llegó a programarse.
- La E18 necesitaba tres cosas más de ese estilo: bajar de Meta lo que llega al chat, con reintentos durante un día; borrar los archivos liberados, y una red de seguridad que corra cada hora. El usuario decidió (310) dejar de programar colas a mano: lo que dispara un hecho va en una cola con librería, y lo que corre por reloj, en un programador con librería.
- La revisión de Antigravity (`.local/antigravity/revision/migracion-mensajeria-y-trabajos.md`, cuya §0 es la que manda) comparó las opciones y midió lo que cuesta cada una sobre PostgreSQL. Quartz quedó descartado. Ese informe fija los intervalos, el presupuesto de conexiones, las tablas fuera del modelo de EF y la seguridad del tablero.
- La base corre con RLS forzado y dos roles: `mt_owner`, dueño de todo, y `mt_app`, el de ejecución, sin `CREATE` y sin ser dueño de nada. Además, en cada despliegue conviven dos versiones (0060).

## Decisión

### 1. Qué va a cada librería

- **Lo que dispara un hecho va en un mensaje de Wolverine.** Quien lo causa lo encola en su misma unidad de trabajo (§3), y un consumidor lo procesa con su política de reintentos (§4). Ejemplos: borrar los archivos liberados o bajar de Meta un archivo del chat.
- **Lo que corre por reloj va en un trabajo recurrente de Hangfire.** Corre una sola vez entre las copias y nunca se superpone consigo mismo (§5). Ejemplos: la red de seguridad de los archivos (0075 §7) o, con KAN-398, los vencimientos y las limpiezas.
- **No se cruzan.** Lo que sale de un hecho no se encola en Hangfire (`BackgroundJob.Enqueue`), y lo recurrente no se arma con mensajes agendados de Wolverine.
- **No hay ningún `PeriodicWorker`.** KAN-398 migró los 23 y borró la clase; `BackgroundExecutionArchitectureTests` impide que vuelva.
- **Lo que no cambia:**
  - el outbox de los mensajes a personas (correo y WhatsApp, `OutboxMessage`) y su estado `Uncertain` (0066): KAN-398 decide si se mudan y cuándo;
  - el SSE del Asistente.
- **Las dos librerías corren en la misma Api.** No hay un proceso aparte: cada copia es servidor de Hangfire y nodo de Wolverine.

### 2. Sus tablas, en esquemas propios y sin permisos de más

- **Dos esquemas:** Wolverine guarda sus tablas en `messaging` y Hangfire, en `hangfire`. Los dos y todas sus tablas son de `mt_owner`.
- **`mt_app` recibe permisos uno por uno:** `USAGE` en cada esquema, `SELECT`, `INSERT`, `UPDATE` y `DELETE` en cada tabla, y `USAGE`, `SELECT` y `UPDATE` en cada secuencia. No hay permisos por defecto (`pg_default_acl` sigue en 0).
- **Ninguna de esas tablas entra al modelo de EF ni a `Schemas.All`.** No llevan RLS, porque un mensaje no guarda datos de nadie (§4).
- **Cómo se crean:**
  - **Wolverine:** su DDL se saca con la herramienta de la librería (`db-dump`) y va en una migración de EF, que corre como `mt_owner` con las demás. Wolverine arranca con `AutoCreate.None`. `MessagingSchemaDriftTests` usa el mismo comparador de esquema que `db-assert` y agrega a la expectativa el índice parcial de `failed_at` que usa el chequeo de salud de KAN-428. Una versión nueva del paquete que cambie las tablas hace fallar esa comparación.
  - **Hangfire:** su instalador (`PostgreSqlObjectsInstaller`) corre como `mt_owner` donde hoy corren las migraciones, en el arranque de Development y en el paso de migraciones del despliegue, y después aplica los permisos. Hangfire arranca con `PrepareSchemaIfNecessary = false`.

### 3. El outbox, en la transacción de la unidad de trabajo

- **Un solo puerto en Application:** `IMessageQueue.SendAsync(mensaje, ct)`. Se llama solo dentro de `ExecuteInTransactionAsync`; fuera de una transacción, lanza.
- **Cómo funciona:** la implementación alista el outbox de Wolverine en la conexión y la transacción de la unidad de trabajo. El mensaje se guarda con el commit, o desaparece con el rollback.
  - Después del commit, `IAfterCommit` lo despacha con un token propio, que no es el del pedido.
  - Si la copia se cae antes, el agente de durabilidad lo recupera pasado `OutboxStaleTime` (1 min).
  - Lo que quedó pendiente de una transacción revertida no sale con la siguiente.
- **Solo para su alcance:** `SendAsync` exige que el `TenantId` del mensaje coincida con el del scope activo (`null` en Plataforma y el de la organización dentro de ella); uno de otra organización o `null` desde una organización lanza. Plataforma encola para una organización solo dentro de `ITenantScope.Enter` (regla 5 de `AGENTS.md`), una ingesta de sistema sin usuario ni alcance activo (como un webhook multi-organización firmado) solo puede encolar definiciones que declaren `allowsSystemRouting: true`, y las señales o mensajes globales de infraestructura declarados con `runsAsPlatform: true` llevan siempre `TenantId` nulo y se encolan desde cualquier alcance (una organización, Plataforma, un pedido anónimo o una ingesta de sistema).
- **Prohibido:** `SaveChangesAndFlushMessagesAsync`, `[Transactional]`, `AutoApplyTransactions()` y `AddDbContextWithWolverineIntegration`. Este último mapea las tablas de Wolverine en EF.
- La forma de guardar sigue siendo una sola ([guardado](../rules/guardado.md)): la unidad de trabajo guarda y confirma, y nadie más.

### 4. El mensaje y su consumidor

- **El mensaje** implementa `IQueuedMessage`, que tiene `Guid? TenantId`; el valor nulo es Plataforma.
  - Lleva solo ids, enums, números, booleanos, fechas UTC y listas de ids. Nunca un texto, un nombre, un correo ni un teléfono: el sobre queda en `messaging` sin cifrar y sin RLS. El consumidor lee el resto de la base.
  - Tiene una identidad estable, por ejemplo `files.delete-stored-files`. Esa identidad nunca cambia, aunque cambie la clase.
- **El consumidor es un servicio de Application** que implementa `IQueuedMessageConsumer<TMensaje>`, con sus reglas, su unidad de trabajo y su `OperationLog`. Wolverine lo llama por un adaptador genérico de Infrastructure, y no se usa el descubrimiento por convención de Wolverine (`DisableConventionalDiscovery()`). No es un handler en el sentido de la regla 1 de `AGENTS.md`: no hay CQRS ni mediador, y Application no ve Wolverine.
- **Cada mensaje se declara una vez,** con su contribuidor: el tipo, la identidad, el consumidor, las esperas de sus reintentos, si necesita el anillo de claves, si corre como Plataforma (`runsAsPlatform`) y su cola (`work` por defecto, o la cola dedicada de su módulo).
- **Un solo ejecutor corre a todos los consumidores.** Es la pieza que copia a `TenantJobRunner`:
  - abre un scope propio y entra a la organización del mensaje con `ITenantScope.Enter` antes de abrir una conexión; si la definición declara `runsAsPlatform: true`, rechaza cualquier `TenantId` no nulo y corre sin organización activa, para que el consumidor entre por `TenantJobRunner` o por el `IExecutionActorScope` de la fila;
  - si el mensaje necesita el anillo de claves y una `IKeyRingReadiness` dice que no, lo vuelve a agendar sin gastar un intento ([concurrencia](../rules/concurrencia.md), 0064 §11);
  - si el consumidor devuelve un `Result` fallido, lo registra y lo da por terminado: no se reintenta lo que las reglas no permiten;
  - si el consumidor lanza, registra la falla con `ExceptionLog` y relanza una excepción saneada, con el tipo de la falla y la identidad del mensaje. Wolverine guarda el mensaje de la excepción en sus tablas, y el de un proveedor puede traer datos de una persona;
  - en el último intento, antes de que el mensaje vaya a la cola de muertos de Wolverine, llama al aviso de abandono del consumidor, que es optativo. Con él, la E18 marca `Failed`.
- **Los reintentos son de Wolverine,** con las esperas que declara el mensaje. Por ejemplo, la 0075 §8 empieza en 30 s, duplica la espera cada vez, llega hasta una hora y suma hasta cumplir el día.
- **La entrega es «al menos una vez»:** si la copia se cae después del commit del consumidor y antes de que Wolverine marque el sobre, el mensaje vuelve a correr. El consumidor es idempotente: mira el estado antes de actuar. Un efecto externo que no se sabe si salió (0066) se registra y devuelve un `Result` fallido, sin relanzar.
- **La cola de muertos vence** a los 14 días (`Queues:DeadLetterRetentionDays`): el agente de durabilidad de Wolverine borra lo vencido, con la columna `expires` y su índice en la migración.
- **La cola general es `work`, y el trabajo largo usa colas dedicadas por módulo (`assistant` y `forms`),** todas sobre el transporte PostgreSQL de Wolverine. El despertar es por `LISTEN/NOTIFY` (`EnableQueueNotifications()`), con una sola conexión que escucha todas las colas del transporte en cada copia. Cada oyente fija su paralelismo (`Queues:WorkParallelMessages = 4` en `work`, `Assistant:TurnsPerCopy` en `assistant` y `1` en `forms`) y limita cuántos sobres reclama por vez para que una copia ocupada no retenga turnos o publicaciones que otra copia libre podría tomar.

### 5. El trabajo recurrente

- **Cada trabajo es una clase de Infrastructure que implementa `IScheduledJob`.** Tiene un `Id` estable y un cron en UTC, y se registra con `AddScheduledJob<T>()`. Si recorre organizaciones, usa `TenantJobRunner`.
- **Hangfire guarda siempre el mismo método:** `ScheduledJobDispatcher.RunAsync(id, ct)`. La clase del trabajo no queda guardada en sus tablas. Ese despachador no cambia de nombre nunca (0060).
  - Si una copia recibe un id que no conoce, lo registra y lo saltea sin fallar. Pasa durante un despliegue, cuando una copia vieja recibe un trabajo nuevo, y así se cumple que un recurrente nuevo corra solo en las copias nuevas.
- **Al arrancar y al apagarse, cada copia sincroniza el catálogo:** agrega o actualiza los trabajos declarados y borra con `RemoveIfExists` solo los que ya no declara ninguna copia viva en Hangfire, así una copia saliente que reinicia o autoescala durante un despliegue no borra un recurrente nuevo de la versión entrante, y una vuelta atrás vuelve a poner lo suyo en cuanto se apaga la revisión nueva.
- **No se superpone:** el filtro propio `SkipWhenRunning` toma, sin esperar, un advisory lock de sesión de PostgreSQL por cada id (`ScheduledJobLocks`), en una conexión propia sin pool. Si el trabajo ya está corriendo, la vez nueva termina salteada, sin fallar. Reemplaza a `[DisableConcurrentExecution]`, que espera y ocupa un worker.
  - **No usa el lock distribuido de Hangfire:** vence a los 10 min si nadie lo renueva, y otra copia entraba con la corrida larga todavía viva; además ocupa una conexión del pool de Hangfire mientras dura, y con los 2 workers corriendo, el pool quedaba sin lugar para el latido y la cola.
  - El advisory lock dura lo que dure la corrida; si la copia se cae o la sesión del lock se corta a mitad de ejecución, PostgreSQL lo suelta y el vigía de `ScheduledJobLocks` cancela el token del trabajo en curso (lo nota en hasta 5 s) para que no siga corriendo a la par de otra copia. Es una cancelación cooperativa: el trabajo tiene que pasar ese token a lo que hace.
  - Hangfire corre con `UseSlidingInvisibilityTimeout`: sin eso, una corrida de más de 30 min vuelve a la cola y otro worker la toma.
- **Sin reintentos automáticos** (`AutomaticRetry` en 0): el reintento es la vez siguiente. Una falla (también al abrir el lock) se registra y se relanza saneada, como en §4, y vence a los 14 días (`ScheduledJobs:FailedRetentionDays`) para que `hangfire.job` no crezca sin límite con el tablero en solo lectura.
- **Hangfire tiene sus usos acotados:** no hay `BackgroundJob.Enqueue`, ni trabajos con argumentos propios, ni `[DisableConcurrentExecution]`.

### 6. Los intervalos y las conexiones

- **Wolverine:**
  - el sondeo de respaldo de las colas, 30 s, porque lo normal es el aviso;
  - lo agendado, 5 s por defecto (1 s solo donde se agendan esperas cortas);
  - las métricas, la salud y los huérfanos, 60 s y 30 s.
- **Hangfire:**
  - 2 workers por copia;
  - la cola, cada 30 s;
  - lo agendado, cada 15 s;
  - el latido, la cancelación y el plazo del servidor: 30 s, 30 s y 5 min;
  - sin sondeo largo.
- **Las conexiones,** por copia y con tope propio cada una, salen de una sola pieza que arma cada cadena:

  | Uso | Tope |
  | --- | --- |
  | La app (EF, idempotencia, barrera de formularios y outbox) | 10 |
  | Lecturas en scope propio de `SharedCache` (`mt-cache`) | 4 |
  | Wolverine (`LISTEN`, lock de liderazgo y las colas `work`, `assistant` y `forms`) | 4 |
  | Hangfire | 2 |
  | La salud | 1 |
  | Los locks de los trabajos recurrentes, sin pool (§5) | uno por worker de Hangfire |
  | **Total con pool** | **21** |

  - **`ScheduledJobs:WorkerCount` queda en 2 y `App = 10` alcanza (KAN-398):** de los 22 recurrentes, 8 son por minuto y en reposo hacen una sola consulta corta (< 100 ms); los horarios caen en minutos distintos y los diarios entre las 03:10 y las 03:45 UTC, de modo que un trabajo largo ocupa a lo sumo un worker y el otro atiende los cortos. Con los 23 `PeriodicWorker` retirados, piden conexión de `App` a lo sumo 11 ejecuciones concurrentes de fondo (2 trabajos recurrentes, 4 consumidores de `work`, 4 turnos de `assistant` y 1 publicación de `forms`), solo mientras dura cada sentencia.
  - **La caché lee en su propio pool (`Cache = 4`),** separado de `App = 10`: un pedido que dentro de `UnitOfWork` lee generaciones o llena un miss en un scope propio de `SharedCache` no compite por las conexiones retenidas por las transacciones abiertas (`WhatsAppWebhookConcurrencyTests`), y con varias copias durante un despliegue (0060) el techo por copia queda acotado a 23 conexiones en vez de superar el `max_connections` por defecto de PostgreSQL.
  - Un tope no es un uso: cada pool abre lo que necesita. El número final de conexiones y de copias lo fija la E10 B7 con el presupuesto de la nube.

### 7. El tablero `/ops/hangfire`

- **Dónde se monta:** en la Api, en `/ops/hangfire`. `/ops` entra a los prefijos del back y al proxy de Vite.
- **Quién lo ve:**
  - responde solo en el host exacto del origen público; en cualquier otro host, incluido un subdominio de una organización, da 404;
  - pide la cookie de Plataforma y una sesión de Plataforma vigente (`FindValidSessionAsync`, como `OpenIdPrincipalFactory`), y el permiso `platform.audit.read`, que se lee en vivo en cada pedido;
  - sin sesión, redirige a `/plataforma`; sin el permiso, da 404.
- **Un `POST`** necesita el `Origin` del origen público, además de la antifalsificación.
- **No pasa nada más:** la CSP no se abre, el tablero no gasta cuota y no muestra la cadena de conexión.
- **Está en inglés,** porque es la herramienta de operación de la librería. Es una excepción, acotada, a la regla de textos.
- **El tablero es de solo lectura** (decisión del usuario del 2026-12-07): no tiene «Trigger», «Requeue» ni «Delete». Sus acciones piden un segundo factor reciente y un `SecurityEvent`, y la cookie de Plataforma no tiene hoy cómo pedir ese factor fuera de una acción de la pantalla. Si alguna vez hace falta, va en una decisión aparte.

### 8. Dos versiones conviven

- **Un mensaje** se cambia solo agregando campos optativos, y su identidad nunca se reusa.
- **Un tipo de mensaje nuevo que llega a una copia vieja** no se descarta. Un `IMissingHandler` lo vuelve a agendar cada 5 min, hasta una hora, y recién ahí va a la cola de muertos.
- **Un trabajo recurrente nuevo** se agrega al arrancar la versión nueva, y las copias viejas lo saltean (§5).
- **Las tablas de las librerías** cambian solo con una versión nueva del paquete, que pasa por la migración (Wolverine) o por el instalador (Hangfire). El test de §2 la frena si cambia algo sin migrar.

### 9. Los paquetes y la telemetría

- **Los paquetes:** WolverineFx, WolverineFx.Postgresql y WolverineFx.EntityFrameworkCore, la versión 6.67.1 o la última con al menos dos semanas; Hangfire.Core y Hangfire.AspNetCore 1.8.25, y Hangfire.PostgreSql 1.21.1.
  - Van solo en Infrastructure y Api (`ApplicationPackagesTests`), con la versión en `Directory.Packages.props`.
  - Las licencias: MIT para Wolverine y LGPLv3 para Hangfire, que se usa como biblioteca, sin modificarla.
- **El código que genera Wolverine:**
  - en Development y Testing es `TypeLoadMode.Dynamic`;
  - en la imagen del despliegue es `Static`, con `codegen write` al armarla, en el paso de imagen de la E10;
  - ese código no entra al repo.
- **La telemetría:** el `AddSource` y el `AddMeter` de Wolverine van sin etiquetas de organización. No se usa nunca el `TenantId` del sobre de Wolverine (`MetricTagsTests`). Los logs de las dos librerías quedan en `Warning`.

## Lo que deja abierto

- **KAN-422 decidido en KAN-398:** el outbox de correo y WhatsApp (`OutboxMessage`) y la entrada de WhatsApp conservan sus tablas, sus estados (incluido `Uncertain`, 0066) y su reclamo por fila, y pasan de sondeo a drenaje por señal `runsAsPlatform` en `work` (`DrainOutbox` y `DrainWhatsAppInbound`) con compuerta por copia (`DrainGate`), corte a los 30 s y trabajo de rescate por minuto.
- El número final de conexiones y de copias, en la E10 B7.
- Las acciones del tablero (§7), si alguna vez hacen falta.
- Un vigía de la cola de muertos y de los trabajos que fallan: hasta KAN-398, las métricas de Wolverine y el tablero alcanzan.

## Alternativas descartadas

- **Quartz.NET:** no tiene tablero, y su clúster sobre PostgreSQL pide sus propias tablas y locks sin dar nada que Hangfire no dé (310).
- **Seguir con `PeriodicWorker` y sumarle el lease:** es código propio que consulta sin parar y que cada caso nuevo vuelve a armar.
- **Hangfire para todo, también lo que dispara un hecho:** no se alista en la transacción de EF. Un trabajo encolado antes del commit puede correr sobre datos que todavía no existen, y uno encolado después se pierde si la copia se cae.
- **Wolverine para todo, también lo recurrente:** sus mensajes agendados no tienen catálogo, ni tablero, ni el «saltear si ya corre».
- **`AddDbContextWithWolverineIntegration` y `SaveChangesAndFlushMessagesAsync`:** meten las tablas de la librería en el modelo y abren un segundo camino de guardado.
- **Mapear las tablas en EF, o que las cree la librería al arrancar:** `mt_app` no puede crear nada, y el modelo quedaría atado a la versión del paquete.
- **El tablero en el front o en un host aparte:** duplica la sesión de Plataforma o pide otra puerta. Montado en la Api, usa la cookie, la sesión y el permiso que ya existen.
- **Las acciones del tablero en esta base:** no hay cómo pedir el segundo factor desde ahí (§7).

## Consecuencias

- **Lo de fondo que llega se programa igual en todos lados:** un mensaje, un contribuidor y un consumidor que es un servicio, o un `IScheduledJob`. No hay más columnas de turno o de reintento, ni reservas propias.
- **La E18 nace sobre esto:** `DeleteStoredFiles`, `DownloadChatMedia`, el reenvío de la 300 y `StoredFileSafetyNetJob`.
- **Hay dos esquemas más:** sus tablas no tienen RLS, y por eso lo que guardan tiene que ser solo ids (§4). La ficha `docs/rules/trabajos-de-fondo.md`, que crea el plan de la base, lo dice como regla, y un test lo controla.
- **La Api gasta más conexiones por copia** y tiene un proceso más en cada arranque, el instalador de Hangfire. El presupuesto queda escrito.
- **Los tests de integración** levantan Wolverine en cada fábrica; el servidor de Hangfire no corre en Testing, y sus tests arman sus propios servidores.

## Verificación

- `ConnectionBudgetTests`: los topes de §6, la conexión sin pool de los locks y que cada opción se registre una vez.
- `BackgroundSchemaGrantsTests`: el dueño, los permisos y que no haya permisos por defecto en `messaging` y `hangfire`.
- `MessagingSchemaDriftTests`: la base contra lo que espera Wolverine.
- `MessagingSchemaMigrationTests`: la migración de `messaging` va y vuelve, y su Down se niega con un sobre guardado.
- `ScheduledJobClusterTests`: dos servidores corren cada trabajo una vez, el segundo se saltea y un id desconocido no falla; una corrida más larga que el lock de Hangfire sigue salteando la siguiente, y las corridas de todos los workers no ocupan el pool de Hangfire.
- `OpsDashboardTests`: el host, la sesión, el permiso, el 404, la redirección, que sea de solo lectura y el `Origin`.
- `MessageQueueOutboxTests`: llega por el aviso, sin esperar el sondeo (los 200 ms se miden en la verificación), desaparece con el rollback y no sale con la transacción siguiente, y se recupera después de una caída.
- `QueuedMessageRunnerTests`: la organización, el anillo de claves, el `Result`, el reintento, el abandono, lo saneado, el vencimiento de la cola de muertos, el tipo desconocido y que no se encole para otra organización.
- `QueuedMessageShapeTests`: la forma del mensaje y que la identidad sea única.
- `MessagingCodegenTests`: el código que genera Wolverine compila.
- `BannedSymbols.txt`: lo prohibido de §3 y §5.
- `BackgroundExecutionArchitectureTests` (antes `PeriodicWorkerArchitectureTests`): ningún `BackgroundService` de negocio fuera de la lista.
- Además, `ApplicationPackagesTests`, `TransactionBoundaryTests`, `MetricTagsTests`, `RuntimeRoleTests`, `SpaHostingTests` y `HealthCheckTests`.

## El código listo de la base

**Estado:** cerrado · se cerró el 2026-12-07 con el código listo; falta la verificación (el contrato, el E2E, el tablero y las consultas en reposo), que está en el [backlog](../backlog.md#verificación-de-la-etapa-2026-12-07-base-wolverine-hangfire). El plan se retiró: los commits llevan `Tarea: 2026-12-07-base-wolverine-hangfire/<id>`.

| Paso | Resultado |
| --- | --- |
| Back: `dotnet build` | 0 errores, 0 advertencias |
| Back: `dotnet test` con Docker | 6073 de 6079: 2 de arquitectura y 4 de integración en rojo, que fueron a los arreglos; los de concurrencia agotaban el pool de 5 de la app, que pasó a 100 |
| Front: build, lint, tests y `contracts:check` | en verde; 4947 tests y 332 ejemplos del contrato |
| Detectores | `realinear-docs` y `estado-docs` en 0 al cerrar; `conformidad` usa ahora la clave con fecha |
| Revisión | 10 revisores y los tests enteros: 24 hallazgos; en el back, 18 arreglados y 3 descartados de 23, y en el front, 1 descartado; la última revisión arregló 1 y dejó 1 en el backlog |

**Cambios al contrato de la revisión** (HTTP sin cambios, `openapi.json` igual):
- `Database:Pools`: `App` queda en 10 y se suma `Cache` en 4 (`DatabaseConnections.Cache`, `mt-cache`) para aislar las lecturas en scope propio de `SharedCache` de las transacciones abiertas de `UnitOfWork` (20 conexiones con pool por copia); se suman `Queues:DeadLetterRetentionDays` y `ScheduledJobs:FailedRetentionDays`, ambos en 14 (1 a 90).
- `DatabaseConnections.JobLocks`: una cadena sin pool, `mt-job-locks`, para los advisory locks de los recurrentes, a lo sumo una conexión por worker de Hangfire, con vigía que cancela el trabajo si la sesión del lock se corta a mitad de ejecución.
- `IMessageQueue.SendAsync` exige coincidencia exacta con el alcance activo (`TenantId` de la organización o `null` en Plataforma), salvo las definiciones con `QueuedMessageDefinition.AllowsSystemRouting` encoladas desde una ingesta de sistema sin usuario ni alcance activo.
- `IPublicOrigin.IsSameOrigin(string?)`, método por defecto; `TenantJobRunner.RunInScopeAsync(Guid?, ...)` y su versión con resultado, públicos.
- La migración `20261207185900_MessagingSchema` suma `wolverine_dead_letters.expires` y su índice `idx_wolverine_dead_letters_expires`.
- Del contrato (K0 y B2): Wolverine 6.65.1 con `JasperFx.RuntimeCompiler` 5.1.0, porque la 6.67.1 no tenía dos semanas; la sobrecarga `SendAsync(message, delay, ct)`; `Newtonsoft.Json` 13.0.4 fijado por seguridad.

**Lo que deja:**
- **E18:** los puertos de `Interfaces/Integrations/Messaging/`, `QueuedMessageDefinition` con `DoublingDelays` e `IScheduledJob` con `AddScheduledJob<T>()`, para `DeleteStoredFiles`, `DownloadChatMedia`, el reenvío de la 300 y `StoredFileSafetyNetJob`.
- **KAN-398:** migrar los 23 `PeriodicWorker` y decidir el outbox de correo y WhatsApp y la entrada de WhatsApp (KAN-422).
- **E10:** `codegen write` en el paso de imagen, el instalador de Hangfire y la migración de `messaging` en el de migraciones, y el número final de conexiones y de copias (B7).

## El código listo de la migración (KAN-398)

**Estado:** cerrado · se cerró el 2026-12-08 con el código listo; falta la verificación (el contrato, el E2E con WhatsApp falso, el correo en menos de 1 s, `/ops/hangfire` y las consultas en reposo). La verificación está en el [backlog](../backlog.md#verificación-de-la-etapa-2026-12-07-migracion-trabajos-de-fondo). El plan se retiró: los commits llevan `Tarea: 2026-12-07-migracion-trabajos-de-fondo/<id>`.

Los 23 `PeriodicWorker` pasaron a 22 recurrentes de Hangfire y a mensajes de Wolverine: el outbox se drena con una señal desde `UnitOfWork` (`OutboxDrain`, `DrainGate`), la entrada de WhatsApp con `DrainWhatsAppInbound`, el aviso de recuperación con `NotifyAccountRecovery`, y los turnos del Asistente y las publicaciones de Formularios en sus colas dedicadas `assistant` y `forms` (migración `20261208035600_DedicatedQueues`), cada uno con su rescate por minuto. Los trabajos por minuto de WhatsApp descubren antes las organizaciones con algo vencido (`20261208154012_WhatsAppDueOrganizationDiscovery`). `PeriodicWorker.cs` ya no existe, y `Database:Pools:Messaging` sube a 4 (21 conexiones con pool por copia).

| Paso | Resultado |
| --- | --- |
| Back: `dotnet build` | 0 errores, 0 advertencias |
| Back: `dotnet test` con Docker | 6125 de 6130: 5 de integración en rojo, que fueron a los arreglos y eran de las pruebas, no del código (`c69b0d05`, `d7f67949` y `55954985`); uno de WhatsApp que se pasó de tiempo pasó solo |
| Front: build, lint, tests y `contracts:check` | en verde, sin commits de la etapa; 4947 tests (uno que se pasó de tiempo pasó solo) y 332 ejemplos del contrato |
| Detectores | `realinear-docs` y `estado-docs` con lo de la etapa al día al cerrar; `conformidad` pedía nombrar las tablas de las colas dedicadas, que el plan ya nombra |
| Revisión | 9 revisores y los tests enteros: 30 hallazgos (5 repetidos); en el back, de 29, 23 arreglados en 14 commits y 6 descartados (5 no eran de la etapa, y el #5 quedó en el backlog), y en el front, 1 arreglado; la última revisión dejó 2 en el backlog |

**Cambios al contrato de la revisión** (sin rutas HTTP nuevas, `openapi.json` igual):
- `QueuedMessageDefinition` suma `TimeSpan? ExecutionTimeout` y la constante `MaxExecutionTimeout` (1 día); el catálogo lo lleva a `HandlerChain.ExecutionTimeoutInSeconds`. Los turnos del Asistente declaran `TurnTimeout` + 2×`FinalizationTimeout`, y las publicaciones de Formularios, 30 min.
- `IWhatsAppChannelReader` retira `ListOrganizationIdsWithNumbersAsync`, `ListOrganizationIdsWithDueWaitingNoticesAsync` y `HasDuePlatformWaitingNoticesAsync`; `FindDueWaitingNoticeTargetsAsync` (devuelve `WhatsAppDueWaitingNoticesRow` con `OrganizationIds` y `PlatformDue`), `ListOrganizationIdsWithDueBroadcastsAsync` y `ListOrganizationIdsWithDueFlowDeprecationsAsync` pasan a abstractos, sin cuerpo por defecto.
- `QueueOptions` suma `CopySwitchHandBacks` (`Queues:CopySwitchHandBacks`, de 0 a 64, por defecto 8). Infrastructure suma `QueuedMessageCopySwitch(Type MessageType, bool ConsumesHere)` y `AddQueuedMessageCopySwitch<TMessage>(Func<IServiceProvider,bool>)`, que registran `DrainOutbox` (`Messaging:Outbox:DrainInBackground`) y `DrainWhatsAppInbound` (`WhatsApp:ProcessInboundInBackground`): una copia con el interruptor apagado devuelve la señal a la cola compartida, con la cabecera `mt-copy-hand-backs`.
- `IAssistantTurnRepository` e `IFormPublicationRepository` retiran `ListReadyAsync`.
- Application suma el helper interno `AssistantTurnAdmissionGuard`; `AssistantTurnPreparationBuilder` ya no expone `LockSubjectsAsync` ni `RevalidateHistoryAsync`.

**Lo que deja:**
- **E18:** ningún `PeriodicWorker`, el patrón de drenaje y las colas dedicadas.
- **E10:** la B2 nace como mensaje con rescate, y en la B6 el lease de los workers ya no está.
- **Backlog:** borrar `ExclusiveCycle` y la ranura de las plantillas en la primera etapa después del primer despliegue con esta; el canal de Plataforma en `SharedCache` (KAN-425, dos despliegues); los disparos agendados de KAN-440; el filtro de KAN-413 y de KAN-419; el vigía de la cola de muertos (KAN-428); el plazo de ejecución de las señales `messaging.drain-outbox` y `whatsapp.drain-inbound`; el pool de la conexión de `QueuedMessageBacklog`, y partir `FormPublicationService` para que `FormVersionCreator` no reprograme publicaciones que ya existen (el #5 de la revisión).
