using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;

namespace ArquitecturaBaseMultitenant.Infrastructure.Caching;

/// <summary>
/// Readiness de la caché compartida (ADR 0052 y 0058): mientras Redis no responde o rechaza escrituras por falta de memoria
/// (<c>OOM</c> con <c>noeviction</c>, KAN-470), <c>/health</c> queda en Degraded, que responde 200, y la copia sigue en el
/// tráfico, porque las lecturas y las cuotas caen a PostgreSQL. El estado de falla sale del registro
/// (<see cref="CachingRegistration"/>), así una excepción que no se atrapa también degrada. <c>/alive</c> no lo incluye.
/// </summary>
internal sealed class RedisHealthCheck(
    RedisConnection connection,
    TimeProvider timeProvider,
    CacheMetrics? metrics = null) : IHealthCheck
{
    // Menor que el tope de 5 s de la actualización de /health: una conexión o un PING que no contestan dejan la copia en
    // Degraded antes de que ese tope la saque del tráfico con 503, aunque ConnectTimeoutMilliseconds llegue a 10 s (en
    // Development son 5). Lo cuenta el TimeProvider, como el sondeo de la base.
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(2);

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        var ping = PingAsync();
        // El PING que se deja de esperar sigue hasta su propio timeout; su falla se observa para que no quede suelta.
        _ = ping.ContinueWith(
            static abandoned => _ = abandoned.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
        try
        {
            await ping.WaitAsync(ProbeTimeout, timeProvider, cancellationToken).ConfigureAwait(false);
            if (metrics?.HasRecentOom(timeProvider) == true)
            {
                return new HealthCheckResult(
                    context.Registration.FailureStatus,
                    "The shared cache rejected writes due to out-of-memory (OOM).");
            }

            return HealthCheckResult.Healthy();
        }
        catch (Exception exception) when (exception is RedisException or TimeoutException)
        {
            metrics?.ObserveException(exception, timeProvider);
            return new HealthCheckResult(context.Registration.FailureStatus, "The shared cache is unavailable.");
        }
    }

    private async Task PingAsync() => await (await connection.GetAsync()).GetDatabase().PingAsync();
}
