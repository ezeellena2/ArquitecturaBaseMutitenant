using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormActionService : IQueuedMessageConsumer<ExecuteFormAction>, IQueuedMessageConsumer<ReconcileFormAction>
{
    Task<Result> EnqueueRescueAsync(DateTime createdBeforeUtc, int limit, CancellationToken ct);
}
