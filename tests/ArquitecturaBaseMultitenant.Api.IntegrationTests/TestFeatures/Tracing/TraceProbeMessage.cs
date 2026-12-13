using System.Collections.Concurrent;
using System.Diagnostics;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Tracing;

/// <summary>Un mensaje del catálogo, consumido por el camino real (adaptador de Wolverine y runner), que anota su traza.</summary>
public sealed record TraceProbeMessage(Guid? TenantId, Guid ItemId) : IQueuedMessage;

public sealed class TraceProbeContributor : IQueuedMessageContributor
{
    public IEnumerable<QueuedMessageDefinition> Messages
    {
        get
        {
            yield return QueuedMessageDefinition.For<TraceProbeMessage>("probe.trace", [TimeSpan.FromSeconds(5)], runsAsPlatform: true);
        }
    }
}

public sealed class TraceProbeConsumer(TraceProbeTracker tracker) : IQueuedMessageConsumer<TraceProbeMessage>
{
    public Task<Result> ConsumeAsync(TraceProbeMessage message, CancellationToken ct)
    {
        tracker.Record(message.ItemId, Activity.Current?.TraceId);
        return Task.FromResult(Result.Success());
    }
}

/// <summary>La traza en la que corrió el consumidor de cada mensaje.</summary>
public sealed class TraceProbeTracker
{
    private readonly ConcurrentDictionary<Guid, TaskCompletionSource<ActivityTraceId?>> traces = new();

    public void Record(Guid itemId, ActivityTraceId? traceId) => Waiter(itemId).TrySetResult(traceId);

    public Task<ActivityTraceId?> WaitForAsync(Guid itemId) => Waiter(itemId).Task;

    private TaskCompletionSource<ActivityTraceId?> Waiter(Guid itemId) =>
        traces.GetOrAdd(itemId, static _ => new TaskCompletionSource<ActivityTraceId?>(TaskCreationOptions.RunContinuationsAsynchronously));
}
