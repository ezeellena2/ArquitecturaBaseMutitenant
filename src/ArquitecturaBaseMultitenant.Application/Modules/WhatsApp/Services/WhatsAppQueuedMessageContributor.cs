using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Declara el mensaje durable <c>whatsapp.drain-inbound</c> en la cola <c>work</c> (ADR 0076 §4, KAN-423).
/// </summary>
internal sealed class WhatsAppQueuedMessageContributor : IQueuedMessageContributor
{
    public IEnumerable<QueuedMessageDefinition> Messages { get; } =
    [
        QueuedMessageDefinition.For<DrainWhatsAppInbound>(
            "whatsapp.drain-inbound",
            [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2)],
            requiresKeyRing: true,
            runsAsPlatform: true),
    ];
}
