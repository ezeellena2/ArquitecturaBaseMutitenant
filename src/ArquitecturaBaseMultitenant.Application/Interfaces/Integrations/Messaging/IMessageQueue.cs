namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

/// <summary>
/// Encola un <see cref="IQueuedMessage"/> dentro de la transacción activa de <c>IUnitOfWork</c> (ADR 0076 §3).
/// </summary>
public interface IMessageQueue
{
    Task SendAsync<TMessage>(TMessage message, CancellationToken cancellationToken)
        where TMessage : class, IQueuedMessage;

    Task SendAsync<TMessage>(TMessage message, TimeSpan delay, CancellationToken cancellationToken)
        where TMessage : class, IQueuedMessage;
}
