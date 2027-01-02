using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Declara el trabajo durable de WhatsApp y sus colas (ADR 0076 §4): las descargas y los avisos en <c>whatsapp</c>, el bot en
/// <c>whatsappassistant</c> y las transcripciones en la suya (KAN-706), con turno por organización lo que llega en ráfaga (ADR 0080).
/// </summary>
internal sealed class WhatsAppQueuedMessageContributor : IQueuedMessageContributor, IWorkFunctionContributor
{
    public IEnumerable<WorkFunction> Functions { get; } =
    [
        new("whatsapp.chats", true, WhatsAppTexts.ResourceManager),
        new("whatsapp.assistant", true, WhatsAppTexts.ResourceManager),
        new("whatsapp.broadcasts", true, WhatsAppTexts.ResourceManager, RequiredFeature: WhatsAppFeature.Key),
        new("whatsapp.templates", false, WhatsAppTexts.ResourceManager),
        new("whatsapp.forms", true, WhatsAppTexts.ResourceManager),
    ];

    private static readonly TimeSpan[] DefaultRetries =
    [
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(30),
        TimeSpan.FromMinutes(2),
    ];

    private static readonly IReadOnlyList<TimeSpan> WaitingRetries =
        QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1));

    /// <summary>
    /// El plazo de un tramo de difusiones: el tiempo en que puede empezar otra tanda y el de la última, que le pregunta el tope a Meta.
    /// </summary>
    private static readonly TimeSpan BroadcastTimeout = TimeSpan.FromMinutes(2);

    /// <summary>El tramo del turno de descargas: 5 archivos o 20 s, lo que llegue primero (ADR 0080 §2).</summary>
    internal const int ChatMediaFilesPerTurn = 5;

    internal static readonly TimeSpan ChatMediaTurnDuration = TimeSpan.FromSeconds(20);

    /// <summary>
    /// El tramo del turno del asistente: 5 ráfagas o 30 s. El plazo del turno (5 min) deja terminar la ráfaga que empezó a
    /// tiempo, que espera a la IA hasta 2 minutos.
    /// </summary>
    internal const int AssistantBurstsPerTurn = 5;

    /// <summary>
    /// Los turnos del bot de una misma organización a la vez (KAN-706): una persona espera la respuesta, así que 50 chats a la
    /// vez no se contestan en serie. Queda por debajo del paralelismo de <c>whatsappassistant</c>
    /// (<see cref="WhatsAppModule.AssistantParallelMessages"/>), para que una organización nunca ocupe todos los lugares de la copia.
    /// </summary>
    internal const int AssistantLanesPerOrganization = 4;

    internal static readonly TimeSpan AssistantTurnDuration = TimeSpan.FromSeconds(30);

    internal static readonly TimeSpan AssistantTurnTimeout = TimeSpan.FromMinutes(5);

    /// <summary>El tramo de las transcripciones: 3 audios o 30 s; cada una puede tardar hasta 2 minutos.</summary>
    internal const int AudiosPerTurn = 3;

    internal static readonly TimeSpan TranscriptionTurnDuration = TimeSpan.FromSeconds(30);

    internal static readonly TimeSpan TranscriptionTurnTimeout = TimeSpan.FromMinutes(5);

    /// <summary>El tramo de las copias de avisos: 20 avisos o 10 s; cada copia es una escritura en la base.</summary>
    internal const int NoticesPerTurn = 20;

    internal static readonly TimeSpan NoticeTurnDuration = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Los sobres por ítem que publica la versión anterior durante un despliegue (ADR 0060): esta versión los atiende de a uno
    /// y ya no los publica; se borran en el despliegue siguiente.
    /// </summary>
    private const string LegacyEnvelope = "Sobre por ítem de la versión anterior durante el despliegue (ADR 0060): esta versión ya no lo publica, publica el turno de la organización (ADR 0080, KAN-705 y KAN-706).";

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
                typeof(PlatformWhatsAppChatFile))) with { Function = "whatsapp.chats", ResolvesTenantKind = true },
        QueuedMessageDefinition.For<DrainWhatsAppInbound>(
            "whatsapp.drain-inbound",
            DefaultRetries,
            requiresKeyRing: true,
            runsAsPlatform: true,
            queue: WhatsAppModule.InboundQueueName,
            executionTimeout: TimeSpan.FromMinutes(3),
            fairness: QueuedMessageFairness.Bounded("Una señal de drenaje de Plataforma por aviso de Meta, reintento o reactivación, y una por vuelta de cada organización en pausa; la entrada se drena por lotes acotados.")) with { Function = "whatsapp.chats", IsDrainSignal = true, OwnedByPlatform = true },
        QueuedMessageDefinition.For<RunWhatsAppAssistantTurns>(
            "whatsapp.run-assistant-turns", DefaultRetries, requiresKeyRing: true, queue: WhatsAppModule.AssistantQueueName,
            executionTimeout: AssistantTurnTimeout,
            fairness: QueuedMessageFairness.PerOrganizationTurn(AssistantBurstsPerTurn, AssistantTurnDuration, DefaultRetries,
                typeof(WhatsAppChat)).WithLanesPerOrganization(AssistantLanesPerOrganization)) with { Function = "whatsapp.assistant", ResolvesTenantKind = true },
        QueuedMessageDefinition.For<RunWhatsAppAssistantTurn>(
            "whatsapp.run-assistant-turn", DefaultRetries, requiresKeyRing: true, queue: WhatsAppModule.AssistantQueueName,
            executionTimeout: TimeSpan.FromMinutes(2),
            fairness: QueuedMessageFairness.Bounded(LegacyEnvelope)) with { Function = "whatsapp.assistant" },
        QueuedMessageDefinition.For<TranscribeWhatsAppChatAudios>(
            "whatsapp.transcribe-chat-audios", DefaultRetries, requiresKeyRing: true, queue: WhatsAppModule.TranscriptionQueueName,
            executionTimeout: TranscriptionTurnTimeout,
            fairness: QueuedMessageFairness.PerOrganizationTurn(AudiosPerTurn, TranscriptionTurnDuration, DefaultRetries,
                typeof(WhatsAppChatMessage))) with { Function = "whatsapp.chats", ResolvesTenantKind = true },
        QueuedMessageDefinition.For<TranscribeWhatsAppChatAudio>(
            "whatsapp.transcribe-chat-audio", DefaultRetries, requiresKeyRing: true, queue: WhatsAppModule.AssistantQueueName,
            executionTimeout: TimeSpan.FromMinutes(2),
            fairness: QueuedMessageFairness.Bounded(LegacyEnvelope)) with { Function = "whatsapp.chats" },
        QueuedMessageDefinition.For<PrepareWhatsAppFormDocument>("whatsapp.prepare-form-document",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            requiresKeyRing: true, queue: WhatsAppModule.AssistantQueueName, executionTimeout: AssistantTurnTimeout,
            fairness: QueuedMessageFairness.PerItemUntilTurn("Uno por documento que llega por WhatsApp: una organización los recibe en ráfaga; pasa a turno en KAN-705 (ADR 0080).")) with
            { Function = "whatsapp.forms", ResolvesTenantKind = true, OnInterruption = QueuedMessageInterruption.Retry },
        // Repetirlos no repite nada: la pregunta entra con la clave de su mensaje y la respuesta deja una sola fila por turno.
        QueuedMessageDefinition.For<AskWhatsAppPersonQuestion>(
            "whatsapp.ask-person-question", DefaultRetries, requiresKeyRing: true, queue: WhatsAppModule.AssistantQueueName,
            fairness: QueuedMessageFairness.Bounded("Una por pregunta de un empleado, con su cupo diario del Asistente como tope.")) with
            { Function = "whatsapp.assistant", ResolvesTenantKind = true, OnInterruption = QueuedMessageInterruption.Retry },
        QueuedMessageDefinition.For<DeliverWhatsAppPersonAnswer>(
            "whatsapp.deliver-person-answer", DefaultRetries, requiresKeyRing: true, queue: WhatsAppModule.AssistantQueueName,
            fairness: QueuedMessageFairness.Bounded("Una por pregunta admitida de un empleado, cuando termina su turno.")) with
            { Function = "whatsapp.assistant", ResolvesTenantKind = true, OnInterruption = QueuedMessageInterruption.Retry },
        QueuedMessageDefinition.For<ResumeWhatsAppPersonQuestion>(
            "whatsapp.resume-person-question", DefaultRetries, requiresKeyRing: true, runsAsPlatform: true, queue: WhatsAppModule.AssistantQueueName,
            fairness: QueuedMessageFairness.Bounded("Una cada vez que una persona permite su Asistente en un chat.")) with
            { Function = "whatsapp.assistant", OnInterruption = QueuedMessageInterruption.Retry },
        // Repetirlo no guarda otra vez: el intento deja su comprobante y cada toque se contesta una sola vez. Los reintentos pasan de los diez
        // minutos en los que todavía se guarda, para que el último le diga a la persona qué pasó.
        QueuedMessageDefinition.For<SaveWhatsAppAssistantAction>(
            "whatsapp.save-assistant-action", QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(20)),
            requiresKeyRing: true, queue: WhatsAppModule.AssistantQueueName,
            fairness: QueuedMessageFairness.Bounded("Una por botón que toca un empleado en lo que le preparó su Asistente, con su cupo diario como tope de propuestas.")) with
            { Function = "whatsapp.assistant", ResolvesTenantKind = true, OnInterruption = QueuedMessageInterruption.Retry },
        QueuedMessageDefinition.For<SyncWhatsAppTemplates>(
            "whatsapp.sync-templates",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            requiresKeyRing: true, queue: "whatsapp",
            executionTimeout: TimeSpan.FromMinutes(3),
            fairness: QueuedMessageFairness.Bounded("Una por alta o baja de plantilla y cuenta, por conexión o reactivación, cada diez minutos al abrir la pantalla y una por día si la pasada diaria la toma una copia que no puede hacerla."))
            with { Function = "whatsapp.templates", ResolvedBy = QueuedMessageResolution.LaterByOrganization, RetriesFailures = true, OnInterruption = QueuedMessageInterruption.Retry },
        QueuedMessageDefinition.For<TriggerWhatsAppBroadcast>(
            "whatsapp.trigger-broadcast",
            WaitingRetries,
            requiresKeyRing: true,
            queue: "whatsapp",
            executionTimeout: BroadcastTimeout,
            fairness: QueuedMessageFairness.Bounded("Una señal para el inicio y otra para el cierre de cada difusión, y una cada veinte tandas mientras le quede por mandar; los envíos salen por el outbox, que reparte por organización."))
            // Repetirla no repite un envío: cada tanda pasa sus destinatarios de pendientes a encolados junto con sus mensajes.
            with { Function = "whatsapp.broadcasts", ResolvedBy = QueuedMessageResolution.SameSubject, IsDrainSignal = true, RetriesFailures = true },
        QueuedMessageDefinition.For<CheckWhatsAppBroadcasts>(
            "whatsapp.check-broadcasts",
            WaitingRetries,
            requiresKeyRing: true,
            queue: "whatsapp",
            executionTimeout: BroadcastTimeout,
            fairness: QueuedMessageFairness.Bounded("A lo sumo una sin empezar por organización, con la marca del turno: la más temprana reemplaza a la que esperaba el cupo. Cada una trabaja un tramo y, si queda más, sigue otra al final de la cola. Al arrancar una copia, a la hora y al acortar la vigencia, una más por organización con difusiones abiertas, que solo vuelve a dejar los avisos."))
            with { Function = "whatsapp.broadcasts", ResolvedBy = QueuedMessageResolution.LaterByOrganization, RetriesFailures = true, OnInterruption = QueuedMessageInterruption.Retry },
        QueuedMessageDefinition.For<RecheckWhatsAppBroadcasts>(
            "whatsapp.recheck-broadcasts",
            WaitingRetries,
            requiresKeyRing: true,
            runsAsPlatform: true,
            queue: "whatsapp",
            fairness: QueuedMessageFairness.Bounded("Una por cambio del módulo, de la organización, de un número o de una plantilla. Al arrancar una copia, a la hora y al acortar la vigencia, una por organización con difusiones abiertas."))
            with { Function = "whatsapp.broadcasts", RetriesFailures = true, OnInterruption = QueuedMessageInterruption.Retry },
        QueuedMessageDefinition.For<CheckWhatsAppFlowDeprecation>(
            "whatsapp.check-flow-deprecation",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            requiresKeyRing: true,
            queue: "whatsapp",
            executionTimeout: TimeSpan.FromMinutes(4),
            fairness: QueuedMessageFairness.Bounded("Una por formulario que cambia y una por cada fecha que espera un retiro. Cada una retira hasta 20 Flows o un minuto, y si queda más sigue otra unos segundos después."))
            // Repetirla no repite un retiro: cada turno se reserva y se cierra con su número, y lo que quedó en duda se consulta antes.
            with { Function = "whatsapp.forms", RetriesFailures = true, OnInterruption = QueuedMessageInterruption.Retry },
        QueuedMessageDefinition.For<ResendLostFlowReply>(
            "whatsapp.resend-lost-flow-reply",
            DefaultRetries,
            requiresKeyRing: true,
            allowsSystemRouting: true,
            fairness: QueuedMessageFairness.PerItemUntilTurn("Una por respuesta de Flow que Meta perdió: una falla del proveedor la trae en ráfaga para una organización. Su recibo es un WhatsAppMessage global, cuyos Attempts y NextAttemptAtUtc son del envío: pasa a turno cuando tenga una fila propia de la organización (KAN-705, ADR 0080).")) with
            { Function = "whatsapp.forms", OnInterruption = QueuedMessageInterruption.Retry },
        QueuedMessageDefinition.For<CheckWhatsAppWaitingNotices>(
            "whatsapp.check-waiting-notices",
            WaitingRetries,
            requiresKeyRing: true,
            fairness: QueuedMessageFairness.Bounded("Una por chat que empieza a esperar y una por equipo que cambia, cada una con a lo sumo un vencimiento pendiente. Al arrancar una copia, volver la organización, prender WhatsApp o cambiar el Asistente se suma una por equipo que todavía no vence y otra para la fecha del Asistente. Un cambio en una cuenta mira lo vencido una vez y no agenda nada. Los avisos salen por el outbox."))
            // Repetirla no manda otro correo: la marca del equipo y sus correos se confirman juntos.
            with { Function = "whatsapp.chats", RetriesFailures = true, OnInterruption = QueuedMessageInterruption.Retry },
        QueuedMessageDefinition.For<RecheckWhatsAppWaitingNotices>(
            "whatsapp.recheck-waiting-notices", WaitingRetries, requiresKeyRing: true, runsAsPlatform: true,
            fairness: QueuedMessageFairness.Bounded("Una por cuenta u organización que puede volver a recibir y una por arranque de una copia, a la hora. Cada una reparte hasta cien organizaciones y, si hay más, sigue otra."))
            with { Function = "whatsapp.chats", RetriesFailures = true, OnInterruption = QueuedMessageInterruption.Retry },
        QueuedMessageDefinition.For<CopyWhatsAppFormActionNotices>(
            "whatsapp.copy-form-action-notices", DefaultRetries, requiresKeyRing: true, queue: "whatsapp",
            fairness: QueuedMessageFairness.PerOrganizationTurn(NoticesPerTurn, NoticeTurnDuration, DefaultRetries,
                typeof(WhatsAppChatMessage))) with { Function = "whatsapp.forms", ResolvesTenantKind = true },
        QueuedMessageDefinition.For<CopyWhatsAppFormActionNotice>(
            "whatsapp.copy-form-action-notice", DefaultRetries, requiresKeyRing: true, queue: "whatsapp",
            fairness: QueuedMessageFairness.Bounded(LegacyEnvelope)) with { Function = "whatsapp.forms" },
    ];
}
