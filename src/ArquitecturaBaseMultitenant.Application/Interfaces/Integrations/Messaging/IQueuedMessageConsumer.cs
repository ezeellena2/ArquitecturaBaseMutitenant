using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

/// <summary>
/// Consumidor de un <see cref="IQueuedMessage"/> implementado por un servicio de Application (ADR 0076 §4).
/// </summary>
public interface IQueuedMessageConsumer<in TMessage>
    where TMessage : class, IQueuedMessage
{
    Task<Result> ConsumeAsync(TMessage message, CancellationToken ct);

    Task GiveUpAsync(TMessage message, CancellationToken ct) => Task.CompletedTask;
}
