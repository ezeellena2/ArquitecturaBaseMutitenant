# Observabilidad y trabajos de fondo

Parte de la [arquitectura del backend](backend.md). Logs, OpenAPI, health, cuotas, caché y los trabajos que corren sin una petición.

## 17. Logging, OpenAPI, health, rate limiting, caché

- **Logging:** `[LoggerMessage]` obligatorio (`CA1848` como warning, que rompe el build). Nunca se registran códigos, tokens, enlaces, emails completos ni teléfonos. Cada log de negocio lleva un scope con `TenantId`.
- **OpenAPI:** `/openapi/v1.json` y Swagger UI solo en Development. El build exporta `docs/contracts/openapi.json` con `Microsoft.Extensions.ApiDescription.Server`, como en ArquitecturaBase; el front lo usa para generar sus tipos. El CI falla si el archivo commiteado no coincide con el generado.
- **Health:** `/health` agrega los chequeos de disponibilidad y `/alive` comprueba la vida del proceso. `dead-letters` degrada `/health` si hay fallas recientes en la cola de muertos. El muestreo corre cada 60 s con la conexión de Messaging y el chequeo HTTP lee la última muestra en memoria. `Queues:DeadLetterHealthWindowMinutes` fija la ventana (15 min por defecto). El rol de runtime se valida una sola vez al arrancar.
- **Varias copias:** la Api corre en dos o más copias para todas las organizaciones. `/health` guarda su resultado dos segundos, así un sondeo frecuente no agota la base, y la actualización que comparten los sondeos corta a los 5 s con Unhealthy; su chequeo de la base usa un pool aparte de una sola conexión, y el pool de cada copia queda por debajo del límite del servidor. Los proxies de confianza se declaran en `ForwardedHeaders` con `KnownProxies` o `KnownNetworks`, o con `TrustAll` para un ingress que no expone la Api, sin combinarlo con las listas (`ForwardedHeadersExtensions`, con `ForwardLimit = 1`); con uno mal configurado, todas las organizaciones comparten la cuota de una sola dirección. La guarda que impide arrancar sin declararlos fuera de Development y Testing está pendiente (E10, [Despliegue](../despliegue/azure.md)). El apagado da 30 s (`HostOptions:ShutdownTimeout`, con margen para `OutboxOptions`: 15 s + 10 s < 30 s), y el envío de un correo tiene su plazo dentro de ese margen. Cada trabajo de fondo que borra o avisa corre una vez entre copias ([concurrencia](../rules/concurrencia.md)).
- **Rate limiting (cuotas):** [ficha](../rules/cuotas.md).
  - `RateLimitMiddleware` corre en dos pasadas (§16): antes de resolver la organización cuenta `ip` (`publicIp` en el sitio público) e `identity`, y después, `tenant`. Cada ruta suma su perfil en la pasada que corresponde a su partición. Quedan afuera los assets, los probes y `/connect`.
  - Los perfiles son los de `RateLimitProfile`, y sus valores los guarda la configuración de Plataforma. Redis admite cada pedido con un script, en ventanas fijas UTC; sin Redis cuenta PostgreSQL, con continuidad en los dos sentidos.
  - Un 429 sale como ProblemDetails `Security.RateLimit.Exceeded` con `retryAfter` en segundos y `Retry-After`; el webhook conserva su código. `shared/api/httpClient` del front lo convierte en `ApiError.retryAfterSeconds` para la cuenta regresiva del botón.
- **Caché:** Redis es la única caché ([ficha](../rules/cache.md), [ADR 0052](../decisions/0052-cache-compartida-redis.md)). Toda lectura pasa por `SharedCache` desde una caché del inventario cerrado; la clave lógica sale de `CacheKeys` con su alcance (`t:{tenantId}:` privado, `s:{businessTenantId}:` página pública, `u:{userId}:` identidad y accesos, `p:` plataforma) y la física lleva la aplicación, el ambiente, la versión del esquema y las generaciones de sus etiquetas. El commit que cambia los datos avanza esas generaciones (`CacheGenerationInterceptor`) y después las invalida; nadie invalida a mano. Sin Redis, la lectura va a PostgreSQL y `/health` responde 200 en Degraded, así la copia sigue en el tráfico; si Redis acepta la conexión y no contesta, su chequeo se corta a los 2 s, antes del tope de 5 s de `/health` ([ADR 0058](../decisions/0058-sin-redis-la-copia-sigue-en-el-trafico.md)); `/alive` no lo incluye.

## 21. Trabajos de fondo

Lo que dispara un hecho es un mensaje de Wolverine que sale con el commit, y lo que corre por reloj es un trabajo recurrente de Hangfire que corre una vez entre copias ([trabajos-de-fondo](../rules/trabajos-de-fondo.md), [ADR 0076](../decisions/0076-mensajeria-y-trabajos-programados.md)). Las dos librerías viven solo en Infrastructure y Api; Application ve los puertos de `Interfaces/Integrations/Messaging/`. Qué mensajes y trabajos existen: [trabajos de fondo](trabajos-de-fondo.md).

**Un mensaje.** El mensaje lleva solo ids, enums, números, `bool` y fechas UTC; se declara una vez, con una identidad estable que nunca se reusa, y lo consume un servicio de Application. Extracto de `Application/Services/Files/StoredFileQueuedMessageContributor.cs`:

```csharp
QueuedMessageDefinition.For<DeleteStoredFiles>("files.delete-stored-files",
    [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5)]),
```

Se encola dentro de `ExecuteInTransactionAsync`, así el sobre se guarda con el commit o desaparece con el rollback, y el consumidor ya corre dentro de `ITenantScope.Enter(message.TenantId)`, con su `OperationLog` y su `IUnitOfWork`.

El consumidor se registra como `IQueuedMessageConsumer<DeleteStoredFiles>` y el contributor como `IQueuedMessageContributor`. Wolverine solo ve el adaptador genérico de Infrastructure (`Queues/QueuedMessageConsumerAdapter.cs`), y el ejecutor (`Queues/QueuedMessageRunner.cs`) abre el scope, entra a la organización, no reintenta un `Result` fallido y guarda la falla saneada. El mismo mensaje puede llegar dos veces: el consumidor comprueba si ya lo hizo.

**Un trabajo.** Vive en Infrastructure, con id `<área>.<qué>` y un cron en UTC, y se registra con `AddScheduledJob<T>()`; si recorre organizaciones, usa `TenantJobRunner`. Extracto de `Infrastructure/Files/StoredFileSafetyNetJob.cs`:

```csharp
internal sealed class StoredFileSafetyNetJob(TenantJobRunner scopes, ...) : IScheduledJob
{
    public static string Id => "files.safety-net";

    public static string Cron => "8 * * * *";
```

Hangfire guarda siempre la misma llamada, `ScheduledJobDispatcher.RunAsync(id, ct)`, sin reintentos y con `[SkipWhenRunning]`, que toma un advisory lock por id en una conexión sin pool y lo suelta al terminar o si la copia se cae. Al arrancar, el catálogo se sincroniza, y un id que una copia vieja no conoce se saltea.

**El presupuesto de conexiones** sale de `DatabaseConnections`, que arma una cadena por uso (la app, las lecturas propias de la caché, Wolverine, Hangfire y la salud) con su `ApplicationName` y el tope de `DatabasePoolOptions` (`Database:Pools`; los valores, en [configuración](../despliegue/README.md)). Los locks de los trabajos por reloj usan una cadena aparte sin pool, a lo sumo una conexión por worker de Hangfire. El número final de conexiones y de copias se fija con el despliegue (E10). Los esquemas `messaging` y `hangfire` quedan fuera del modelo de EF, son de `mt_owner` y `mt_app` tiene solo DML; el tablero de Hangfire se describe en el [Despliegue](../despliegue/salud-y-ops.md#el-tablero-opshangfire).
