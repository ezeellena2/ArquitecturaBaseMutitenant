using System.Runtime.ExceptionServices;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Files;

internal sealed partial class StoredFileCleanupService(IStoredFileCleanupReader reader, IStoredFileRepository repository, IFileStore files,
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

            // El borrado es repetible. La fila queda liberada hasta que terminen ambos efectos, y un archivo que falla no
            // retiene a los demás del lote: se borran sus filas y después sale la primera falla. El orden cambia en cada intento:
            // si empezara siempre por los mismos, unos pocos colgados gastarían el plazo del lote y los demás no saldrían nunca.
            var order = candidates.ToArray();
            Random.Shared.Shuffle(order);
            var deleted = new List<Guid>(candidates.Count);
            ExceptionDispatchInfo? failure = null;
            foreach (var candidate in order)
            {
                try
                {
                    await DeleteObjectsAsync(candidate, ct);
                    deleted.Add(candidate.Id);
                }
                catch (Exception error)
                {
                    failure ??= ExceptionDispatchInfo.Capture(error);
                    if (ct.IsCancellationRequested) break;
                }
            }

            // Vencido el plazo o al apagarse la copia, lo ya borrado se guarda igual: el próximo intento sigue desde ahí. Si
            // empezara siempre por los mismos, un lote que no entra en el plazo no terminaría nunca.
            using var closing = ct.IsCancellationRequested ? new CancellationTokenSource(StoredFileCleanupPolicy.ProgressGrace, clock) : null;
            if (deleted.Count > 0)
            {
                await unitOfWork.ExecuteInTransactionAsync(async token =>
                {
                    await repository.DeleteReleasedAsync(deleted, token);
                    return Result.Success();
                }, CommitPolicy.OnSuccess, closing?.Token ?? ct);
            }

            failure?.Throw();
            return Result.Success();
        });

    private async Task DeleteObjectsAsync(ReleasedFileRow file, CancellationToken ct)
    {
        using var timeout = new CancellationTokenSource(StoredFileCleanupPolicy.FileTimeout, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
        try
        {
            await files.DeleteAsync(file.StorageKey, linked.Token);
            if (file.ThumbnailKey is { } thumbnail) await files.DeleteAsync(thumbnail, linked.Token);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            throw new TimeoutException("The file storage did not answer in time.");
        }
    }

    public async Task<Result<int>> RequeueReleasedPageAsync(DateTime cutoffUtc, CancellationToken ct)
    {
        IReadOnlyList<RescuedFileRow> page = [];
        var result = await OperationLog.RunQuietAsync<int>(logger, clock, "StoredFileRequeueReleasedPage", () =>
            unitOfWork.ExecuteInTransactionAsync<Result<int>>(async token =>
            {
                page = await repository.ClaimReleasedPageAsync(cutoffUtc, clock.GetUtcNow().UtcDateTime, token);
                if (page.Count > 0)
                    await queue.SendAsync(new DeleteStoredFiles(tenant.TenantId, page.Select(file => file.Id).ToArray()), token);
                return Result.Success(page.Count);
            }, CommitPolicy.OnSuccess, ct));

        // El último intento ya salió: si tampoco borra, la fila queda para revisar.
        if (result.IsSuccess)
        {
            foreach (var file in page.Where(file => file.Attempts >= StoredFileCleanupPolicy.MaxRescueAttempts))
                LogLastAttempt(logger, file.Id);
        }

        return result;
    }

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Released file {FileId} reached its last cleanup attempt; if it stays, it needs a manual review")]
    private static partial void LogLastAttempt(ILogger logger, Guid fileId);
}
