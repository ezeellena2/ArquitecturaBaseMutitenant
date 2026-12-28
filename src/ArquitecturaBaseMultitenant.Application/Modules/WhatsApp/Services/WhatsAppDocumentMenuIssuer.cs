using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Encola una respuesta localizada junto con la decisión y la reserva del cupo de la conversación.</summary>
internal sealed class WhatsAppDocumentMenuIssuer(WhatsAppReplyIssuer replies, WhatsAppConversationMessageWriter messages,
    WhatsAppRecipientCultureResolver cultures, ITenantSettingsReader settings, WhatsAppAssistantCounterGuard counter,
    IWhatsAppAssistantActionRepository actions, WhatsAppHandoffWriter handoff)
{
    internal async Task OfferAsync(WhatsAppChat chat, StructuredIncomingDocument incoming, ConversationAgentConfig config,
        WhatsAppDocumentMenu menu, DateTime nowUtc, CancellationToken ct)
    {
        if (await settings.FindCurrentAsync(ct) is not { } organization ||
            await replies.PrepareAssistantAsync(chat, ct) is not { IsSuccess: true } window) return;
        var culture = await cultures.ResolveAsync(chat.Inbox, chat.MemberUserId, chat.WaId, ct);
        var list = menu.Options.Count > 0;
        var text = WhatsAppTexts.Get(list ? "Document.NoForm" : "Document.NoOptions", culture);
        var limits = ConversationCasePolicy.LimitsFor(config, incoming.Inbox);
        if (WhatsAppReplyPolicy.Check(text, limits.MaxReplyLength).IsFailure) return;
        var reply = new WhatsAppPlannedAction(new(null, ConversationActionKind.ExactReply, null, text, null, [], []),
            WhatsAppConversationCharge.Reply);
        var admission = await counter.TryReserveAsync(chat.Id, organization.DefaultTimeZoneId, [reply], limits, ct);
        if (admission.LimitReached is not null) return;

        var details = new WhatsAppAssistantActionDetails(text, null, null) { DocumentMenu = menu };
        var action = WhatsAppAssistantAction.Decide(chat.Id, incoming.MessageId, 0, reply.Kind.ToString(), null, null,
            details.Write(), nowUtc, config.Identity?.Id);
        var id = replies.IssueAssistant(chat, window.Value, text, null, tracked: true,
            list ? WhatsAppTexts.Get("Bot.MenuButton", culture) : null,
            list ? [.. menu.Options.Select((option, position) =>
                new WhatsAppReplyButton(WhatsAppDocumentChoicePayload.Create(action.Id, position), option.Label))] : null);
        var message = await messages.AddOutboundAsync(chat, WhatsAppChatMessageKind.Text, null, null, text, id, null, nowUtc, ct);
        action.SealDelivery(message.Id, id);
        var reservation = admission.Reservations[reply.Charge].Key;
        action.SealQuota((int)reservation.Purpose, reservation.WindowKey, reservation.SubjectHash);
        actions.Add(action);
    }

    internal async Task HandoffAsync(WhatsAppChat chat, StructuredIncomingDocument incoming, ConversationAgentConfig config,
        DateTime nowUtc, CancellationToken ct)
    {
        var text = config.Profile?.HandoffMessage;
        var details = new WhatsAppAssistantActionDetails(text, null, null)
        {
            DocumentMenu = new(incoming.FileId, incoming.CompanyId, chat.TeamId, incoming.Sender, []),
        };
        var action = WhatsAppAssistantAction.Decide(chat.Id, incoming.MessageId, 0, nameof(ConversationActionKind.Handoff),
            null, null, details.Write(), nowUtc, config.Identity?.Id);
        if (await handoff.WriteAsync(chat, WhatsAppNeedsPersonReason.RequestedPerson, text, nowUtc, ct, tracked: true) is { } sent)
            action.SealDelivery(sent.MessageId, sent.OutboxMessageId);
        actions.Add(action);
    }

    internal async Task ReplyAsync(WhatsAppChat chat, WhatsAppAssistantAction choice, WhatsAppDocumentMenu menu,
        int position, string text, DateTime nowUtc, CancellationToken ct)
    {
        // Sin cupo o conexión se puede volver a elegir. La marca y la salida se confirman juntas.
        if (await replies.PrepareAssistantAsync(chat, ct) is not { IsSuccess: true } window ||
            !choice.TrySelectButton(position)) return;
        var details = new WhatsAppAssistantActionDetails(text, null, null) { DocumentMenu = menu };
        var action = WhatsAppAssistantAction.Decide(chat.Id, choice.Id, 0, nameof(ConversationActionKind.ExactReply),
            null, null, details.Write(), nowUtc, choice.AgentId);
        var id = replies.IssueAssistant(chat, window.Value, text, null, tracked: true);
        var message = await messages.AddOutboundAsync(chat, WhatsAppChatMessageKind.Text, null, null, text, id, null, nowUtc, ct);
        action.SealDelivery(message.Id, id);
        actions.Add(action);
    }
}
