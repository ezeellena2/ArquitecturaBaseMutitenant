using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Files;

internal sealed class StoredFileCleanupService(IStoredFileCleanupReader reader, IStoredFileRepository repository, IFileStore files,
    IUnitOfWork unitOfWork, IMessageQueue queue, ITenantContext tenant, TimeProvider clock, ILogger<StoredFileCleanupService> logger)
    : IStoredFileCleanupService
{
    public Task<Result> ConsumeAsync(DeleteStoredFiles message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "StoredFileDeleteReleased", async () =>
        {
            if (tenant.TenantKind == TenantKind.Personal || message.TenantId != tenant.TenantId)
                throw new InvalidOperationException("The active scope does not own these files.");

            var candidates = await reader.ListReleasedFilesAsync(message.FileIds, ct);
            if (candidates.Count == 0) return Result.Success();

            // El borrado es repetible. La fila queda liberada hasta que terminen ambos efectos.
            foreach (var candidate in candidates)
            {
                await files.DeleteAsync(candidate.StorageKey, ct);
                if (candidate.ThumbnailKey is { } thumbnail) await files.DeleteAsync(thumbnail, ct);
            }

            return await unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                await repository.DeleteReleasedAsync(candidates.Select(candidate => candidate.Id).ToArray(), token);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);
        });

    public Task<Result<RetentionCursor?>> RequeueReleasedPageAsync(DateTime cutoffUtc, RetentionCursor? after, CancellationToken ct) =>
        OperationLog.RunQuietAsync<RetentionCursor?>(logger, clock, "StoredFileRequeueReleasedPage", () =>
            unitOfWork.ExecuteInTransactionAsync<Result<RetentionCursor?>>(async token =>
            {
                var page = await reader.ListReleasedPageAsync(cutoffUtc, after, token);
                if (page.Count > 0)
                    await queue.SendAsync(new DeleteStoredFiles(tenant.TenantId, page.Select(file => file.Id).ToArray()), token);

                var next = page.Count == StoredFileCleanupPolicy.BatchSize
                    ? new RetentionCursor(page[^1].AtUtc, page[^1].Id)
                    : null;
                return Result.Success<RetentionCursor?>(next);
            }, CommitPolicy.OnSuccess, ct));
}
