using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>
/// Consumidor y emisor de la señal <see cref="DrainOutbox"/> que despierta el drenaje de <c>OutboxMessages</c>
/// (ADR 0076, KAN-401 y KAN-422).
/// </summary>
public interface IOutboxDrainService : IQueuedMessageConsumer<DrainOutbox>
{
    /// <summary>Encola una señal <see cref="DrainOutbox"/> inmediata o agendada en su propia unidad de trabajo.</summary>
    Task<Result> EnqueueSignalAsync(TimeSpan? delay, CancellationToken cancellationToken);
}
