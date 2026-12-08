using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Declara el mensaje durable del módulo Formularios (<c>forms.execute-publication</c> en la cola dedicada <c>forms</c>,
/// KAN-427, ADR 0076 §4).
/// </summary>
internal sealed class FormsQueuedMessageContributor : IQueuedMessageContributor
{
    public IEnumerable<QueuedMessageDefinition> Messages { get; } =
    [
        QueuedMessageDefinition.For<ExecuteFormPublication>(
            "forms.execute-publication",
            [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)],
            requiresKeyRing: true,
            runsAsPlatform: true,
            queue: "forms"),
    ];
}
