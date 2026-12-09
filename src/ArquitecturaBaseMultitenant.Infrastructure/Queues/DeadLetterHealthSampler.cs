using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Configuration.Background;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using Wolverine.RDBMS;
using Wolverine.Runtime;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>Refresca una vez por minuto el estado de la cola de muertos sin usar la conexión de readiness.</summary>
internal sealed class DeadLetterHealthSampler(
    IWolverineRuntime runtime,
    TimeProvider clock,
    IOptions<QueueOptions> options,
    ILogger<DeadLetterHealthSampler> logger) : IHealthCheckPublisher
{
    private volatile bool _hasRecentFailures;

    public bool HasRecentFailures => _hasRecentFailures;

    public async Task PublishAsync(HealthReport report, CancellationToken cancellationToken)
    {
        var nowUtc = clock.GetUtcNow();
        var cutoffUtc = nowUtc.AddMinutes(-options.Value.DeadLetterHealthWindowMinutes);
        try
        {
            // Usa el pool de la instancia de Wolverine, configurado con DatabaseConnections.Messaging.
            var storage = (MessageDatabase<NpgsqlConnection>)runtime.Storage;
            await using var connection = storage.CreateConnection();
            await connection.OpenAsync(cancellationToken);
            await using var command = new NpgsqlCommand("""
                SELECT EXISTS (
                    SELECT 1 FROM messaging.wolverine_dead_letters
                    WHERE failed_at BETWEEN @cutoff AND @now
                )
                """, connection);
            command.Parameters.AddWithValue("cutoff", cutoffUtc);
            command.Parameters.AddWithValue("now", nowUtc);
            _hasRecentFailures = await command.ExecuteScalarAsync(cancellationToken) is true;
        }
        catch (NpgsqlException exception)
        {
            // Un problema al medir conserva la última lectura y queda registrado sin detalles de conexión.
            ExceptionLog.Write(logger, nameof(DeadLetterHealthSampler), exception);
        }
    }
}
