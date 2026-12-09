using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>Readiness de la cola de muertos a partir de la última muestra en memoria.</summary>
internal sealed class DeadLetterHealthCheck(DeadLetterHealthSampler sampler) : IHealthCheck
{
    public const string Name = "dead-letters";

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        Task.FromResult(sampler.HasRecentFailures
            ? HealthCheckResult.Degraded("The message queue has recent dead letters.")
            : HealthCheckResult.Healthy());
}
