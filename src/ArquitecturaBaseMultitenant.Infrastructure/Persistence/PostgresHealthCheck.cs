using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence;

/// <summary>
/// Readiness de PostgreSQL (<c>SELECT 1</c> con timeout corto de 2 s, que cuenta el <see cref="TimeProvider"/> y corta
/// aunque la conexión quede colgada). Nunca expone cadenas ni errores técnicos.
/// </summary>
internal sealed class PostgresHealthCheck(NpgsqlDataSource dataSource, TimeProvider timeProvider) : IHealthCheck
{
    internal const string Name = "database";
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(2);

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        using var timeout = new CancellationTokenSource(ProbeTimeout, timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);

        var probeTask = ProbeAsync(linked.Token);
        try
        {
            await probeTask.WaitAsync(linked.Token).ConfigureAwait(false);
            return HealthCheckResult.Healthy();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            ObserveFault(probeTask);
            throw;
        }
        catch (Exception)
        {
            ObserveFault(probeTask);
            return new HealthCheckResult(
                context.Registration?.FailureStatus ?? HealthStatus.Unhealthy,
                "The database is unavailable.");
        }
    }

    private async Task ProbeAsync(CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1";
        command.CommandTimeout = 2;
        await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
    }

    private static void ObserveFault(Task task)
    {
        if (!task.IsCompleted)
        {
            _ = task.ContinueWith(
                static completed => _ = completed.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }
        else if (task.IsFaulted)
        {
            _ = task.Exception;
        }
    }
}
