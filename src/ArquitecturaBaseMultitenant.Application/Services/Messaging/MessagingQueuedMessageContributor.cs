using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Services.Messaging;

/// <summary>
/// Declara en el catálogo cerrado de mensajería la señal de drenaje del outbox (<c>messaging.drain-outbox</c>).
/// </summary>
internal sealed class MessagingQueuedMessageContributor : IQueuedMessageContributor
{
    public const string DrainOutboxIdentity = "messaging.drain-outbox";

    public IEnumerable<QueuedMessageDefinition> Messages
    {
        get
        {
            yield return QueuedMessageDefinition.For<DrainOutbox>(
                DrainOutboxIdentity,
                [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2)],
                requiresKeyRing: true,
                runsAsPlatform: true,
                queue: CoreQueueNames.Outbox,
                fairness: QueuedMessageFairness.Bounded("Una señal de drenaje de Plataforma; el outbox ya elige por turnos de organización (0066 §6).")) with
            { IsDrainSignal = true };
        }
    }
}
