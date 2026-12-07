using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using Wolverine;
using Wolverine.Attributes;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>
/// Adaptador genérico que Wolverine descubre explícitamente para cada mensaje registrado en
/// <see cref="QueuedMessageCatalog"/>, delegando la ejecución en <see cref="QueuedMessageRunner"/> (ADR 0076 §4).
/// </summary>
[WolverineHandler]
public sealed class QueuedMessageConsumerAdapter<TMessage>
    where TMessage : class, IQueuedMessage
{
    public Task HandleAsync(
        TMessage message,
        QueuedMessageRunner runner,
        IMessageContext context,
        CancellationToken cancellationToken) =>
        runner.ExecuteAsync(message, context, cancellationToken);
}
