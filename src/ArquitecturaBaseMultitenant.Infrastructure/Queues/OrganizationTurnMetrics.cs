using System.Diagnostics.Metrics;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>
/// Cómo avanzan los turnos por organización (ADR 0080 §6), por cola: los turnos que trabajaron y los ítems de su tramo, los que
/// terminaron sin trabajar porque el lugar estaba tomado o porque otro turno era el vigente, los que volvieron a la cola y los ítems que quedaron para otro intento
/// o agotaron sus esperas. La única etiqueta es la cola: nunca la organización (<c>MetricTagsTests</c>).
/// </summary>
internal sealed class OrganizationTurnMetrics
{
    internal const string MeterName = "ArquitecturaBaseMultitenant.Messaging";
    internal const string TurnsName = "arquitecturabasemt.queue.turns";
    internal const string ItemsName = "arquitecturabasemt.queue.turn_items";
    internal const string SkippedName = "arquitecturabasemt.queue.turns_skipped";
    internal const string SupersededName = "arquitecturabasemt.queue.turns_superseded";
    internal const string RequeuedName = "arquitecturabasemt.queue.turns_requeued";
    internal const string RetriedName = "arquitecturabasemt.queue.turn_item_retries";

    private readonly Counter<long> _turns;
    private readonly Counter<long> _items;
    private readonly Counter<long> _skipped;
    private readonly Counter<long> _superseded;
    private readonly Counter<long> _requeued;
    private readonly Counter<long> _retried;

    public OrganizationTurnMetrics(IMeterFactory meters)
    {
        ArgumentNullException.ThrowIfNull(meters);
        var meter = meters.Create(MeterName);
        _turns = meter.CreateCounter<long>(TurnsName);
        _items = meter.CreateCounter<long>(ItemsName);
        _skipped = meter.CreateCounter<long>(SkippedName);
        _superseded = meter.CreateCounter<long>(SupersededName);
        _requeued = meter.CreateCounter<long>(RequeuedName);
        _retried = meter.CreateCounter<long>(RetriedName);
    }

    internal void Worked(string queue, int items)
    {
        _turns.Add(1, Queue(queue));
        if (items > 0) _items.Add(items, Queue(queue));
    }

    internal void Skipped(string queue) => _skipped.Add(1, Queue(queue));

    internal void Superseded(string queue) => _superseded.Add(1, Queue(queue));

    internal void Requeued(string queue, bool scheduled) =>
        _requeued.Add(1, Queue(queue), new KeyValuePair<string, object?>("scheduled", scheduled));

    internal void ItemRetried(string queue, bool exhausted) =>
        _retried.Add(1, Queue(queue), new KeyValuePair<string, object?>("exhausted", exhausted));

    private static KeyValuePair<string, object?> Queue(string queue) => new("queue", queue);
}
