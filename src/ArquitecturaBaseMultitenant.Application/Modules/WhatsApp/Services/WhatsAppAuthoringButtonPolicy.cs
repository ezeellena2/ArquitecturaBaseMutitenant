using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal enum WhatsAppAuthoringButtonOutcome { Ignore, Replaced, Manual, Unlinked, Create, Change }

internal static class WhatsAppAuthoringButtonPolicy
{
    private static readonly JsonSerializerOptions ProposalJson = new(JsonSerializerDefaults.Web);

    internal static StructuredAuthoringProposal? Open(WhatsAppAssistantAction action)
    {
        var proposal = ReadSealed(action);
        return proposal is { Kind: StructuredAuthoringKind.Form or StructuredAuthoringKind.Catalog } ? proposal : null;
    }

    internal static StructuredAuthoringProposal? OpenImport(WhatsAppAssistantAction action)
    {
        var proposal = ReadSealed(action);
        return proposal is { Kind: StructuredAuthoringKind.Catalog or StructuredAuthoringKind.CatalogImport, Spreadsheet: not null } ? proposal : null;
    }

    private static StructuredAuthoringProposal? ReadSealed(WhatsAppAssistantAction action)
    {
        if (action.ProposalId is not { } proposalId || action.Proposal is null || action.Kind != nameof(ConversationActionKind.ProposeAuthoring)) return null;
        try
        {
            var proposal = JsonSerializer.Deserialize<StructuredAuthoringProposal>(action.Proposal, ProposalJson);
            return proposal is { Channel: StructuredAuthoringChannel.WhatsApp }
                && proposal.Id == proposalId && proposal.TurnId == action.TurnId && proposal.RequestedByUserId != Guid.Empty ? proposal : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static WhatsAppAuthoringButtonOutcome Decide(WhatsAppAssistantAction action, StructuredAuthoringProposal proposal, int position,
        Guid? latest, bool wasAssistant, WhatsAppChat chat, WhatsAppAuthoringSender? sender, WhatsAppConversationLink? link)
    {
        if (position is < 0 or > 1 || WhatsAppAssistantActionDetails.Read(action.Details)?.Buttons is not { Count: 2 }
            || action.ChatId != chat.Id || action.ProviderAttemptAtUtc is null || action.ConsolidatedAtUtc is not null)
            return WhatsAppAuthoringButtonOutcome.Ignore;
        if (sender is null || sender.UserId != proposal.RequestedByUserId || sender.VerifiedAtUtc > action.DecidedAtUtc
            || link is not { State: WhatsAppConversationLinkState.Linked } || link.ChatId != chat.Id || link.AccountId != sender.UserId
            || link.LinkedAtUtc > action.DecidedAtUtc) return WhatsAppAuthoringButtonOutcome.Unlinked;
        if (latest != action.Id) return WhatsAppAuthoringButtonOutcome.Replaced;
        if (action.SelectedButtonPosition is not null) return WhatsAppAuthoringButtonOutcome.Ignore;
        if (!wasAssistant || chat.AttentionMode != WhatsAppAttentionMode.Assistant) return WhatsAppAuthoringButtonOutcome.Manual;
        return position == 0 ? WhatsAppAuthoringButtonOutcome.Create : WhatsAppAuthoringButtonOutcome.Change;
    }
}
