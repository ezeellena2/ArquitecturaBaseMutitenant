using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

/// <summary>
/// Consumidor y reencolador de rescate de <see cref="ExecuteFormPublication"/> sobre la cola dedicada <c>forms</c>
/// (KAN-427, ADR 0076 §4 y §5).
/// </summary>
public interface IFormPublicationExecutionService : IQueuedMessageConsumer<ExecuteFormPublication>
{
    Task<Result> EnqueueRescueAsync(IReadOnlyList<Guid> publicationIds, CancellationToken cancellationToken);
}
