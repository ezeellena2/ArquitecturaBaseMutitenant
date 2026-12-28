using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Declara los mensajes durables del módulo Formularios (ADR 0076 §4). La publicación va sola en <c>formpublications</c> (KAN-699):
/// gobierna su plazo con el lease que renueva mientras Meta contesta y la cola solo la corta pasada
/// <see cref="PublicationExecutionTimeout"/>, muy por encima de varias cuentas con Meta lento. Las acciones y los documentos van en
/// <c>forms</c>, con plazos de minutos: la acción se corta a los <see cref="ActionExecutionTimeout"/> (KAN-701), así una que se cuelga
/// libera su lugar y sigue el reintento. Las acciones van por el turno de cada organización (ADR 0080, KAN-700): lo pendiente vive
/// en <c>FormActionExecutions</c> y en la cola hay a lo sumo un turno por organización, que trabaja un tramo de
/// <see cref="ActionsPerTurn"/> acciones o <see cref="ActionTurnDuration"/> y vuelve al final.
/// </summary>
internal sealed class FormsQueuedMessageContributor : IQueuedMessageContributor, IWorkFunctionContributor
{
    public IEnumerable<WorkFunction> Functions { get; } =
    [
        new("forms.publications", true, FormsTexts.ResourceManager),
        new("forms.actions", true, FormsTexts.ResourceManager),
        new("forms.documents", true, FormsTexts.ResourceManager),
    ];

    internal static readonly TimeSpan PublicationExecutionTimeout = TimeSpan.FromMinutes(30);
    internal static readonly TimeSpan ActionExecutionTimeout = TimeSpan.FromMinutes(5);
    internal static readonly TimeSpan FormActionFirstReconciliationDelay = TimeSpan.FromSeconds(15);

    /// <summary>El tramo del turno de acciones: 10 acciones o 30 s, lo que llegue primero (ADR 0080 §2).</summary>
    internal const int ActionsPerTurn = 10;

    internal static readonly TimeSpan ActionTurnDuration = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Las esperas entre las consultas de una acción en duda, anotadas en su fila (la primera, a los
    /// <see cref="FormActionFirstReconciliationDelay"/>); agotadas, la acción queda «En duda».
    /// </summary>
    internal static readonly IReadOnlyList<TimeSpan> ReconciliationDelays =
    [
        TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(4),
        TimeSpan.FromMinutes(8), TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(15),
    ];

    private const string LegacyEnvelope =
        "Solo llega de la versión anterior durante un despliegue (ADR 0060): esta versión no lo publica, y al consumirlo solo despierta la fila y el turno de la organización.";

    public IEnumerable<QueuedMessageDefinition> Messages { get; } =
    [
        QueuedMessageDefinition.For<ExecuteFormPublication>(
            "forms.execute-publication",
            [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)],
            requiresKeyRing: true,
            runsAsPlatform: true,
            queue: "formpublications",
            executionTimeout: PublicationExecutionTimeout,
            fairness: QueuedMessageFairness.Bounded("Una publicación por formulario, con su lease; una organización no publica en ráfaga.")) with { Function = "forms.publications", ResolvedBy = QueuedMessageResolution.SameWork },
        QueuedMessageDefinition.For<ResumeFormActivation>("forms.resume-activation",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            requiresKeyRing: true, queue: "forms",
            fairness: QueuedMessageFairness.Bounded("Una continuación por página al habilitar Formularios en una organización.")) with
            { Function = "forms.publications", OnInterruption = QueuedMessageInterruption.Retry },
        QueuedMessageDefinition.For<ExecuteFormAction>(
            "forms.execute-action",
            [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)],
            requiresKeyRing: true,
            queue: "forms",
            executionTimeout: ActionExecutionTimeout,
            fairness: QueuedMessageFairness.PerOrganizationTurn(
                ActionsPerTurn,
                ActionTurnDuration,
                [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)],
                typeof(FormActionExecution))) with { Function = "forms.actions" },
        QueuedMessageDefinition.For<ReconcileFormAction>(
            "forms.reconcile-action",
            [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)],
            requiresKeyRing: true,
            queue: "forms",
            fairness: QueuedMessageFairness.Bounded(LegacyEnvelope)) with { Function = "forms.actions" },
        QueuedMessageDefinition.For<NotifyStalledFormAction>(
            "forms.notify-stalled-action",
            [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)],
            requiresKeyRing: true,
            queue: "forms",
            fairness: QueuedMessageFairness.Bounded(LegacyEnvelope)) with { Function = "forms.actions" },
        QueuedMessageDefinition.For<ReadFormDocument>("forms.read-document",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            requiresKeyRing: true, queue: "forms", executionTimeout: TimeSpan.FromMinutes(5),
            fairness: QueuedMessageFairness.PerItemUntilTurn("Una lectura por documento: una organización los sube en ráfaga; pasa a turno en KAN-705 (ADR 0080).")) with
            { Function = "forms.documents", ResolvesTenantKind = true, OnInterruption = QueuedMessageInterruption.RetryThenClose },
        QueuedMessageDefinition.For<AutoLoadFormDocument>("forms.auto-load-document",
            [TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(1)],
            requiresKeyRing: true, queue: "forms",
            fairness: QueuedMessageFairness.PerItemUntilTurn("Una carga por documento leído: llega en ráfaga con ellos; pasa a turno en KAN-705 (ADR 0080).")) with
            { Function = "forms.documents", ResolvesTenantKind = true, OnInterruption = QueuedMessageInterruption.Retry },
        QueuedMessageDefinition.For<ExtractFormDocument>("forms.extract-document",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            requiresKeyRing: true, queue: "forms", executionTimeout: TimeSpan.FromMinutes(5),
            fairness: QueuedMessageFairness.PerItemUntilTurn("Una extracción por documento: una organización los sube en ráfaga; pasa a turno en KAN-705 (ADR 0080).")) with
            { Function = "forms.documents", ResolvesTenantKind = true, OnInterruption = QueuedMessageInterruption.RetryThenClose },
        QueuedMessageDefinition.For<PreparePublishedFormDocumentRereads>("forms.prepare-published-document-rereads",
            [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)], requiresKeyRing: true, queue: "forms",
            fairness: QueuedMessageFairness.PerItemUntilTurn("Una por formulario publicado, que puede releer muchos documentos; pasa a turno en KAN-705 (ADR 0080).")) with
            { Function = "forms.documents", ResolvesTenantKind = true, OnInterruption = QueuedMessageInterruption.Retry },
    ];
}
