using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Escribe la transcripción de un audio y lo que sigue en el chat (el turno del bot o la derivación), y los pasos del audio como
/// ítem del turno de transcripciones de su organización (ADR 0080): el reclamo, el reintento y el cierre sin transcribir.
/// </summary>
internal sealed class WhatsAppChatAudioWriter(IWhatsAppChatAudioReader reader, IWhatsAppChatRepository chats, ITenantContext tenant,
    WhatsAppChatAudioPolicy policy, WhatsAppAssistantTurnIssuer turns, WhatsAppHandoffWriter handoff,
    WhatsAppConversationMessageWriter messages, ITenantSettingsReader preferences, TimeProvider clock)
{
    internal async Task<Result> WriteAsync(TranscribeWhatsAppChatAudio job, string? transcript, CancellationToken ct)
    {
        if (!await policy.CanRunAsync(job, ct) || await chats.GetByIdForUpdateAsync(job.ChatId, ct) is not { } chat ||
            await chats.GetMessageForUpdateAsync(job.ChatId, job.MessageId, ct) is not { } message)
            return Result.Success();
        // Con transcripción o sin ella, el audio deja de esperar su turno (ADR 0080).
        message.CompleteTurnItem();
        if (await reader.FindForTranscriptionAsync(job.ChatId, job.MessageId, await policy.BeforeUtcAsync(ct), ct) is null ||
            !message.RecordTranscription(transcript))
            return Result.Success();
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (chat.AwaitingReply && await reader.IsLatestInboundAsync(job.ChatId, job.MessageId, ct))
        {
            if (message.Transcript is not null)
                await turns.ScheduleAsync(tenant.RequiredTenantId, chat, message, nowUtc, ct);
            else if (chat.AttentionMode == WhatsAppAttentionMode.Assistant)
            {
                var organization = await preferences.FindCurrentAsync(ct);
                var notice = organization is null ? null : WhatsAppTexts.Get("Action.Channel.TranscriptionFailed", organization.DefaultCulture);
                await handoff.WriteAsync(chat, WhatsAppNeedsPersonReason.AudioTranscriptionFailed, notice, nowUtc, ct);
            }
        }
        await messages.NoticeAsync(chat, ct);
        return Result.Success();
    }

    internal Task<OrganizationTurnItem?> ClaimAsync(DateTime nowUtc, DateTime claimedUntilUtc, CancellationToken ct) =>
        chats.ClaimNextDueAsync(WhatsAppTurnItemKind.Transcription, nowUtc, claimedUntilUtc, ct);

    internal Task<DateTime?> FindNextDueAtUtcAsync(CancellationToken ct) =>
        chats.FindNextDueAtUtcAsync(WhatsAppTurnItemKind.Transcription, ct);

    /// <summary>Anota un intento fallido del audio y la próxima vez que vence.</summary>
    internal async Task<Result> ScheduleRetryAsync(Guid messageId, DateTime nextAttemptAtUtc, CancellationToken ct)
    {
        if (await chats.GetMessageForUpdateAsync(messageId, ct) is { } message) message.ScheduleTurnRetry(nextAttemptAtUtc);
        return Result.Success();
    }

    /// <summary>El audio deja de esperar su turno sin transcribirse (el asistente apagado, el audio que ya no corresponde).</summary>
    internal async Task<Result> CompleteAsync(Guid messageId, CancellationToken ct)
    {
        if (await chats.GetMessageForUpdateAsync(messageId, ct) is { } message) message.CompleteTurnItem();
        return Result.Success();
    }
}
