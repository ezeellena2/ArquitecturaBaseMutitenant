using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Speech;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppChatAudioService(IWhatsAppChatAudioReader reader, IStoredFileReader files,
    IFileStore store, ISpeechTranscriber speech, IExclusiveSlots slots, WhatsAppChatAudioPolicy policy,
    WhatsAppChatAudioWriter writer, IUnitOfWork unitOfWork,
    TimeProvider clock, ILogger<WhatsAppChatAudioService> logger)
    : IWhatsAppChatAudioService
{
    public Task<Result> ConsumeAsync(TranscribeWhatsAppChatAudio job, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "TranscribeWhatsAppChatAudio", () => TranscribeAsync(job, ct));

    public Task GiveUpAsync(TranscribeWhatsAppChatAudio job, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "GiveUpWhatsAppChatAudio", () =>
            policy.Owns(job) ? WriteAsync(job, null, ct) : Task.FromResult(Result.Success()));

    private async Task<Result> TranscribeAsync(TranscribeWhatsAppChatAudio job, CancellationToken ct)
    {
        if (!await policy.CanRunAsync(job, ct)) return Result.Success();
        await using var slot = await slots.TryTakeAsync("whatsapp-chat-speech", job.MessageId, ct);
        if (slot is null) return Result.Success();
        if (await reader.FindForTranscriptionAsync(job.ChatId, job.MessageId, await policy.BeforeUtcAsync(ct), ct) is not { } source)
            return Result.Success();
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct, slot.LeaseLost);
        var result = await ReadSpeechAsync(job, source, budget.Token);
        if (result.IsFailure && result.Error.Code == ConversationAgentErrors.RetryableCode)
            throw new InvalidOperationException("The previous transcription call is still settling.");
        return await WriteAsync(job, result.IsSuccess ? result.Value : null, ct);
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

    private Task<Result> WriteAsync(TranscribeWhatsAppChatAudio job, string? transcript, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(token => writer.WriteAsync(job, transcript, token), CommitPolicy.OnSuccess, ct);
}
