using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Recibe una grabación para transcribirla una sola vez y permite a su dueño consultar el resultado y descargar el audio.</summary>
internal sealed partial class AssistantAudioService(AssistantAudioPolicy policy, AssistantAudioAccessPolicy access, AssistantAudioWriter writer,
    IFileIntake intake, IStoredFileService files, IDurableIdempotencyWriter idempotency, IUnitOfWork unitOfWork, TimeProvider clock, ILogger<AssistantAudioService> logger)
    : IAssistantAudioService
{
    public Task<Result<IdempotentReplayResponse<AssistantAudioAcceptedResponse>>> UploadAsync(AssistantAudioUploadRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<IdempotentReplayResponse<AssistantAudioAcceptedResponse>>(logger, clock, "AssistantAudioUpload",
            () => UploadCoreAsync(request, ct));

    public Task<Result<AssistantAudioStatusResponse>> GetAsync(Guid requestId, CancellationToken ct) =>
        OperationLog.RunAsync<AssistantAudioStatusResponse>(logger, clock, "AssistantAudioGet", async () =>
        {
            var found = await access.FindOwnedAsync(requestId, ct);
            if (found.IsFailure) return found.Error;
            var row = found.Value;
            return new AssistantAudioStatusResponse(row.State)
            {
                Transcript = row.Transcript,
                Error = row.State == AssistantAudioState.Failed ? UnreadableText() : null,
            };
        });

    public Task<Result<StoredFileResponse>> DownloadAsync(Guid requestId, CancellationToken ct) =>
        OperationLog.RunAsync<StoredFileResponse>(logger, clock, "AssistantAudioDownload", async () =>
        {
            var found = await access.FindOwnedAsync(requestId, ct);
            if (found.IsFailure) return found.Error;
            return await files.OpenAsync(AssistantAudio.FileUse, new StoredFileReadTarget(found.Value.FileId, requestId),
                StoredFileVariant.Content, ct);
        });

    private async Task<Result<IdempotentReplayResponse<AssistantAudioAcceptedResponse>>> UploadCoreAsync(AssistantAudioUploadRequest request, CancellationToken ct)
    {
        if (request.RequestId is not { } requestId || requestId == Guid.Empty)
            return FieldErrors.Validation("requestId", ArquitecturaBaseMultitenant.Application.Resources.ValidationTexts.Required);
        if (request.Content is null || request.ByteLength is null or <= 0 or > AssistantTechnicalLimits.MaxAudioBytes)
            return FieldErrors.On(AssistantAudioErrors.Unreadable, "file", UnreadableText());

        var allowed = await access.AuthorizeAsync(ct);
        if (allowed.IsFailure) return allowed.Error;
        var replay = await access.FindOwnedAsync(requestId, ct);
        AssistantFinanceAdmission? finance = null;
        if (replay.IsFailure)
        {
            if (replay.Error.Code != AssistantAudioErrors.NotFound.Code) return replay.Error;
            var prepared = await policy.PrepareAsync(Guid.NewGuid(), ct);
            if (prepared.IsFailure) return prepared.Error;
            finance = prepared.Value;
        }

        // El nombre y MIME enviados por el navegador no deciden la grabación ni su extensión de descarga.
        var received = await intake.IntakeAsync(AssistantAudio.FileUse, request.Content, new DeclaredFile("audio", ByteLength: request.ByteLength),
            AssistantTechnicalLimits.MaxAudioBytes, ct);
        if (received.File is not { } file)
            return FieldErrors.On(AssistantAudioErrors.Unreadable, "file", UnreadableText());

        // Un commit incierto conserva el original en el diario. El barrido verificará el vínculo antes de borrarlo.
        var saved = await unitOfWork.ExecuteInTransactionAsync(
            async token =>
            {
                var current = await access.LockUploadAsync(allowed.Value, token);
                if (current.IsFailure) return Result.Failure<AssistantAudioSaved>(current.Error);
                var committed = await writer.SaveAsync(requestId, allowed.Value, file, finance, token);
                if (committed.IsSuccess) idempotency.Bind(AssistantAudioDurableContributor.ReferenceKind, requestId);
                return committed;
            }, CommitPolicy.OnSuccess, ct);
        try
        {
            if (saved.IsSuccess && saved.Value.Retained) await intake.ConfirmAsync(file, CancellationToken.None);
            else await intake.DiscardAsync(file, CancellationToken.None);
        }
        catch (Exception exception)
        {
            LogJournalFailure(logger, exception.GetType().Name);
        }
        return saved.IsSuccess ? AssistantAudioDurableContributor.Response(saved.Value.Audio) : saved.Error;
    }

    private static string UnreadableText() => AssistantTexts.Get("Assistant.Audio.Unreadable");

    [LoggerMessage(Level = LogLevel.Warning, Message = "An assistant audio remains pending in the file journal ({ExceptionType}).")]
    private static partial void LogJournalFailure(ILogger logger, string exceptionType);
}
