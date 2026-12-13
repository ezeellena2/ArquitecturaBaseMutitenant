using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// Un mensaje que puede tardar más de <see cref="LongRun"/> va en una cola sin mensajes cortos (KAN-699,
/// <c>docs/rules/trabajos-de-fondo.md</c>): un oyente atiende pocos a la vez, y una publicación de media hora dejaba sin lugar a
/// los PDF de todas las organizaciones en esa copia. Lo largo y lo corto comparten cola solo si se separan en su propio cambio,
/// con su migración (ADR 0060).
/// </summary>
public sealed class QueueDurationMixTests
{
    private static readonly TimeSpan LongRun = TimeSpan.FromMinutes(5);

    [Fact]
    public void A_message_that_can_run_longer_than_five_minutes_does_not_share_its_queue_with_short_ones()
    {
        using var provider = QueuedMessageShapeTests.BuildApplicationAndModuleServices().BuildServiceProvider();
        var definitions = new QueuedMessageCatalog(provider.GetServices<IQueuedMessageContributor>()).All;

        var mixed = MixedQueues(definitions);

        Assert.True(mixed.Count == 0, string.Join(Environment.NewLine, mixed));
    }

    [Fact]
    public void Detector_flags_a_long_message_next_to_short_ones_and_accepts_it_alone()
    {
        QueuedMessageDefinition[] shared =
        [
            QueuedMessageDefinition.For<LongProbe>("probe.long", [TimeSpan.FromSeconds(10)], queue: "probe", executionTimeout: TimeSpan.FromMinutes(30)),
            QueuedMessageDefinition.For<ShortProbe>("probe.short", [TimeSpan.FromSeconds(10)], queue: "probe", executionTimeout: LongRun),
        ];
        QueuedMessageDefinition[] apart =
        [
            shared[0],
            shared[1] with { Queue = "probeshort" },
        ];

        var flagged = Assert.Single(MixedQueues(shared));
        Assert.Contains("probe.long", flagged, StringComparison.Ordinal);
        Assert.Contains("probe.short", flagged, StringComparison.Ordinal);
        Assert.Empty(MixedQueues(apart));
    }

    private static List<string> MixedQueues(IEnumerable<QueuedMessageDefinition> definitions) =>
    [
        .. definitions
            .GroupBy(definition => definition.Queue, StringComparer.Ordinal)
            .Select(queue => (
                Name: queue.Key,
                Long: queue.Where(definition => definition.EffectiveExecutionTimeout > LongRun).Select(Describe).ToArray(),
                Short: queue.Where(definition => definition.EffectiveExecutionTimeout <= LongRun).Select(Describe).ToArray()))
            .Where(queue => queue.Long.Length > 0 && queue.Short.Length > 0)
            .Select(queue => $"La cola «{queue.Name}» mezcla mensajes largos ({string.Join(", ", queue.Long)}) con cortos "
                + $"({string.Join(", ", queue.Short)}): llevá los largos a su propia cola."),
    ];

    private static string Describe(QueuedMessageDefinition definition) =>
        $"{definition.Identity} {definition.EffectiveExecutionTimeout:g}";

#pragma warning disable CA1812 // Casos de control que se leen por reflexión, nunca se instancian.
    private sealed record LongProbe(Guid? TenantId) : IQueuedMessage;

    private sealed record ShortProbe(Guid? TenantId) : IQueuedMessage;
#pragma warning restore CA1812
}
