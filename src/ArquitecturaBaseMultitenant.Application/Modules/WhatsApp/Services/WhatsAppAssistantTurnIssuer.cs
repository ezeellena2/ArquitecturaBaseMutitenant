using System.Diagnostics;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Encola la nueva frontera de la ráfaga en la misma UoW que guarda el mensaje entrante.</summary>
internal sealed class WhatsAppAssistantTurnIssuer(IMessageQueue queue, WhatsAppModulePolicy module, IConversationAgentReader agent)
{
    internal async Task ScheduleAsync(Guid organizationId, WhatsAppChat chat, WhatsAppChatMessage message, DateTime nowUtc, CancellationToken ct)
    {
        if (message.MediaKind == WhatsAppMediaKind.Audio && message.Transcript is null)
        {
            chat.DeferAssistantBurstUntilTranscribed();
            return;
        }
        var content = message.Kind == WhatsAppChatMessageKind.Text ? message.Text : message.Transcript;
        if (string.IsNullOrWhiteSpace(content) || !await module.IsAssistantCurrentEnabledAsync(ct)) return;
        var manual = chat.AttentionMode == WhatsAppAttentionMode.Person;
        if (manual)
        {
            var config = await agent.GetRuntimeAsync(ct);
            if (config.IsFailure || config.Value.Profile is null) return;
        }

        var traceParent = Activity.Current is { IdFormat: ActivityIdFormat.W3C, Id.Length: WhatsAppChat.AssistantTraceParentLength } activity
            ? activity.Id : null;
        if (chat.ScheduleAssistantBurst(message.Id, nowUtc, traceParent, manual) is not { } dueAtUtc) return;
        await queue.SendAsync(new RunWhatsAppAssistantTurn(organizationId, chat.Id, message.Id, dueAtUtc, manual), dueAtUtc - nowUtc, ct);
    }
}
