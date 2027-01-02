using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using System.Diagnostics;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Corre la frontera de la ráfaga del chat en la misma UoW que guarda el mensaje entrante. La ráfaga pendiente vive en el chat
/// y, si la organización no tiene un turno del asistente vigente (o lo tiene agendado para más tarde), encola uno para cuando
/// vence (ADR 0080): muchos chats a la vez dejan sus ráfagas en sus chats y un solo turno por organización.
/// </summary>
internal sealed class WhatsAppAssistantTurnIssuer(IOrganizationTurnQueue turns, WhatsAppModulePolicy module, WhatsAppAgentResolver resolver,
    IEnumerable<IEmployeeAssistantConsent> employees, IMessageQueue queue)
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
        var manual = chat.AttentionMode == WhatsAppAttentionMode.Person;
        if (manual)
        {
            var config = await resolver.ReadStartedAsync(await resolver.ChooseAsync(chat, ct), ct);
            // Sin perfil no hay quien sugiera una respuesta, pero la pregunta de un empleado puede ser para su Asistente.
            if ((config.IsFailure || config.Value.Profile is null) && !await MayAskAsync(chat, ct)) return;
        }

        var traceParent = Activity.Current is { IdFormat: ActivityIdFormat.W3C, Id.Length: WhatsAppChat.AssistantTraceParentLength } activity
            ? activity.Id : null;
        if (chat.ScheduleAssistantBurst(message.Id, nowUtc, traceParent, manual) is not { } dueAtUtc) return;
        var delay = dueAtUtc - nowUtc;
        await turns.TrySendAsync((id, lane) => new RunWhatsAppAssistantTurns(organizationId, id, lane), delay > TimeSpan.Zero ? delay : TimeSpan.Zero, ct);
    }

    /// <summary>
    /// El audio se terminó de transcribir cuando ya había otro mensaje después. Ya no es lo último del chat, así que no abre una ráfaga: si es
    /// de un empleado, deja la señal para que su Asistente lo conteste igual.
    /// </summary>
    internal async Task AskLateAsync(Guid organizationId, WhatsAppChat chat, WhatsAppChatMessage audio, CancellationToken ct)
    {
        if (await MayAskAsync(chat, ct)) await queue.SendAsync(new AskWhatsAppPersonQuestion(organizationId, chat.Id, audio.Id), ct);
    }

    private async Task<bool> MayAskAsync(WhatsAppChat chat, CancellationToken ct) =>
        chat is { Inbox: WhatsAppInbox.Internal, MemberUserId: not null } && employees.SingleOrDefault() is { } employee
        && await employee.IsEnabledAsync(ct);
}
