using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Relee el origen y las opciones del número antes de ofrecerlas, entregarlas y admitir una elección.</summary>
internal sealed class WhatsAppDocumentMenuGuard(WhatsAppFormDocumentSource source, IStoredFileReader files,
    IWhatsAppBotReader bots, IWhatsAppTeamRepository teams, WhatsAppAgentResolver agents, WhatsAppFormActionTargetResolver targets,
    IWhatsAppAssistantActionRepository actions)
{
    internal async Task<ConversationTurnMessage?> ReadInputAsync(WhatsAppChat chat, StructuredIncomingDocument incoming, CancellationToken ct)
    {
        if (chat.ChannelId != incoming.ChannelId || chat.IsTaken || chat.AssistantTeamMenuOutboxId is not null ||
            await files.FindActiveAsync(WhatsAppChatMediaPolicy.Use, incoming.FileId, ct) is not
            { MediaType: FileMediaTypes.Pdf or FileMediaTypes.Jpeg or FileMediaTypes.Png } ||
            !await targets.MatchesAsync(chat, incoming.Sender, ct)) return null;
        return await source.FindLatestCaseInputAsync(incoming, ct);
    }

    internal async Task<ConversationAgentConfig?> ReadAgentAsync(WhatsAppChat chat, CancellationToken ct)
    {
        var config = await agents.ReadStartedAsync(await agents.ChooseAsync(chat, ct), ct);
        return config.IsSuccess && config.Value.Profile is not null ? config.Value : null;
    }

    internal async Task<WhatsAppDocumentMenuOption[]> OptionsAsync(WhatsAppChat chat, CancellationToken ct)
    {
        if (chat.Inbox != WhatsAppInbox.Customers || await bots.FindAsync(chat.ChannelId, ct) is not { } bot) return [];
        var ids = bot.Options.Select(row => row.TeamId).OfType<Guid>().Distinct().ToArray();
        var active = ids.Length == 0 ? [] : await teams.ListAsync(ids, ct);
        return [.. bot.Options.Where(row => row.TeamId is null || active.Any(team => team.Id == row.TeamId && team.Inbox == chat.Inbox))
            .Select(row => new WhatsAppDocumentMenuOption(row.Id, row.Label, row.TeamId))];
    }

    internal async Task<bool> CanDeliverAsync(WhatsAppChat chat, WhatsAppAssistantAction action, WhatsAppDocumentMenu menu,
        Guid? channelId, WhatsAppOutboundMessage message, string? text, CancellationToken ct)
    {
        if (chat.ChannelId != channelId || chat.WaId != message.To || chat.TeamId != menu.TeamId ||
            chat.IsTaken || message.Body != text) return false;
        var handoff = action.Kind == nameof(ConversationActionKind.Handoff);
        if (handoff ? chat.NeedsPersonAtUtc != action.DecidedAtUtc : chat.AttentionMode != WhatsAppAttentionMode.Assistant)
            return false;
        if (menu.Options.Count > 0 && message.ListRows is null)
        {
            var previous = await actions.FindAsync(chat.Inbox, chat.Id, action.TurnId, ct);
            return previous?.SelectedButtonPosition is { } index && index < menu.Options.Count &&
                await FindSelectionAsync(chat, action, menu, menu.Options[index], ct) is { } current && current.Reply == text;
        }
        if (await source.FindAsync(chat.Id, action.TurnId, ct) is not { } incoming ||
            incoming.FileId != menu.FileId || incoming.CompanyId != menu.CompanyId || incoming.Sender != menu.Sender ||
            await ReadInputAsync(chat, incoming, ct) is null || await ReadAgentAsync(chat, ct) is not { } config ||
            config.Identity?.Id != action.AgentId) return false;
        return handoff || menu.Options.SequenceEqual(await OptionsAsync(chat, ct));
    }

    internal async Task<WhatsAppBotOption?> FindSelectionAsync(WhatsAppChat chat, WhatsAppAssistantAction action,
        WhatsAppDocumentMenu menu, WhatsAppDocumentMenuOption selected, CancellationToken ct)
    {
        if (chat.Inbox != WhatsAppInbox.Customers || chat.IsTaken || chat.TeamId != menu.TeamId ||
            !await targets.MatchesAsync(chat, menu.Sender, ct) ||
            await source.FindCaptureChannelAsync(chat.Id, menu.CompanyId, menu.Sender, ct) != chat.ChannelId ||
            await ReadAgentAsync(chat, ct) is not { } config || config.Identity?.Id != action.AgentId) return null;

        if (selected.TeamId is { } teamId)
        {
            await teams.LockAsync([teamId], ct);
            if (await teams.ListAsync([teamId], ct) is not [{ Inbox: WhatsAppInbox.Customers }]) return null;
        }
        var bot = await bots.FindAsync(chat.ChannelId, ct);
        return bot?.FindOption(selected.Id) is { } option && option.Label == selected.Label && option.TeamId == selected.TeamId
            ? option : null;
    }
}
