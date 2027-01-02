using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Última comprobación de lo que sale a nombre de la cuenta vinculada: una propuesta de Formularios o la respuesta de su Asistente. Corre
/// con el envío y el chat bloqueados y relee los permisos con esa cuenta.
/// </summary>
internal sealed class WhatsAppLinkedDeliveryGuard(IWhatsAppConversationLinkRepository links, ILinkedChannelCapabilityReadOnlyScope linkedScope,
    WhatsAppPersonQuestionResolver questions, WhatsAppPersonTextBuilder texts, WhatsAppPersonQuestionWriter writer, TimeProvider clock)
{
    internal static bool IsPerson(WhatsAppAssistantAction action) =>
        action.Kind is WhatsAppPersonActionKind.Answer or WhatsAppPersonActionKind.Consent or WhatsAppPersonActionKind.Terms
            or WhatsAppPersonActionKind.Attended or WhatsAppPersonActionKind.Result;

    /// <summary>Dice que no se guardó porque ese chat ya no puede: no nombra nada de la organización y sale aunque el Asistente esté apagado.</summary>
    internal static bool IsRefusal(WhatsAppAssistantAction action) => action.Kind == WhatsAppPersonActionKind.Result
        && WhatsAppPersonQuestionWriter.Read(action)?.Outcome is WhatsAppPersonOutcome.NotAllowed or WhatsAppPersonOutcome.Taken or WhatsAppPersonOutcome.Off;

    /// <summary>
    /// La respuesta sale aunque a Internos lo atiendan personas, pero solo si hoy se armaría igual: mismo permiso, mismos datos a la vista,
    /// mismas opciones y un número que no está también en un celular. Si algo cambió, la reemplaza un aviso sin datos.
    /// </summary>
    internal async Task<bool> CanSendPersonAsync(WhatsAppAssistantAction action, WhatsAppChat chat, WhatsAppOutboundMessage message, Guid? sendingChannelId,
        CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (action.ConsolidatedAtUtc is not null || chat.Inbox != WhatsAppInbox.Internal || chat.ChannelId != sendingChannelId || chat.WaId != message.To
            || !chat.IsWindowOpen(nowUtc) || message.ReplyExpiresAtUtc <= nowUtc || message.DeliveryExpiresAtUtc <= nowUtc) return false;
        if (action.Kind is not (WhatsAppPersonActionKind.Answer or WhatsAppPersonActionKind.Result) || IsRefusal(action)) return true;
        if (WhatsAppPersonQuestionWriter.Read(action) is not { } details || chat.MemberUserId != details.Grant.UserId) return false;
        if (action.Kind == WhatsAppPersonActionKind.Result)
        {
            var allowed = await linkedScope.RunForLinkedAccountAsync<WhatsAppLinkedActionRequester, WhatsAppPersonOutcome>(details.Grant.UserId,
                (requester, token) => requester.CheckDeliveryAsync(details, token), ct);
            if (allowed.IsSuccess && allowed.Value != details.Outcome) await writer.ReplaceAsync(chat, action, details, allowed.Value, ct);
            return allowed.IsSuccess && allowed.Value == details.Outcome;
        }
        // Los demás textos no llevan datos de la organización.
        if (details.Outcome != WhatsAppPersonOutcome.Answer || details.Receipt() is not { } receipt) return true;

        var (outcome, answer) = await questions.ReadAnswerAsync(receipt, ct);
        if (outcome == WhatsAppPersonOutcome.Answer && (await texts.AnswerAsync(chat, answer!, receipt.ConversationId, ct)).Phone == message.Body) return true;
        if (outcome is { } changed)
            await writer.ReplaceAsync(chat, action, details, changed == WhatsAppPersonOutcome.Answer ? WhatsAppPersonOutcome.InApp : changed, ct);
        return false;
    }

    internal async Task<bool> CanSendProposalAsync(WhatsAppAssistantAction action, WhatsAppChat chat, WhatsAppOutboundMessage message,
        Guid? sendingChannelId, CancellationToken ct)
    {
        if (action.ConsolidatedAtUtc is not null || chat.ChannelId != sendingChannelId || chat.WaId != message.To
            || chat.AttentionMode != WhatsAppAttentionMode.Assistant || chat.AssistantTeamMenuOutboxId is not null
            || WhatsAppAssistantActionDetails.Read(action.Details)?.Text is not { } summary || summary != message.Body
            || (WhatsAppAuthoringButtonPolicy.Open(action) ?? WhatsAppAuthoringButtonPolicy.OpenImport(action)) is not { } proposal
            || proposal.Spreadsheet is { } source && (source.OwnerId != proposal.RequestedByUserId
                || source.ConversationId != chat.Id || source.MessageId != action.TurnId)
            || chat.Inbox == WhatsAppInbox.Internal && chat.MemberUserId != proposal.RequestedByUserId
            || await links.GetByChatAsync(chat.Id, ct) is not { State: WhatsAppConversationLinkState.Linked } link
            || link.AccountId != proposal.RequestedByUserId || link.LinkedAtUtc > proposal.RequestedAtUtc) return false;

        var access = await linkedScope.RunForLinkedAccountAsync<WhatsAppAuthoringDeliveryGuard, bool>(proposal.RequestedByUserId,
            (guard, token) => guard.CheckAsync(proposal, chat.WaId, token), ct);
        return access.IsSuccess && access.Value;
    }
}
