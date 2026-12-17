using System.Diagnostics;
using System.Threading.Channels;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Tracing;

/// <summary>Observa entregas reales de una señal de Plataforma en el host aislado, sin enviar avisos.</summary>
public sealed class TraceProbeConsumer(TraceProbeTracker tracker) : IQueuedMessageConsumer<NotifyAccountRecovery>
{
    public Task<Result> ConsumeAsync(NotifyAccountRecovery message, CancellationToken ct)
    {
        tracker.Record(Activity.Current?.TraceId);
        return Task.FromResult(Result.Success());
    }
}

public sealed class TraceProbeTracker
{
    private readonly Channel<ActivityTraceId?> _deliveries = Channel.CreateUnbounded<ActivityTraceId?>();

    public void Record(ActivityTraceId? traceId) => _deliveries.Writer.TryWrite(traceId);

    public Task<ActivityTraceId?> NextAsync(CancellationToken ct) =>
        _deliveries.Reader.ReadAsync(ct).AsTask().WaitAsync(TimeSpan.FromSeconds(15), ct);

    public bool HasDelivery => _deliveries.Reader.TryPeek(out _);
}
