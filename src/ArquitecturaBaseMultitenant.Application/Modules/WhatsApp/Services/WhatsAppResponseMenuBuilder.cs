using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Arma una página de opciones vigentes del número y de formularios ofrecibles a ese destinatario.</summary>
internal sealed class WhatsAppResponseMenuBuilder(WhatsAppDocumentMenuGuard menus, IWhatsAppTeamRepository teams,
    IWhatsAppBotReader bots, IStructuredFormSource forms, IWhatsAppFlowBindingReader bindings,
    IWhatsAppAssistantTurnReader turns, WhatsAppRecipientCultureResolver cultures, TimeProvider clock)
{
    internal async Task<WhatsAppResponseMenu> PageAsync(WhatsAppChat chat, WhatsAppResponseMenuScope scope, int offset, CancellationToken ct)
    {
        var options = await menus.OptionsAsync(chat, ct);
        var available = await FormsAsync(chat, scope, ct);
        var remaining = options.Select(option => new WhatsAppResponseMenuRow(Option: option))
            .Concat(available).Skip(offset).Take(WhatsAppFeature.MaxMenuOptions).ToList();

        // En toda página hay lugar para pedir una persona y, si quedan filas, para seguir leyendo.
        if (remaining.Count == WhatsAppFeature.MaxMenuOptions)
        {
            remaining.RemoveRange(remaining.Count - 2, 2);
            remaining.Add(new(More: true));
        }
        remaining.Add(new(Person: true));
        return scope.Menu with { Offset = offset, Rows = remaining };
    }

    internal async Task<bool> MatchesAsync(WhatsAppChat chat, Guid actionId, WhatsAppResponseMenu menu,
        WhatsAppOutboundMessage message, CancellationToken ct)
    {
        var culture = await cultures.ResolveAsync(chat.Inbox, chat.MemberUserId, chat.WaId, ct);
        if (menu.Rows is null)
            return message.ListRows is null && message.ReplyButtons is { } buttons && buttons.SequenceEqual(WhatsAppResponseMenu.Buttons(actionId, culture));
        return message.ReplyButtons is null && message.ListButton == WhatsAppTexts.Get("Menu.Open", culture) &&
            message.ListRows is { } rows && rows.SequenceEqual(menu.ListRows(actionId, culture)!);
    }

    internal async Task<WhatsAppBotOption?> OptionAsync(WhatsAppChat chat, WhatsAppDocumentMenuOption selected, CancellationToken ct)
    {
        if (chat.Inbox != WhatsAppInbox.Customers) return null;
        if (selected.TeamId is { } team && await teams.ListAsync([team], ct) is not [{ Inbox: WhatsAppInbox.Customers }]) return null;

        var option = (await bots.FindAsync(chat.ChannelId, ct))?.FindOption(selected.Id);
        return option is not null && option.Label == selected.Label && option.TeamId == selected.TeamId ? option : null;
    }

    internal async Task<WhatsAppResponseMenuRow[]> FormsAsync(WhatsAppChat chat, WhatsAppResponseMenuScope scope, CancellationToken ct)
    {
        if (!ConversationCasePolicy.Allows(scope.Config, scope.Inbox, ConversationActionKind.OfferForm)) return [];
        var candidates = await forms.ListOfferCandidatesAsync(scope.Menu.Sender, ct);
        if (candidates.Count == 0) return [];

        var published = await bindings.ListPublishedVersionIdsAsync([.. candidates.Select(item => item.VersionId)], scope.Channel.WabaId, ct);
        var days = ConversationCasePolicy.LimitsFor(scope.Config, scope.Inbox).ReofferDeclinedAfterDays;
        DateTime? cutoff = days is { } period ? clock.GetUtcNow().UtcDateTime.AddDays(-period) : null;
        var declined = await turns.ListDeclinedFormsAsync(chat.Id, [.. candidates.Select(item => item.DefinitionId)], cutoff, ct);
        return [.. candidates.Where(item => published.Contains(item.VersionId) && !declined.Contains(item.DefinitionId))
            .Select(item => new WhatsAppResponseMenuRow(DefinitionId: item.DefinitionId, VersionId: item.VersionId, Name: item.Name))];
    }
}
