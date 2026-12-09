using System.Diagnostics.Metrics;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Observability;
using ArquitecturaBaseMultitenant.Domain.Integrations;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations;

internal sealed class IntegrationFeedbackMetrics(IMeterFactory meters) : IIntegrationFeedbackMetrics
{
    private readonly Counter<long> received = meters.Create("ArquitecturaBaseMultitenant.Integrations")
        .CreateCounter<long>("arquitecturabasemt.integrations.feedback.received");

    public void Received(IntegrationFeedbackKind kind, string? tool) =>
        received.Add(1, new("kind", kind.ToString().ToLowerInvariant()), new("tool", tool ?? string.Empty));
}
