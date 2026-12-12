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

internal sealed record WhatsAppPreparedConversationTurn(ConversationTurn Turn, WhatsAppConversationMenu Menu, string TimeZoneId)
{
    public override string ToString() => nameof(WhatsAppPreparedConversationTurn);
}

internal sealed class WhatsAppConversationTurnBuilder(IWhatsAppAssistantTurnReader reader, IStructuredFormSource forms,
    IActiveMemberPhoneReader members, ITenantSettingsReader settings, ConversationActionCatalog catalog)
{
    internal async Task<WhatsAppPreparedConversationTurn?> BuildAsync(WhatsAppChat chat, RunWhatsAppAssistantTurn message,
        ConversationAgentConfig config, DateTime nowUtc, CancellationToken ct)
    {
        var history = await reader.ListHistoryAsync(chat.Id, nowUtc - WhatsAppChatBase.Window, ct);
        if (history.FirstOrDefault(item => item.IsIncoming) is not { } trigger || trigger.Id != message.MessageId) return null;
        if (await RecipientAsync(chat, ct) is not { } recipient || await settings.FindCurrentAsync(ct) is not { } organization)
            return null;
        var inbox = chat.Inbox == WhatsAppInbox.Customers ? StructuredConversationInbox.Customers : StructuredConversationInbox.Internal;
        var limits = inbox == StructuredConversationInbox.Customers ? config.Limits.Customers : config.Limits.Internal;
        var candidates = await CandidatesAsync(chat.Id, recipient, limits.ReofferDeclinedAfterDays, nowUtc, ct);
        var prior = await reader.ListPriorActionsAsync(chat.Id, ct);
        var menu = catalog.Seal(config, inbox, trigger.Kind, candidates, organization.DefaultCulture);
        var turn = new ConversationTurn(message.MessageId, chat.ChannelId, chat.Id, recipient, inbox,
            [.. history.Reverse()], candidates, [.. prior.Reverse()], menu.Actions) { TraceParent = chat.AssistantBurstTraceParent };
        return new(turn, menu, organization.DefaultTimeZoneId);
    }

    private async Task<IReadOnlyList<StructuredFormOfferCandidate>> CandidatesAsync(Guid chatId, StructuredRecipient recipient,
        int? reofferAfterDays, DateTime nowUtc, CancellationToken ct)
    {
        var candidates = await forms.ListOfferCandidatesAsync(recipient, ct);
        if (candidates.Count == 0) return candidates;
        var cutoff = reofferAfterDays is { } days ? nowUtc.AddDays(-days) : (DateTime?)null;
        var declined = await reader.ListDeclinedFormsAsync(chatId, [.. candidates.Select(item => item.DefinitionId).Distinct()], cutoff, ct);
        return [.. candidates.Where(item => !declined.Contains(item.DefinitionId))];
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
