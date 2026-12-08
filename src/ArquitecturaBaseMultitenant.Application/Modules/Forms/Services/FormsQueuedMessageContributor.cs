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

    public IEnumerable<QueuedMessageDefinition> Messages { get; } =
    [
        QueuedMessageDefinition.For<ExecuteFormPublication>(
            "forms.execute-publication",
            [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)],
            requiresKeyRing: true,
            runsAsPlatform: true,
            queue: "forms",
            executionTimeout: PublicationExecutionTimeout),
    ];
}
