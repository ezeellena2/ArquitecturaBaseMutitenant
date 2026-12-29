using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Autoriza con los datos vigentes al ofrecer, al elegir y justo antes de entregar una respuesta del menú.</summary>
internal sealed class WhatsAppResponseMenuGuard(WhatsAppAssistantTurnPolicy policy, IWhatsAppFormDocumentReader conversations,
    WhatsAppFormActionTargetResolver targets, WhatsAppDocumentMenuGuard agents, IWhatsAppChannelRepository channels,
    IWhatsAppTeamReader teams, ITimeZoneService zones, WhatsAppResponseMenuBuilder builder, TimeProvider clock)
{
    internal async Task<WhatsAppResponseMenuScope?> ReadAsync(WhatsAppChat chat, Guid? agentId, bool handoff, CancellationToken ct)
    {
        var scope = await ReadCurrentAsync(chat, handoff, ct);
        return scope?.Config.Identity?.Id == agentId ? scope : null;
    }

    internal async Task<WhatsAppResponseMenuScope?> ReadCurrentAsync(WhatsAppChat chat, bool handoff, CancellationToken ct)
    {
        if (chat.IsTaken || chat.AssistantTeamMenuOutboxId is not null || !chat.IsWindowOpen(clock.GetUtcNow().UtcDateTime) ||
            !handoff && chat.AttentionMode != WhatsAppAttentionMode.Assistant || !await policy.CanRunAsync(ct)) return null;
        if (await conversations.FindConversationAsync(chat.Id, ct) is not { } row || row.ChannelId != chat.ChannelId ||
            row.SenderPhone != chat.WaId || row.Inbox != chat.Inbox ||
            await channels.GetAsync(chat.ChannelId, ct) is not { IsDisconnected: false } channel || channel.CompanyId != row.CompanyId)
            return null;

        var sender = row.Inbox switch
        {
            WhatsAppInbox.Internal when row.MemberUserId is { } user => StructuredRecipient.Member(user),
            WhatsAppInbox.Customers when row.CustomerId is { } contact => StructuredRecipient.Contact(contact),
            _ => null,
        };
        if (sender is null || !await targets.MatchesAsync(chat, sender, ct) ||
            chat.TeamId is { } team && (await teams.FindOrganizationAsync(team, ct))?.Inbox != chat.Inbox ||
            await agents.ReadAgentAsync(chat, ct) is not { } config ||
            config.Identity is { IsActive: false }) return null;
        var menu = new WhatsAppResponseMenu(channel.Id, row.CompanyId, chat.TeamId, sender, config.Version, config.KnowledgeVersion, false);
        return new(menu, config, channel);
    }

    internal async Task<bool> CanDeliverAsync(WhatsAppChat chat, WhatsAppAssistantAction action, WhatsAppResponseMenu menu,
        Guid? channelId, WhatsAppOutboundMessage message, string? text, CancellationToken ct)
    {
        var handoff = action.Kind == nameof(ConversationActionKind.Handoff);
        if (chat.ChannelId != channelId || message.ChannelId != channelId || chat.WaId != message.To ||
            handoff && (chat.AttentionMode != WhatsAppAttentionMode.Person || chat.NeedsPersonAtUtc != action.DecidedAtUtc) ||
            await ReadAsync(chat, action.AgentId, handoff, ct) is not { } scope || !scope.Matches(menu) ||
            scope.Channel.PhoneNumberId != message.PhoneNumberId ||
            (await WhatsAppServiceReplyPolicy.VerifyAsync(scope.Channel, chat.WindowOpenUntilUtc, clock.GetUtcNow().UtcDateTime,
                channels, zones, ct)).IsFailure) return false;

        // El saludo y los avisos del canal también son textos exactos, pero no ejecutan un caso configurado.
        if (action.CaseId is not null && action.Kind == nameof(ConversationActionKind.ExactReply) &&
            !ConversationCasePolicy.Allows(scope.Config, scope.Inbox, ConversationActionKind.ExactReply)) return false;
        return await CanSendAsync(chat, action, menu, scope, message, text, ct);
    }

    private async Task<bool> CanSendAsync(WhatsAppChat chat, WhatsAppAssistantAction action, WhatsAppResponseMenu menu,
        WhatsAppResponseMenuScope scope, WhatsAppOutboundMessage message, string? text, CancellationToken ct)
    {
        if (menu.Answer is { DefinitionId: { } form } answer)
            return action.Kind == nameof(ConversationActionKind.OfferForm) && action.DefinitionId == form &&
                (message.Flow is not null || message.LocationRequest) && (await builder.FormsAsync(chat, scope, ct)).Contains(answer);

        if (message.Body != text || message.Flow is not null || message.LocationRequest) return false;
        if (menu.Answer?.Option is { } selected)
            return message.ListRows is null && message.ReplyButtons is null &&
                await builder.OptionAsync(chat, selected, ct) is { Reply: { } reply } && reply == text;
        if (!menu.Interactive) return message.ListRows is null && message.ReplyButtons is null;
        if (menu.Rows is not null && !(await builder.PageAsync(chat, scope, menu.Offset, ct)).Rows!.SequenceEqual(menu.Rows)) return false;
        return await builder.MatchesAsync(chat, action.Id, menu, message, ct);
    }
}

/// <summary>Solo existe durante la transacción. La acción guarda exclusivamente el contexto y las filas que ofreció.</summary>
internal sealed record WhatsAppResponseMenuScope(WhatsAppResponseMenu Menu, ConversationAgentConfig Config, WhatsAppChannel Channel)
{
    internal StructuredConversationInbox Inbox => Menu.Sender.UserId is not null
        ? StructuredConversationInbox.Internal : StructuredConversationInbox.Customers;

    internal bool Matches(WhatsAppResponseMenu original) =>
        original.ChannelId == Menu.ChannelId && original.CompanyId == Menu.CompanyId && original.Sender == Menu.Sender &&
        original.TeamId == Menu.TeamId && original.Version == Menu.Version &&
        (!original.RequiresKnowledge || original.KnowledgeVersion == Menu.KnowledgeVersion &&
            ConversationCasePolicy.Allows(Config, Inbox, ConversationActionKind.AnswerFromKnowledge));

    public override string ToString() => nameof(WhatsAppResponseMenuScope);
}
