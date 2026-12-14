using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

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

    /// <summary>El tramo del turno de descargas: 5 archivos o 20 s, lo que llegue primero (ADR 0080 §2).</summary>
    internal const int ChatMediaFilesPerTurn = 5;

    internal static readonly TimeSpan ChatMediaTurnDuration = TimeSpan.FromSeconds(20);

    public IEnumerable<QueuedMessageDefinition> Messages { get; } =
    [
        QueuedMessageDefinition.For<DownloadChatMedia>(
            "whatsapp.download-chat-media",
            DefaultRetries,
            requiresKeyRing: true,
            queue: "whatsapp",
            executionTimeout: TimeSpan.FromMinutes(2),
            fairness: QueuedMessageFairness.PerOrganizationTurn(
                ChatMediaFilesPerTurn,
                ChatMediaTurnDuration,
                QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
                typeof(WhatsAppChatFile),
                typeof(PlatformWhatsAppChatFile))) with { ResolvesTenantKind = true },
        QueuedMessageDefinition.For<DrainWhatsAppInbound>(
            "whatsapp.drain-inbound",
            DefaultRetries,
            requiresKeyRing: true,
            runsAsPlatform: true,
            queue: WhatsAppModule.InboundQueueName,
            executionTimeout: TimeSpan.FromMinutes(3),
            fairness: QueuedMessageFairness.Bounded("Una señal de drenaje de Plataforma; la entrada se drena por lotes acotados.")),
        QueuedMessageDefinition.For<RunWhatsAppAssistantTurn>(
            "whatsapp.run-assistant-turn", DefaultRetries, requiresKeyRing: true, queue: WhatsAppModule.AssistantQueueName,
            executionTimeout: TimeSpan.FromMinutes(2),
            fairness: QueuedMessageFairness.PerItemUntilTurn("Uno por ráfaga de cada chat: con muchos chats a la vez, una organización lo manda en ráfaga aunque tenga tope diario; pasa a turno en KAN-705 (ADR 0080).")),
        QueuedMessageDefinition.For<TranscribeWhatsAppChatAudio>(
            "whatsapp.transcribe-chat-audio", DefaultRetries, requiresKeyRing: true, queue: WhatsAppModule.AssistantQueueName,
            executionTimeout: TimeSpan.FromMinutes(2),
            fairness: QueuedMessageFairness.PerItemUntilTurn("Uno por audio entrante: una organización lo recibe en ráfaga; pasa a turno en KAN-705 (ADR 0080).")),
        QueuedMessageDefinition.For<PrepareWhatsAppFormDocument>("whatsapp.prepare-form-document",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            requiresKeyRing: true, queue: WhatsAppModule.AssistantQueueName,
            fairness: QueuedMessageFairness.PerItemUntilTurn("Uno por documento que llega por WhatsApp: una organización los recibe en ráfaga; pasa a turno en KAN-705 (ADR 0080).")) with { ResolvesTenantKind = true },
        QueuedMessageDefinition.For<SyncWhatsAppTemplates>(
            "whatsapp.sync-templates", DefaultRetries, requiresKeyRing: true, queue: "whatsapp",
            executionTimeout: TimeSpan.FromMinutes(3),
            fairness: QueuedMessageFairness.Bounded("Una por número conectado y, al abrir la pantalla, como mucho una cada diez minutos por cuenta."))
            with { RetriesFailures = true },
        QueuedMessageDefinition.For<TriggerWhatsAppBroadcast>(
            "whatsapp.trigger-broadcast",
            DefaultRetries,
            requiresKeyRing: true,
            queue: "whatsapp",
            fairness: QueuedMessageFairness.Bounded("Una señal por difusión programada; los envíos salen por el outbox, que reparte por organización.")),
        QueuedMessageDefinition.For<CheckWhatsAppFlowDeprecation>(
            "whatsapp.check-flow-deprecation",
            DefaultRetries,
            requiresKeyRing: true,
            queue: "whatsapp",
            executionTimeout: TimeSpan.FromMinutes(2),
            fairness: QueuedMessageFairness.Bounded("Una revisión por formulario de Meta publicado, que una organización no publica en ráfaga.")),
        QueuedMessageDefinition.For<ResendLostFlowReply>(
            "whatsapp.resend-lost-flow-reply",
            DefaultRetries,
            requiresKeyRing: true,
            allowsSystemRouting: true,
            fairness: QueuedMessageFairness.PerItemUntilTurn("Una por respuesta de Flow que Meta perdió: una falla del proveedor la trae en ráfaga para una organización; pasa a turno en KAN-705 (ADR 0080).")),
        QueuedMessageDefinition.For<CheckWhatsAppWaitingNotices>(
            "whatsapp.check-waiting-notices",
            DefaultRetries,
            requiresKeyRing: true,
            fairness: QueuedMessageFairness.Bounded("Una señal por organización, agendada una vez por vencimiento; los avisos salen por el outbox.")),
        QueuedMessageDefinition.For<CopyWhatsAppFormActionNotice>(
            "whatsapp.copy-form-action-notice", DefaultRetries, requiresKeyRing: true, queue: "whatsapp",
            fairness: QueuedMessageFairness.PerItemUntilTurn("Uno por aviso de cada acción de una respuesta: una organización lo manda en ráfaga; pasa a turno en KAN-705 (ADR 0080).")),
    ];
}
