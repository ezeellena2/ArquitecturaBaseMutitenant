---
title: "Observabilidad y trabajos de fondo"
sidebarTitle: "Registros, salud y caché"
icon: "activity"
description: "Logs, OpenAPI, health, cuotas, caché y los trabajos que corren sin una petición."
---

## 17. Logging, OpenAPI, health, rate limiting, caché

- **Logging:** `[LoggerMessage]` obligatorio (`CA1848` como warning, que rompe el build). Nunca se registran códigos, tokens, enlaces, emails completos ni teléfonos. Cada log de negocio lleva un scope con `TenantId`.
- **OpenAPI:** `/openapi/v1.json` y Swagger UI solo en Development. El build exporta `docs/contracts/openapi.json` con `Microsoft.Extensions.ApiDescription.Server`, como en ArquitecturaBase; el front lo usa para generar sus tipos. El CI falla si el archivo commiteado no coincide con el generado.
- **Health:** `/health` agrega los chequeos de disponibilidad y `/alive` comprueba la vida del proceso. Para detectar mensajes con intervención pendiente hay que revisar las colas `failed.*` y los [efectos](/architecture/rabbitmq). El rol de runtime se valida una sola vez al arrancar.
- **Varias copias:** la Api corre en dos o más copias para todas las organizaciones. `/health` guarda su resultado dos segundos, así un sondeo frecuente no agota la base, y la actualización que comparten los sondeos corta a los 5 s con Unhealthy; su chequeo de la base usa un pool aparte de una sola conexión, y el pool de cada copia queda por debajo del límite del servidor. Los proxies de confianza se declaran en `ForwardedHeaders` con `KnownProxies` o `KnownNetworks`, o con `TrustAll` para un ingress que no expone la Api, sin combinarlo con las listas (`ForwardedHeadersExtensions`, con `ForwardLimit = 1`); con uno mal configurado, todas las organizaciones comparten la cuota de una sola dirección. La guarda que impide arrancar sin declararlos fuera de Development y Testing está pendiente (E10, [Despliegue](/despliegue/azure)). El apagado da 30 s (`HostOptions:ShutdownTimeout`, con margen para `OutboxOptions`: 15 s + 10 s &lt; 30 s), y el envío de un correo tiene su plazo dentro de ese margen. Cada trabajo de fondo que borra o avisa corre una vez entre copias ([Dos personas a la vez](/rules/concurrencia)).
- **Rate limiting (cuotas):** [ficha](/rules/cuotas).
  - `RateLimitMiddleware` corre en dos pasadas (§16): antes de resolver la organización cuenta `ip` (`publicIp` en el sitio público) e `identity`, y después, `tenant`. Cada ruta suma su perfil en la pasada que corresponde a su partición. Quedan afuera los assets, los probes y `/connect`.
  - Los perfiles son los de `RateLimitProfile`, y sus valores los guarda la configuración de Plataforma. Redis admite cada pedido con un script, en ventanas fijas UTC; sin Redis cuenta PostgreSQL, con continuidad en los dos sentidos.
  - Un 429 sale como ProblemDetails `Security.RateLimit.Exceeded` con `retryAfter` en segundos y `Retry-After`; el webhook conserva su código. `shared/api/httpClient` del front lo convierte en `ApiError.retryAfterSeconds` para la cuenta regresiva del botón.
- **Caché:** Redis es la única caché ([ficha](/rules/cache), [ADR 0052](/decisions/0052-cache-compartida-redis)). Toda lectura pasa por `SharedCache` desde una caché del inventario cerrado; la clave lógica sale de `CacheKeys` con su alcance (`t:{tenantId}:` privado, `s:{businessTenantId}:` página pública, `u:{userId}:` identidad y accesos, `p:` plataforma) y la física lleva la aplicación, el ambiente, la versión del esquema y las generaciones de sus etiquetas. El commit que cambia los datos avanza esas generaciones (`CacheGenerationInterceptor`) y después las invalida; nadie invalida a mano. Sin Redis, la lectura va a PostgreSQL y `/health` responde 200 en Degraded, así la copia sigue en el tráfico; si Redis acepta la conexión y no contesta, su chequeo se corta a los 2 s, antes del tope de 5 s de `/health` ([ADR 0058](/decisions/0058-sin-redis-la-copia-sigue-en-el-trafico)); `/alive` no lo incluye.

## 21. Trabajos de fondo

Cada evento se guarda en la transacción del cambio y se entrega por [RabbitMQ](/architecture/rabbitmq). Hangfire ejecuta los trabajos por reloj una vez entre copias. Application usa los puertos de `Interfaces/Integrations/Messaging/`. Ver el [inventario](/architecture/trabajos-de-fondo).

**Un mensaje.** El mensaje lleva solo ids, enums, números, `bool` y fechas UTC; se declara una vez, con una identidad estable que nunca se reusa, y lo consume un servicio de Application. Extracto de `Application/Services/Files/StoredFileQueuedMessageContributor.cs`:

```csharp
QueuedMessageDefinition.For<DeleteStoredFiles>("files.delete-stored-files",
    QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(10), TimeSpan.FromHours(1), TimeSpan.FromDays(1))),
```

Se encola dentro de `ExecuteInTransactionAsync`, así el sobre se guarda con el commit o desaparece con el rollback, y el consumidor ya corre dentro de `ITenantScope.Enter(message.TenantId)`, con su `OperationLog` y su `IUnitOfWork`.

El consumidor se registra como `IQueuedMessageConsumer<DeleteStoredFiles>` y el contributor como `IQueuedMessageContributor`. El receptor identifica el contrato en el catálogo y el ejecutor (`Queues/QueuedMessageRunner.cs`) abre el scope, entra a la organización, no reintenta un `Result` fallido y guarda la falla saneada. El mismo mensaje puede llegar dos veces: el consumidor comprueba si ya lo hizo.

**Un trabajo.** Vive en Infrastructure, con id `<área>.<qué>` y un cron en UTC, y se registra con `AddScheduledJob<T>()`; si recorre organizaciones, usa `TenantJobRunner`. Extracto de `Infrastructure/Files/StoredFileSafetyNetJob.cs`:

```csharp
internal sealed class StoredFileSafetyNetJob(TenantJobRunner scopes, ...) : IScheduledJob
{
    public static string Id => "files.safety-net";

    public static string Cron => "15 4 * * *";
```

Hangfire guarda siempre la misma llamada, `ScheduledJobDispatcher.RunAsync(id, ct)`, sin reintentos y con `[SkipWhenRunning]`, que toma un advisory lock por id en una conexión sin pool y lo suelta al terminar o si la copia se cae. Al arrancar, el catálogo se sincroniza, y un id que una copia vieja no conoce se saltea.

**El presupuesto de conexiones** sale de `DatabaseConnections`, que arma una cadena por uso (la app, las lecturas propias de la caché, Hangfire y la salud) con su `ApplicationName` y el tope de `DatabasePoolOptions` (`Database:Pools`; los valores, en [configuración](/despliegue/index)). Por cada copia con despacho habilitado, contá en PostgreSQL una sesión de publicación sin pool y un pool de recepción de una plaza. Las conexiones al broker de RabbitMQ se cuentan aparte. Los locks de los trabajos por reloj usan una cadena aparte sin pool, a lo sumo una conexión por worker de Hangfire. El número final de conexiones y de copias se fija con el despliegue (E10). Los esquemas `messaging` y `hangfire` quedan fuera del modelo de EF, son de `mt_owner` y `mt_app` tiene solo DML; el tablero de Hangfire se describe en el [Despliegue](/despliegue/salud-y-ops#el-tablero-de-hangfire).
