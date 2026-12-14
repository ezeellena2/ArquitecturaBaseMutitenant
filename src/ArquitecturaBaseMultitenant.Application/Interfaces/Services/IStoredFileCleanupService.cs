using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

public interface IStoredFileCleanupService : IQueuedMessageConsumer<DeleteStoredFiles>
{
    /// <summary>Vuelve a encolar una página de lo liberado sin borrar. Devuelve cuántos archivos tomó.</summary>
    Task<Result<int>> RequeueReleasedPageAsync(DateTime cutoffUtc, CancellationToken ct);
}
