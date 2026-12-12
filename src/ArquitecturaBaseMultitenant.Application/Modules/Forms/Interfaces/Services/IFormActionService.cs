using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormActionService : IQueuedMessageConsumer<ExecuteFormAction>, IQueuedMessageConsumer<ReconcileFormAction>
{
    Task<Result> EnqueueRescueAsync(DateTime createdBeforeUtc, int limit, CancellationToken ct);
    Task<Result<VersionResponse>> RetryAsync(Guid definitionId, Guid recordId, Guid executionId, uint version, CancellationToken ct);
    Task<Result<VersionResponse>> RetryRecipientAsync(Guid definitionId, Guid recordId, Guid executionId, Guid recipientId,
        uint version, CancellationToken ct);
}
