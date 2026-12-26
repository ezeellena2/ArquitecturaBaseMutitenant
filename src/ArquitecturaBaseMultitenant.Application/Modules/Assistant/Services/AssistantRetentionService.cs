using System.Runtime.ExceptionServices;
using ArquitecturaBaseMultitenant.Application.Common.Files;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Saca del almacén lo que se soltó, una tanda por aviso, y borra por antigüedad lo que la limpieza del día le va pidiendo.
/// </summary>
internal sealed class AssistantRetentionService(AssistantRetentionWriter writer, IAssistantRetentionRepository repository, AssistantAudioCleanupWriter audio,
    IFileStore files, AssistantFileReleaseIssuer releases, IUnitOfWork unitOfWork, TimeProvider clock,
    ILogger<AssistantRetentionService> logger) : IAssistantRetentionService
{
    internal const int FilesPerNotice = 100;

    /// <summary>Fallas seguidas, sin borrar ninguno, para dar por caído al almacén y dejarle el lugar a otro.</summary>
    internal const int FailuresToStop = 3;

    /// <summary>Lo que dura un intento, por debajo del plazo del aviso: lo que ya salió del almacén siempre queda anotado.</summary>
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(90);

    /// <summary>
    /// Borra una tanda de lo soltado en el alcance activo, fuera de la transacción porque es repetible. Si queda más, otro aviso sigue, también
    /// con lo que falló. Cuando ya no adelanta nada, este lanza la falla para que la cola insista: así insiste uno solo.
    /// </summary>
    public Task<Result> ConsumeAsync(DeleteReleasedAssistantFiles message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "DeleteReleasedAssistantFiles", async () =>
        {
            var rows = await repository.SampleCleanupAsync(FilesPerNotice, ct);
            var attempt = await DeleteFilesAsync(rows, ct);
            if (attempt.Deleted.Count > 0)
            {
                var more = rows.Count == FilesPerNotice || attempt.Deleted.Count + attempt.Failed < rows.Count;
                var saved = await unitOfWork.ExecuteInTransactionAsync(async token =>
                {
                    await repository.RemoveCleanupAsync(attempt.Deleted, token);
                    if (more) await releases.RequestAsync(token);
                    return Result.Success();
                }, CommitPolicy.OnSuccess, ct);
                if (saved.IsFailure || more)
                {
                    if (attempt.Failure is { } left) ExceptionLog.Write(logger, nameof(AssistantRetentionService), left.SourceException);
                    return saved;
                }
            }

            attempt.Failure?.Throw();
            return Result.Success();
        });

    public Task<Result> RequestReleasedFilesAsync(CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "RequestReleasedAssistantFiles", async () =>
        {
            if (!await repository.HasCleanupAsync(ct)) return Result.Success();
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

    /// <summary>Uno que falla o que el almacén deja colgado no frena a los demás: sigue anotado.</summary>
    private async Task<(List<Guid> Deleted, int Failed, ExceptionDispatchInfo? Failure)> DeleteFilesAsync(IReadOnlyList<AssistantFileCleanupRow> rows,
        CancellationToken ct)
    {
        var started = clock.GetTimestamp();
        var deleted = new List<Guid>();
        var failed = 0;
        ExceptionDispatchInfo? first = null;
        foreach (var row in rows)
        {
            if (clock.GetElapsedTime(started) >= Budget || deleted.Count == 0 && failed == FailuresToStop) break;
            try
            {
                await files.DeleteWithinAsync(row.StorageKey, StoredFileCleanupPolicy.FileTimeout, clock, ct);
                deleted.Add(row.Id);
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                failed++;
                if (first is null) first = ExceptionDispatchInfo.Capture(exception);
                else ExceptionLog.Write(logger, nameof(AssistantRetentionService), exception);
            }
        }

        return (deleted, failed, first);
    }
}
