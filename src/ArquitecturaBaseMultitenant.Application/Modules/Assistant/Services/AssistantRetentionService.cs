using System.Runtime.ExceptionServices;
using ArquitecturaBaseMultitenant.Application.Common.Files;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantRetentionService(AssistantRetentionWriter writer, IAssistantRetentionRepository repository, AssistantAudioCleanupWriter audio,
    IFileStore files, AssistantFileReleaseIssuer releases, IUnitOfWork unitOfWork, TimeProvider clock,
    ILogger<AssistantRetentionService> logger) : IAssistantRetentionService
{
    private const int FilePageSize = 100;

    /// <summary>
    /// Borra del almacén todo lo soltado en el alcance activo, fuera de la transacción porque es repetible. Uno que falla no frena a los
    /// demás: sigue anotado, y al terminar se lanza su falla para que la cola insista.
    /// </summary>
    public Task<Result> ConsumeAsync(DeleteReleasedAssistantFiles message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "DeleteReleasedAssistantFiles", async () =>
        {
            ExceptionDispatchInfo? first = null;
            for (RetentionCursor? after = null; ;)
            {
                var rows = await repository.ListCleanupAsync(after, ct);
                foreach (var row in rows)
                {
                    try
                    {
                        await files.DeleteWithinAsync(row.StorageKey, StoredFileCleanupPolicy.FileTimeout, clock, ct);
                        await CompleteCleanupAsync(row.Id, ct);
                    }
                    catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
                    {
                        if (first is null) first = ExceptionDispatchInfo.Capture(exception);
                        else ExceptionLog.Write(logger, nameof(AssistantRetentionService), exception);
                    }
                }

                // Avanza por el último intentado: una página entera que falla no frena a la siguiente.
                if (rows.Count < FilePageSize) break;
                after = new RetentionCursor(rows[^1].CreatedAtUtc, rows[^1].Id);
            }

            first?.Throw();
            return Result.Success();
        });

    public Task<Result> RequestReleasedFilesAsync(CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "RequestReleasedAssistantFiles", async () =>
        {
            if ((await repository.ListCleanupAsync(after: null, ct)).Count == 0) return Result.Success();
            return await unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                await releases.RequestAsync(token);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);
        });

    public Task<Result<int>> PurgeAsync(AssistantConversationRetentionRow candidate, DateTime cutoffUtc, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "AssistantConversationRetention", () => unitOfWork.ExecuteInTransactionAsync(async token =>
            Result.Success(await writer.PurgeAsync(candidate, cutoffUtc, token)), CommitPolicy.OnSuccess, ct));

    public Task<Result<int>> PurgeUnboundAttachmentAsync(AssistantUnboundAttachmentRetentionRow candidate, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "AssistantUnboundAttachmentRetention", () => unitOfWork.ExecuteInTransactionAsync(async token =>
            Result.Success(await writer.PurgeUnboundAttachmentAsync(candidate, token)), CommitPolicy.OnSuccess, ct));

    public Task<Result<int>> PurgeUnboundAudioAsync(Guid requestId, DateTime beforeUtc, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "AssistantUnboundAudioRetention", () => unitOfWork.ExecuteInTransactionAsync(async token =>
            Result.Success(await audio.RemoveUnboundAsync(requestId, beforeUtc, token)), CommitPolicy.OnSuccess, ct));

    private Task<Result> CompleteCleanupAsync(Guid id, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            await repository.RemoveCleanupAsync(id, token);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);
}
