using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Declara el mensaje durable del módulo Formularios (<c>forms.execute-publication</c> en la cola dedicada <c>forms</c>,
/// KAN-427, ADR 0076 §4). La publicación gobierna su plazo con el lease que renueva mientras Meta contesta; la cola solo la corta
/// pasada <see cref="PublicationExecutionTimeout"/>, muy por encima de varias cuentas con Meta lento.
/// </summary>
internal sealed class FormsQueuedMessageContributor : IQueuedMessageContributor
{
    internal static readonly TimeSpan PublicationExecutionTimeout = TimeSpan.FromMinutes(30);
    internal static readonly TimeSpan FormActionFirstReconciliationDelay = TimeSpan.FromSeconds(15);

    public IEnumerable<QueuedMessageDefinition> Messages { get; } =
    [
        QueuedMessageDefinition.For<ExecuteFormPublication>(
            "forms.execute-publication",
            [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)],
            requiresKeyRing: true,
            runsAsPlatform: true,
            queue: "forms",
            executionTimeout: PublicationExecutionTimeout),
        QueuedMessageDefinition.For<ExecuteFormAction>(
            "forms.execute-action",
            [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)],
            requiresKeyRing: true,
            queue: "forms"),
        QueuedMessageDefinition.For<ReconcileFormAction>(
            "forms.reconcile-action",
            [
                TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(4),
                TimeSpan.FromMinutes(8), TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(15),
            ],
            requiresKeyRing: true,
            queue: "forms"),
        QueuedMessageDefinition.For<NotifyStalledFormAction>(
            "forms.notify-stalled-action",
            [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)],
            requiresKeyRing: true,
            queue: "forms"),
        QueuedMessageDefinition.For<ReadFormDocument>("forms.read-document",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            requiresKeyRing: true, queue: "forms", executionTimeout: TimeSpan.FromMinutes(2)) with { ResolvesTenantKind = true },
        QueuedMessageDefinition.For<AutoLoadFormDocument>("forms.auto-load-document",
            [TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(1)],
            requiresKeyRing: true, queue: "forms") with { ResolvesTenantKind = true },
        QueuedMessageDefinition.For<ExtractFormDocument>("forms.extract-document",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            requiresKeyRing: true, queue: "forms", executionTimeout: TimeSpan.FromMinutes(2)) with { ResolvesTenantKind = true },
        QueuedMessageDefinition.For<PreparePublishedFormDocumentRereads>("forms.prepare-published-document-rereads",
            [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)], requiresKeyRing: true, queue: "forms") with { ResolvesTenantKind = true },
    ];
}
