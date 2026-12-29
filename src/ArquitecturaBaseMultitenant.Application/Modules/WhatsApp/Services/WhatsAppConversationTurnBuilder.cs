using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Actions;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Conserva el alcance que debe seguir vigente al guardar la respuesta.</summary>
internal sealed record WhatsAppPreparedConversationTurn(ConversationTurn Turn, WhatsAppConversationMenu Menu, string TimeZoneId)
{
    internal uint Version { get; init; }
    internal uint? KnowledgeVersion { get; init; }
    internal Guid? TeamId { get; init; }
    public IReadOnlyDictionary<Guid, Guid> SuggestedActions { get; init; } = new Dictionary<Guid, Guid>();
    public override string ToString() => nameof(WhatsAppPreparedConversationTurn);
}

/// <summary>Arma el contexto de la conversación y comprueba que el destinatario y el asistente sigan vigentes.</summary>
internal sealed class WhatsAppConversationTurnBuilder(IWhatsAppAssistantTurnReader reader, IStructuredFormSource forms,
    IActiveMemberPhoneReader members, ITenantSettingsReader settings, ConversationActionCatalog catalog,
    IWhatsAppUnansweredTopicRepository unanswered, IStructuredMissingFormSink missing)
{
    private const int TopicsPerSource = 100;

    internal async Task<bool> IsCurrentAsync(WhatsAppChat chat, WhatsAppPreparedConversationTurn? prepared,
        ConversationAgentConfig config, CancellationToken ct)
    {
        if (prepared is not null && (prepared.Turn.ChannelId != chat.ChannelId || prepared.TeamId != chat.TeamId ||
            prepared.Turn.AgentId != config.Identity?.Id || prepared.Version != config.Version ||
            prepared.KnowledgeVersion != config.KnowledgeVersion)) return false;
        return await RecipientAsync(chat, ct) is { } recipient && (prepared is null || prepared.Turn.Recipient == recipient);
    }

    internal async Task<WhatsAppPreparedConversationTurn?> BuildAsync(WhatsAppChat chat, RunWhatsAppAssistantTurn message,
        ConversationAgentConfig config, DateTime nowUtc, CancellationToken ct)
    {
        var history = await reader.ListHistoryAsync(chat.Id, message.MessageId, nowUtc - WhatsAppChatBase.Window, ct);
        if (history.FirstOrDefault(item => item.IsIncoming) is not { } trigger || trigger.Id != message.MessageId) return null;
        if (await RecipientAsync(chat, ct) is not { } recipient) return null;
        var prepared = await BuildAsync(chat, trigger, recipient, history, config, nowUtc, ct);
        return prepared is null ? null : prepared with { Turn = prepared.Turn with { BurstDueAtUtc = message.DueAtUtc } };
    }

    internal Task<WhatsAppPreparedConversationTurn?> BuildDocumentAsync(WhatsAppChat chat, ConversationTurnMessage trigger,
        StructuredRecipient recipient, ConversationAgentConfig config, DateTime nowUtc, CancellationToken ct) =>
        BuildAsync(chat, trigger, recipient, [trigger], config, nowUtc, ct);

    private async Task<WhatsAppPreparedConversationTurn?> BuildAsync(WhatsAppChat chat, ConversationTurnMessage trigger, StructuredRecipient recipient,
        IReadOnlyList<ConversationTurnMessage> history, ConversationAgentConfig config, DateTime nowUtc, CancellationToken ct)
    {
        if (await settings.FindCurrentAsync(ct) is not { } organization) return null;
        var inbox = chat.Inbox == WhatsAppInbox.Customers ? StructuredConversationInbox.Customers : StructuredConversationInbox.Internal;
        var limits = inbox == StructuredConversationInbox.Customers ? config.Limits.Customers : config.Limits.Internal;
        var suggested = chat.AttentionMode == WhatsAppAttentionMode.Assistant
            ? await reader.ListFormSuggestionsAsync(chat.Inbox, chat.Id, WhatsAppFormSuggestionKind.Assistant, nowUtc - WhatsAppChatBase.Window, ct) : [];
        var candidates = await CandidatesAsync(chat.Id, recipient, suggested, limits.ReofferDeclinedAfterDays, nowUtc, ct);
        var prior = await reader.ListPriorActionsAsync(chat.Id, ct);
        var menu = catalog.Seal(config, inbox, trigger.Kind, candidates, organization.DefaultCulture);
        var reviewedTopics = (await unanswered.ListReviewedAsync(TopicsPerSource, ct))
            .Concat(await missing.ListReviewedAsync(TopicsPerSource, ct)).Distinct(StringComparer.Ordinal);
        var turn = new ConversationTurn(trigger.Id, chat.ChannelId, chat.Id, recipient, inbox,
            [.. history.Reverse()], candidates, [.. prior.Reverse()], menu.Actions)
        {
            TraceParent = chat.AssistantBurstTraceParent,
            AgentId = config.Identity?.Id,
            ReviewedTopics = [.. reviewedTopics],
        };
        var exposed = candidates.Select(item => (item.DefinitionId, item.VersionId)).ToHashSet();
        return new(turn, menu, organization.DefaultTimeZoneId)
        {
            Version = config.Version,
            KnowledgeVersion = config.KnowledgeVersion,
            TeamId = chat.TeamId,
            SuggestedActions = suggested.DistinctBy(item => item.DefinitionId).Where(item => exposed.Contains((item.DefinitionId, item.VersionId)))
                .ToDictionary(item => item.DefinitionId, item => item.Id),
        };
    }

    private async Task<IReadOnlyList<StructuredFormOfferCandidate>> CandidatesAsync(Guid chatId, StructuredRecipient recipient,
        IReadOnlyList<WhatsAppFormSuggestionResponse> suggested, int? reofferAfterDays, DateTime nowUtc, CancellationToken ct)
    {
        var ordinary = await forms.ListOfferCandidatesAsync(recipient, ct);
        var candidates = suggested.Select(item => new StructuredFormOfferCandidate(item.DefinitionId, item.VersionId, item.Name, null, []))
            .Concat(ordinary).DistinctBy(item => item.DefinitionId).ToArray();
        if (candidates.Length == 0) return candidates;
        var cutoff = reofferAfterDays is { } days ? nowUtc.AddDays(-days) : (DateTime?)null;
        var declined = await reader.ListDeclinedFormsAsync(chatId, [.. candidates.Select(item => item.DefinitionId).Distinct()], cutoff, ct);
        IEnumerable<StructuredFormOfferCandidate> eligible = candidates.Where(item => !declined.Contains(item.DefinitionId));
        if (suggested.Count != 0) eligible = eligible.OrderBy(item => item.Name, StringComparer.Ordinal).ThenBy(item => item.DefinitionId);
        return [.. eligible.Take(StructuredFormOfferCandidate.MaxPerTurn)];
    }

    private async Task<StructuredRecipient?> RecipientAsync(WhatsAppChat chat, CancellationToken ct)
    {
        if (chat.Inbox == WhatsAppInbox.Customers)
            return chat.CustomerId is { } contactId ? StructuredRecipient.Contact(contactId) : null;
        var phone = PhoneNumber.Create(chat.WaId);
        return phone.IsSuccess && await members.FindMemberUserIdAsync(phone.Value, ct) is { } active && active == chat.MemberUserId
            ? StructuredRecipient.Member(active) : null;
    }
}
