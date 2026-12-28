using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Resources;

namespace ArquitecturaBaseMultitenant.Application.Services.Messaging;

/// <summary>
/// Declara las funciones del núcleo y la señal de drenaje del outbox (<c>messaging.drain-outbox</c>).
/// </summary>
internal sealed class MessagingQueuedMessageContributor : IQueuedMessageContributor, IWorkFunctionContributor
{
    public IEnumerable<WorkFunction> Functions { get; } =
    [
        new("deliveries", true, WorkTexts.ResourceManager),
        new("accounts", true, WorkTexts.ResourceManager),
        new("invitations", false, WorkTexts.ResourceManager),
        new("notifications", false, WorkTexts.ResourceManager),
        new("limits", false, WorkTexts.ResourceManager),
        new("files", false, WorkTexts.ResourceManager),
    ];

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
            { Function = "deliveries", IsDrainSignal = true };
        }
    }
}
