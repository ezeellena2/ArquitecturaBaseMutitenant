using System.Diagnostics.Metrics;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>Contadores sin dimensiones por organización, evento ni origen (ADR 0083).</summary>
internal sealed class DispatchMetrics
{
    private const string Prefix = "arquitecturabasemt.dispatch.";
    public DispatchMetrics(IMeterFactory meters)
    {
        var meter = meters.Create(OrganizationTurnMetrics.MeterName);
        Owners = meter.CreateCounter<long>(Prefix + "owners");
        Signals = meter.CreateCounter<long>(Prefix + "signals");
        Confirmed = meter.CreateCounter<long>(Prefix + "confirmed");
        Retry = meter.CreateCounter<long>(Prefix + "retry");
        Invalid = meter.CreateCounter<long>(Prefix + "invalid");
        Offline = meter.CreateCounter<long>(Prefix + "offline");
        Superseded = meter.CreateCounter<long>(Prefix + "superseded");
        Redelivered = meter.CreateCounter<long>(Prefix + "redelivered");
        Rejected = meter.CreateCounter<long>(Prefix + "rejected");
        Failed = meter.CreateCounter<long>(Prefix + "failed");
        Deferred = meter.CreateCounter<long>(Prefix + "deferred");
        Selected = meter.CreateCounter<long>(Prefix + "selected");
    }

    internal Counter<long> Owners { get; }
    internal Counter<long> Signals { get; }
    internal Counter<long> Confirmed { get; }
    internal Counter<long> Retry { get; }
    internal Counter<long> Invalid { get; }
    internal Counter<long> Offline { get; }
    internal Counter<long> Superseded { get; }
    internal Counter<long> Redelivered { get; }
    internal Counter<long> Rejected { get; }
    internal Counter<long> Failed { get; }
    internal Counter<long> Deferred { get; }
    internal Counter<long> Selected { get; }
}
