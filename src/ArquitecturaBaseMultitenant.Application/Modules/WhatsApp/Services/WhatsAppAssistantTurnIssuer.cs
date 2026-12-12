using System.Diagnostics;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Encola la nueva frontera de la ráfaga en la misma UoW que guarda el mensaje entrante.</summary>
internal sealed class WhatsAppAssistantTurnIssuer(IMessageQueue queue, WhatsAppModulePolicy module, WhatsAppAgentResolver resolver)
{
    internal async Task ScheduleAsync(Guid organizationId, WhatsAppChat chat, WhatsAppChatMessage message, DateTime nowUtc, CancellationToken ct)
    {
        if (chat.AssistantTeamMenuOutboxId is not null) return;
        if (message.MediaKind == WhatsAppMediaKind.Audio && message.Transcript is null)
        {
            chat.DeferAssistantBurstUntilTranscribed();
            return;
        }
        var content = message.Kind == WhatsAppChatMessageKind.Text ? message.Text : message.Transcript;
        if (string.IsNullOrWhiteSpace(content) || !await module.IsAssistantCurrentEnabledAsync(ct)) return;
        var agentId = await resolver.ChooseAsync(chat, ct);
        var manual = chat.AttentionMode == WhatsAppAttentionMode.Person;
        if (manual)
        {
            var config = await resolver.ReadStartedAsync(agentId, ct);
            if (config.IsFailure || config.Value.Profile is null) return;
        }

        var traceParent = Activity.Current is { IdFormat: ActivityIdFormat.W3C, Id.Length: WhatsAppChat.AssistantTraceParentLength } activity
            ? activity.Id : null;
        if (chat.ScheduleAssistantBurst(message.Id, nowUtc, traceParent, manual) is not { } dueAtUtc) return;
        var turn = new RunWhatsAppAssistantTurn(organizationId, chat.Id, message.Id, dueAtUtc, manual) { AgentId = agentId };
        await queue.SendAsync(turn, dueAtUtc - nowUtc, ct);
    }
}
