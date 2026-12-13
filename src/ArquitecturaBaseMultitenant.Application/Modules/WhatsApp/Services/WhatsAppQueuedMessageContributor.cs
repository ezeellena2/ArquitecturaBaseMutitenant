using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Declara el trabajo durable de WhatsApp y reserva su propia cola para las descargas de adjuntos (ADR 0076 §4).
/// </summary>
internal sealed class WhatsAppQueuedMessageContributor : IQueuedMessageContributor
{
    private static readonly TimeSpan[] DefaultRetries =
    [
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(30),
        TimeSpan.FromMinutes(2),
    ];

    public IEnumerable<QueuedMessageDefinition> Messages { get; } =
    [
        QueuedMessageDefinition.For<DownloadChatMedia>(
            "whatsapp.download-chat-media",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            requiresKeyRing: true,
            queue: "whatsapp",
            executionTimeout: TimeSpan.FromMinutes(2)) with { ResolvesTenantKind = true },
        QueuedMessageDefinition.For<DrainWhatsAppInbound>(
            "whatsapp.drain-inbound",
            DefaultRetries,
            requiresKeyRing: true,
            runsAsPlatform: true,
            executionTimeout: TimeSpan.FromMinutes(3)),
        QueuedMessageDefinition.For<RunWhatsAppAssistantTurn>(
            "whatsapp.run-assistant-turn", DefaultRetries, requiresKeyRing: true, queue: WhatsAppModule.AssistantQueueName,
            executionTimeout: TimeSpan.FromMinutes(2)),
        QueuedMessageDefinition.For<TranscribeWhatsAppChatAudio>(
            "whatsapp.transcribe-chat-audio", DefaultRetries, requiresKeyRing: true, queue: WhatsAppModule.AssistantQueueName,
            executionTimeout: TimeSpan.FromMinutes(2)),
        QueuedMessageDefinition.For<PrepareWhatsAppFormDocument>("whatsapp.prepare-form-document",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            requiresKeyRing: true, queue: WhatsAppModule.AssistantQueueName) with { ResolvesTenantKind = true },
        QueuedMessageDefinition.For<TriggerWhatsAppBroadcast>(
            "whatsapp.trigger-broadcast",
            DefaultRetries,
            requiresKeyRing: true),
        QueuedMessageDefinition.For<CheckWhatsAppFlowDeprecation>(
            "whatsapp.check-flow-deprecation",
            DefaultRetries,
            requiresKeyRing: true,
            executionTimeout: TimeSpan.FromMinutes(2)),
        QueuedMessageDefinition.For<ResendLostFlowReply>(
            "whatsapp.resend-lost-flow-reply",
            DefaultRetries,
            requiresKeyRing: true,
            allowsSystemRouting: true),
        QueuedMessageDefinition.For<CheckWhatsAppWaitingNotices>(
            "whatsapp.check-waiting-notices",
            DefaultRetries,
            requiresKeyRing: true),
        QueuedMessageDefinition.For<CopyWhatsAppFormActionNotice>(
            "whatsapp.copy-form-action-notice", DefaultRetries, requiresKeyRing: true, queue: "whatsapp"),
    ];
}
