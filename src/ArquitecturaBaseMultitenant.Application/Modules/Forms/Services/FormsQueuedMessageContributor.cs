using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Declara los mensajes durables del módulo Formularios (ADR 0076 §4). La publicación va sola en <c>formpublications</c> (KAN-699):
/// gobierna su plazo con el lease que renueva mientras Meta contesta y la cola solo la corta pasada
/// <see cref="PublicationExecutionTimeout"/>, muy por encima de varias cuentas con Meta lento. Las acciones y los documentos van en
/// <c>forms</c>, con plazos de minutos: la acción se corta a los <see cref="ActionExecutionTimeout"/> (KAN-701), así una que se cuelga
/// libera su lugar y sigue el reintento.
/// </summary>
internal sealed class FormsQueuedMessageContributor : IQueuedMessageContributor
{
    internal static readonly TimeSpan PublicationExecutionTimeout = TimeSpan.FromMinutes(30);
    internal static readonly TimeSpan ActionExecutionTimeout = TimeSpan.FromMinutes(5);
    internal static readonly TimeSpan FormActionFirstReconciliationDelay = TimeSpan.FromSeconds(15);

    public IEnumerable<QueuedMessageDefinition> Messages { get; } =
    [
        QueuedMessageDefinition.For<ExecuteFormPublication>(
            "forms.execute-publication",
            [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)],
            requiresKeyRing: true,
            runsAsPlatform: true,
            queue: "formpublications",
            executionTimeout: PublicationExecutionTimeout,
            fairness: QueuedMessageFairness.Bounded("Una publicación por formulario, con su lease; una organización no publica en ráfaga.")),
        QueuedMessageDefinition.For<ExecuteFormAction>(
            "forms.execute-action",
            [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)],
            requiresKeyRing: true,
            queue: "forms",
            executionTimeout: ActionExecutionTimeout,
            fairness: QueuedMessageFairness.PerItemUntilTurn("Una por acción de cada respuesta: una organización la manda en ráfaga; pasa a turno en KAN-705 (ADR 0080).")),
        QueuedMessageDefinition.For<ReconcileFormAction>(
            "forms.reconcile-action",
            [
                TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(4),
                TimeSpan.FromMinutes(8), TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(15),
            ],
            requiresKeyRing: true,
            queue: "forms",
            fairness: QueuedMessageFairness.PerItemUntilTurn("Una por acción de cada respuesta: una organización la manda en ráfaga; pasa a turno en KAN-705 (ADR 0080).")),
        QueuedMessageDefinition.For<NotifyStalledFormAction>(
            "forms.notify-stalled-action",
            [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)],
            requiresKeyRing: true,
            queue: "forms",
            fairness: QueuedMessageFairness.PerItemUntilTurn("Una por acción de cada respuesta: una organización la manda en ráfaga; pasa a turno en KAN-705 (ADR 0080).")),
        QueuedMessageDefinition.For<ReadFormDocument>("forms.read-document",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            requiresKeyRing: true, queue: "forms", executionTimeout: TimeSpan.FromMinutes(2),
            fairness: QueuedMessageFairness.PerItemUntilTurn("Una lectura por documento: una organización los sube en ráfaga; pasa a turno en KAN-705 (ADR 0080).")) with { ResolvesTenantKind = true },
        QueuedMessageDefinition.For<AutoLoadFormDocument>("forms.auto-load-document",
            [TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(1)],
            requiresKeyRing: true, queue: "forms",
            fairness: QueuedMessageFairness.PerItemUntilTurn("Una carga por documento leído: llega en ráfaga con ellos; pasa a turno en KAN-705 (ADR 0080).")) with { ResolvesTenantKind = true },
        QueuedMessageDefinition.For<ExtractFormDocument>("forms.extract-document",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            requiresKeyRing: true, queue: "forms", executionTimeout: TimeSpan.FromMinutes(2),
            fairness: QueuedMessageFairness.PerItemUntilTurn("Una extracción por documento: una organización los sube en ráfaga; pasa a turno en KAN-705 (ADR 0080).")) with { ResolvesTenantKind = true },
        QueuedMessageDefinition.For<PreparePublishedFormDocumentRereads>("forms.prepare-published-document-rereads",
            [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)], requiresKeyRing: true, queue: "forms",
            fairness: QueuedMessageFairness.PerItemUntilTurn("Una por formulario publicado, que puede releer muchos documentos; pasa a turno en KAN-705 (ADR 0080).")) with { ResolvesTenantKind = true },
    ];
}
