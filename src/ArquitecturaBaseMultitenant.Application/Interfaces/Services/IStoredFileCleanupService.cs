using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

public interface IStoredFileCleanupService : IQueuedMessageConsumer<DeleteStoredFiles>
{
    Task<Result<RetentionCursor?>> RequeueReleasedPageAsync(DateTime cutoffUtc, RetentionCursor? after, CancellationToken ct);
}
