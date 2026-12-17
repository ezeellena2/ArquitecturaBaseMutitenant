using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Speech;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Services.Messaging;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// El trabajo del turno de transcripciones de cada organización (ADR 0080, KAN-706): reclama de a un audio vencido, lo
/// transcribe fuera de la transacción y escribe el resultado, que también lo da por atendido. Si el proveedor de voz pide
/// esperar, el audio anota su reintento en la fila; al agotarse, el chat se deriva como cuando falla la transcripción.
/// </summary>
internal sealed class WhatsAppChatAudioService(IWhatsAppChatAudioReader reader, IStoredFileReader files,
    IFileStore store, ISpeechTranscriber speech, IExclusiveSlots slots, WhatsAppChatAudioPolicy policy,
    WhatsAppChatAudioWriter writer, OrganizationTurnIssuer issuer, IUnitOfWork unitOfWork,
    TimeProvider clock, ILogger<WhatsAppChatAudioService> logger)
    : IWhatsAppChatAudioService
{
    public Task<Result> ConsumeAsync(TranscribeWhatsAppChatAudio job, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "TranscribeWhatsAppChatAudio", async () =>
            await TranscribeAsync(job, ct) == OrganizationTurnItemOutcome.RetryLater
                ? throw new InvalidOperationException("The previous transcription call is still settling.")
                : Result.Success());

    public Task GiveUpAsync(TranscribeWhatsAppChatAudio job, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "GiveUpWhatsAppChatAudio", () =>
            policy.Owns(job) ? WriteAsync(job, null, ct) : Task.FromResult(Result.Success()));

    public Task<OrganizationTurnItem?> ClaimNextDueAsync(DateTime nowUtc, DateTime claimedUntilUtc, CancellationToken ct) =>
        OperationLog.RunQuietValueAsync(logger, clock, "ClaimWhatsAppChatAudio", async () =>
        {
            if (!policy.OwnsScope()) return null;
            var claimed = await unitOfWork.ExecuteInTransactionAsync(async c =>
                Result.Success(await writer.ClaimAsync(nowUtc, claimedUntilUtc, c)), CommitPolicy.OnSuccess, ct);
            return claimed.Value;
        });

    public Task<OrganizationTurnItemOutcome> ProcessAsync(TranscribeWhatsAppChatAudios turn, OrganizationTurnItem item,
        CancellationToken ct) =>
        OperationLog.RunQuietValueAsync(logger, clock, "TranscribeWhatsAppChatAudios", async () =>
            policy.Owns(turn) && await reader.FindChatIdAsync(item.Id, ct) is { } chatId
                ? await TranscribeAsync(new TranscribeWhatsAppChatAudio(turn.TenantId, chatId, item.Id), ct)
                : OrganizationTurnItemOutcome.Done);

    public Task RecordRetryAsync(TranscribeWhatsAppChatAudios turn, OrganizationTurnItem item, DateTime? nextAttemptAtUtc,
        CancellationToken ct) =>
        OperationLog.RunQuietAsync(logger, clock, "RetryWhatsAppChatAudio", () => unitOfWork.ExecuteInTransactionAsync(async c =>
        {
            if (!policy.Owns(turn)) return Result.Success();
            if (nextAttemptAtUtc is { } nextAtUtc) return await writer.ScheduleRetryAsync(item.Id, nextAtUtc, c);

            // Sin más esperas, como el abandono del sobre: el audio queda sin transcribir y el chat se deriva.
            var given = await reader.FindChatIdAsync(item.Id, c) is { } chatId
                ? await writer.WriteAsync(new TranscribeWhatsAppChatAudio(turn.TenantId, chatId, item.Id), null, c)
                : Result.Success();
            return given.IsFailure ? given : await writer.CompleteAsync(item.Id, c);
        }, CommitPolicy.OnSuccess, ct));

    public Task<TimeSpan?> RequeueIfPendingAsync(TranscribeWhatsAppChatAudios turn, Guid turnId, Func<DateTime, TimeSpan> delayUntil, CancellationToken ct) =>
        OperationLog.RunValueAsync(logger, clock, "RequeueWhatsAppChatAudios", async () =>
        {
            await using var send = issuer.Begin<TranscribeWhatsAppChatAudios>();
            send.Settle(await unitOfWork.ExecuteInTransactionAsync(c => send.RequeueAsync(turn, turnId, delayUntil,
                async t => policy.Owns(turn) ? await writer.FindNextDueAtUtcAsync(t) : null, (id, _) => turn with { TurnId = id }, c),
                CommitPolicy.OnSuccess, ct));
            return send.Delay;
        });

    public Task<Result> ResumeTurnAsync(CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "ResumeWhatsAppChatAudios", async () =>
        {
            await using var send = issuer.Begin<TranscribeWhatsAppChatAudios>();
            return send.Settle(await unitOfWork.ExecuteInTransactionAsync(c => send.ResumeAsync(
                policy.OrganizationInScope() is { } organization ? (id, _) => new TranscribeWhatsAppChatAudios(organization, id) : null, c),
                CommitPolicy.OnSuccess, ct));
        });

    private async Task<OrganizationTurnItemOutcome> TranscribeAsync(TranscribeWhatsAppChatAudio job, CancellationToken ct)
    {
        if (!await policy.CanRunAsync(job, ct)) return await CompleteAsync(job, ct);
        await using var slot = await slots.TryTakeAsync("whatsapp-chat-speech", job.MessageId, ct);
        // Otro lo está transcribiendo: el audio vuelve a vencer solo y, si ya quedó transcripto, se cierra entonces.
        if (slot is null) return OrganizationTurnItemOutcome.Done;
        if (await reader.FindForTranscriptionAsync(job.ChatId, job.MessageId, await policy.BeforeUtcAsync(ct), ct) is not { } source)
            return await CompleteAsync(job, ct);
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct, slot.LeaseLost);
        var result = await ReadSpeechAsync(job, source, budget.Token);
        if (result.IsFailure && result.Error.Code == ConversationAgentErrors.RetryableCode)
            return OrganizationTurnItemOutcome.RetryLater;
        await WriteAsync(job, result.IsSuccess ? result.Value : null, ct);
        return OrganizationTurnItemOutcome.Done;
    }

    private async Task<Result<string>> ReadSpeechAsync(TranscribeWhatsAppChatAudio job, WhatsAppChatAudioSourceRow source, CancellationToken ct)
    {
        if (source.FileId is not { } fileId || await files.FindActiveAsync(WhatsAppChatMediaPolicy.Use, fileId, ct) is not { } file)
            return ConversationAgentErrors.ProviderFailed;
        try
        {
            await using var content = await store.OpenReadAsync(file.StorageKey, ct);
            return content is null ? ConversationAgentErrors.ProviderFailed
                : await speech.TranscribeAsync(new SpeechTranscriptionWork(source.OperationId, source.ChannelId, job.MessageId),
                    content, file.MediaType, ct);
        }
        catch (IOException)
        {
            return ConversationAgentErrors.ProviderFailed;
        }
    }

    private async Task<OrganizationTurnItemOutcome> CompleteAsync(TranscribeWhatsAppChatAudio job, CancellationToken ct)
    {
        if (policy.Owns(job))
            await unitOfWork.ExecuteInTransactionAsync(c => writer.CompleteAsync(job.MessageId, c), CommitPolicy.OnSuccess, ct);
        return OrganizationTurnItemOutcome.Done;
    }

    private Task<Result> WriteAsync(TranscribeWhatsAppChatAudio job, string? transcript, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(token => writer.WriteAsync(job, transcript, token), CommitPolicy.OnSuccess, ct);
}
