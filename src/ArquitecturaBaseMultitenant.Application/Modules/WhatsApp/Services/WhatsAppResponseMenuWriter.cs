using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Resuelve una selección ya ofrecida sin inferir de nuevo ni interpretar el texto recibido como una instrucción.</summary>
internal sealed class WhatsAppResponseMenuWriter(WhatsAppResponseMenuGuard guard, WhatsAppResponseMenuBuilder builder,
    WhatsAppResponseMenuIssuer issuer, IWhatsAppTeamRepository teams, Predicate<WhatsAppChat> canOffer)
{
    internal async Task ApplyAsync(WhatsAppChat chat, WhatsAppInboundChannel channel, WhatsAppAssistantAction source,
        WhatsAppResponseMenu menu, int position, DateTime nowUtc, CancellationToken ct)
    {
        if (!menu.Interactive || channel.Id != menu.ChannelId || channel.CompanyId != menu.CompanyId ||
            !Pending(source, nowUtc) || await guard.ReadAsync(chat, source.AgentId, false, ct) is not { } scope ||
            !scope.Matches(menu) || scope.Channel.PhoneNumberId != channel.PhoneNumberId) return;

        var choice = new WhatsAppResponseSelection(chat, source, position, WithEmission(chat, scope), nowUtc);
        if (menu.Rows is null)
        {
            if (position == 0) await OpenAsync(choice, 0, ct);
            else if (position == 1) await issuer.RequestAsync(choice, ct);
            return;
        }
        if (position >= menu.Rows.Count) return;
        var row = menu.Rows[position];
        if (row.Person) await issuer.RequestAsync(choice, ct);
        else if (row.More) await OpenAsync(choice, menu.Offset + position, ct);
        else if (row.Option is { } selected) await AnswerAsync(choice, row, selected, ct);
        else if (row.DefinitionId is not null) await OfferAsync(choice, row, ct);
    }

    internal async Task ApplyPrepaidAsync(WhatsAppChat chat, Guid messageId, WhatsAppAssistantAction source, int position,
        Guid definitionId, Guid versionId, DateTime nowUtc, CancellationToken ct)
    {
        if (!Pending(source, nowUtc) || await guard.ReadAsync(chat, source.AgentId, false, ct) is not { } scope) return;
        var choice = new WhatsAppResponseSelection(chat, source, position, WithEmission(chat, scope), nowUtc, messageId);
        await OfferAsync(choice, new(DefinitionId: definitionId, VersionId: versionId), ct);
    }

    private WhatsAppResponseMenuScope WithEmission(WhatsAppChat chat, WhatsAppResponseMenuScope scope) =>
        scope with { Menu = scope.Menu with { Interactive = canOffer(chat) } };

    private async Task OpenAsync(WhatsAppResponseSelection choice, int offset, CancellationToken ct)
    {
        var page = await builder.PageAsync(choice.Chat, choice.Scope, offset, ct);
        // Una lista ya ofrecida se puede recorrer al volver atrás. Un aviso por opción retirada respeta el apagado.
        await issuer.ReplyAsync(choice, page with { Interactive = true }, null, ct);
    }

    private async Task AnswerAsync(WhatsAppResponseSelection choice, WhatsAppResponseMenuRow row, WhatsAppDocumentMenuOption selected,
        CancellationToken ct)
    {
        if (selected.TeamId is { } target) await teams.LockAsync([target], ct);
        var option = await builder.OptionAsync(choice.Chat, selected, ct);
        if (option?.TeamId is { } team)
        {
            if (choice.Select()) choice.Chat.RouteToTeam(team);
            return;
        }
        var menu = choice.Scope.Menu;
        if (option?.Reply is not null) menu = menu with { Answer = row, Interactive = false };
        await issuer.ReplyAsync(choice, menu, option?.Reply, ct);
    }

    private async Task OfferAsync(WhatsAppResponseSelection choice, WhatsAppResponseMenuRow row, CancellationToken ct)
    {
        var available = await builder.FormsAsync(choice.Chat, choice.Scope, ct);
        var current = available.FirstOrDefault(item => item.DefinitionId == row.DefinitionId && item.VersionId == row.VersionId);
        if (current is null || choice.PrepaidMessageId is null && current != row)
            await issuer.ReplyAsync(choice, choice.Scope.Menu, null, ct);
        else await issuer.OfferAsync(choice, current, ct);
    }

    private static bool Pending(WhatsAppAssistantAction source, DateTime nowUtc) =>
        source is { ProviderAttemptAtUtc: not null, SelectedButtonPosition: null, ConsolidatedAtUtc: null } &&
        source.DecidedAtUtc + WhatsAppChatBase.Window > nowUtc;
}
