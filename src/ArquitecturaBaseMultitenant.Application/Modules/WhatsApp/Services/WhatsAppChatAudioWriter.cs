using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppChatAudioWriter(IWhatsAppChatAudioReader reader, IWhatsAppChatRepository chats, ITenantContext tenant,
    WhatsAppChatAudioPolicy policy, WhatsAppAssistantTurnIssuer turns, WhatsAppHandoffWriter handoff,
    WhatsAppConversationMessageWriter messages, ITenantSettingsReader preferences, TimeProvider clock)
{
    internal async Task<Result> WriteAsync(TranscribeWhatsAppChatAudio job, string? transcript, CancellationToken ct)
    {
        if (!await policy.CanRunAsync(job, ct) || await chats.GetByIdForUpdateAsync(job.ChatId, ct) is not { } chat ||
            await reader.GetMessageForUpdateAsync(job.ChatId, job.MessageId, ct) is not { } message ||
            await reader.FindForTranscriptionAsync(job.ChatId, job.MessageId, await policy.BeforeUtcAsync(ct), ct) is null ||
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
}
