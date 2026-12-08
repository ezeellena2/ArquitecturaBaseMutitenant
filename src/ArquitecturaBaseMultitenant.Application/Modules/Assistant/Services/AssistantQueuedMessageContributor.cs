using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Declara en el catálogo cerrado de Wolverine el mensaje <see cref="ExecuteAssistantTurn"/> sobre la cola dedicada
/// <c>assistant</c> (KAN-426, ADR 0076 §4).
/// </summary>
internal sealed class AssistantQueuedMessageContributor : IQueuedMessageContributor
{
    public const string QueueName = "assistant";
    public const string ExecuteTurnIdentity = "assistant.execute-turn";

    public IEnumerable<QueuedMessageDefinition> Messages
    {
        get
        {
            yield return QueuedMessageDefinition.For<ExecuteAssistantTurn>(
                ExecuteTurnIdentity,
                [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)],
                requiresKeyRing: true,
                runsAsPlatform: true,
                queue: QueueName);
        }
    }
}
