using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Guarda la marca de elección y su efecto bajo los mismos bloqueos de chat y acción de la entrada.</summary>
internal sealed class WhatsAppResponseMenuIssuer(WhatsAppReplyIssuer replies, WhatsAppConversationMessageWriter messages,
    WhatsAppRecipientCultureResolver cultures, IWhatsAppAssistantActionRepository actions, WhatsAppHandoffWriter handoff,
    IWhatsAppAssistantFormOfferIssuer forms, ITenantSettingsReader settings, WhatsAppAssistantCounterGuard counter)
{
    internal async Task ReplyAsync(WhatsAppResponseSelection choice, WhatsAppResponseMenu menu, string? answer, CancellationToken ct)
    {
        var chat = choice.Chat;
        if (await replies.PrepareAssistantAsync(chat, ct) is not { IsSuccess: true } window) return;
        var culture = await cultures.ResolveAsync(chat.Inbox, chat.MemberUserId, chat.WaId, ct);
        var list = menu.Rows is not null;
        var text = answer ?? WhatsAppTexts.Get(list ? "Menu.Title" : "Menu.Changed", culture);
        if (!choice.Select()) return;

        var action = choice.Decide(ConversationActionKind.ExactReply, menu, text);
        var buttons = menu.Interactive && !list ? WhatsAppResponseMenu.Buttons(action.Id, culture) : null;
        var id = replies.IssueAssistant(chat, window.Value, text, buttons, tracked: true,
            list ? WhatsAppTexts.Get("Menu.Open", culture) : null, menu.ListRows(action.Id, culture));
        var message = await messages.AddOutboundAsync(chat, WhatsAppChatMessageKind.Text, null, null, text, id, null, choice.AtUtc, ct);
        action.SealDelivery(message.Id, id);
        actions.Add(action);
    }

    internal async Task RequestAsync(WhatsAppResponseSelection choice, CancellationToken ct)
    {
        var chat = choice.Chat;
        var text = choice.Scope.Config.Profile?.HandoffMessage ??
            WhatsAppTexts.Get("Menu.Handoff", await cultures.ResolveAsync(chat.Inbox, chat.MemberUserId, chat.WaId, ct));
        if (!choice.Select()) return;

        var action = choice.Decide(ConversationActionKind.Handoff, choice.Scope.Menu with { Interactive = false }, text);
        if (await handoff.WriteAsync(chat, WhatsAppNeedsPersonReason.RequestedPerson, text, choice.AtUtc, ct, tracked: true) is { } receipt)
            action.SealDelivery(receipt.MessageId, receipt.OutboxMessageId);
        actions.Add(action);
    }

    internal async Task OfferAsync(WhatsAppResponseSelection choice, WhatsAppResponseMenuRow row, CancellationToken ct)
    {
        if (row is not { DefinitionId: { } definition, VersionId: { } version }) return;

        // Un botón anterior de «preguntar» ya reservó la oferta al hacer la pregunta.
        WhatsAppAssistantReservation? reservation = null;
        if (choice.PrepaidMessageId is null)
        {
            if (await settings.FindCurrentAsync(ct) is not { } organization) return;
            var limits = ConversationCasePolicy.LimitsFor(choice.Scope.Config, choice.Scope.Inbox);
            var plan = new WhatsAppPlannedAction(new(null, ConversationActionKind.OfferForm, definition, null, null, [], []),
                WhatsAppConversationCharge.Offer);
            var admission = await counter.TryReserveAsync(choice.Chat.Id, organization.DefaultTimeZoneId, [plan], limits, ct);
            if (admission.LimitReached is not null) return;
            reservation = admission.Reservations[plan.Charge];
        }

        var sent = await forms.IssueAsync(choice.Chat, definition, version, [], choice.Source.AgentId, ct);
        if (sent.IsFailure)
        {
            if (reservation is not null) await counter.ReleaseAsync(reservation, ct);
            if (sent.Error.Code is WhatsAppErrors.ChatFormUnavailableCode or WhatsAppErrors.FlowNotPublishedForNumberCode)
                await ReplyAsync(choice, choice.Scope.Menu, null, ct);
            return;
        }

        if (!choice.Select()) throw Invariant.Broken("The locked choice changed while issuing a form.");
        var menu = choice.Scope.Menu with { Answer = row, Interactive = false };
        var action = choice.Decide(ConversationActionKind.OfferForm, menu, null);
        action.SealDelivery(sent.Value.MessageId, sent.Value.OutboxMessageId);
        if (reservation is not null)
            action.SealQuota((int)reservation.Key.Purpose, reservation.Key.WindowKey, reservation.Key.SubjectHash);
        actions.Add(action);
    }
}

/// <summary>La misma elección da origen a una única salida. No se confía en el título que vuelve del proveedor.</summary>
internal sealed record WhatsAppResponseSelection(WhatsAppChat Chat, WhatsAppAssistantAction Source, int Position,
    WhatsAppResponseMenuScope Scope, DateTime AtUtc, Guid? PrepaidMessageId = null)
{
    internal bool Select() => Source.TrySelectButton(Position);

    internal WhatsAppAssistantAction Decide(ConversationActionKind kind, WhatsAppResponseMenu menu, string? text)
    {
        var details = new WhatsAppAssistantActionDetails(text, null, null) { ResponseMenu = menu };
        return WhatsAppAssistantAction.Decide(Chat.Id, PrepaidMessageId ?? Source.Id, 0, kind.ToString(),
            PrepaidMessageId is null ? null : Source.CaseId, menu.Answer?.DefinitionId, details.Write(), AtUtc, Source.AgentId);
    }

    public override string ToString() => nameof(WhatsAppResponseSelection);
}
