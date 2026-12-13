using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

public enum WhatsAppAssistantActionState { Applied, Suggested }

/// <summary>Una decisión del turno. Conserva el cubo admitido y distingue un envío pendiente de un intento hacia Meta.</summary>
public sealed class WhatsAppAssistantAction : Entity, ITenantOwned
{
    private WhatsAppAssistantAction() { }

    public Guid TenantId { get; private set; }
    public Guid ChatId { get; private set; }
    public Guid TurnId { get; private set; }
    public Guid? AgentId { get; private set; }
    public int Position { get; private set; }
    public string Kind { get; private set; } = null!;
    public WhatsAppAssistantActionState State { get; private set; }
    public Guid? CaseId { get; private set; }
    public Guid? DefinitionId { get; private set; }
    public string? Details { get; private set; }
    public Guid? ProposalId { get; private set; }
    public string? Proposal { get; private set; }
    public DateTime DecidedAtUtc { get; private set; }
    public Guid? MessageId { get; private set; }
    public Guid? OutboxMessageId { get; private set; }
    public int? QuotaPurpose { get; private set; }
    public string? QuotaWindowKey { get; private set; }
    public string? QuotaSubjectHash { get; private set; }
    public DateTime? ProviderAttemptAtUtc { get; private set; }
    public DateTime? QuotaReleasedAtUtc { get; private set; }
    public DateTime? ConsolidatedAtUtc { get; private set; }
    public DateTime? DeclinedAtUtc { get; private set; }
    public int? SelectedButtonPosition { get; private set; }

    public static WhatsAppAssistantAction Decide(Guid chatId, Guid turnId, int position, string kind,
        Guid? caseId, Guid? definitionId, string? details, DateTime nowUtc, Guid? agentId = null) => new()
        {
            ChatId = chatId,
            TurnId = turnId,
            AgentId = agentId,
            Position = position,
            Kind = kind,
            CaseId = caseId,
            DefinitionId = definitionId,
            Details = details,
            DecidedAtUtc = nowUtc,
        };

    public static WhatsAppAssistantAction Suggest(Guid chatId, Guid turnId, string kind, string details, DateTime nowUtc, Guid? agentId = null)
    {
        var action = Decide(chatId, turnId, 0, kind, null, null, details, nowUtc, agentId);
        action.State = WhatsAppAssistantActionState.Suggested;
        return action;
    }

    public static WhatsAppAssistantAction SuggestForm(Guid chatId, Guid sourceRecordId, int position, string kind, Guid definitionId,
        string details, DateTime nowUtc)
    {
        var action = Decide(chatId, sourceRecordId, position, kind, null, definitionId, details, nowUtc);
        action.State = WhatsAppAssistantActionState.Suggested;
        return action;
    }

    public void SealDelivery(Guid messageId, Guid outboxMessageId)
    {
        if (MessageId is not null || messageId == Guid.Empty || outboxMessageId == Guid.Empty)
            throw new InvalidOperationException("An assistant action can seal one delivery.");
        MessageId = messageId;
        OutboxMessageId = outboxMessageId;
    }

    public void SealDocumentProposalDelivery(Guid messageId, Guid outboxMessageId)
    {
        SealDelivery(messageId, outboxMessageId);
        Kind = nameof(WhatsAppDocumentActionReasonKind.DocumentProposed);
    }

    public void SealQuota(int purpose, string windowKey, string subjectHash)
    {
        if (OutboxMessageId is null || QuotaPurpose is not null)
            throw new InvalidOperationException("Only an enqueued assistant action can seal its quota.");
        QuotaPurpose = purpose;
        QuotaWindowKey = windowKey;
        QuotaSubjectHash = subjectHash;
    }

    public bool MarkProviderAttempt(DateTime atUtc)
    {
        if (OutboxMessageId is null || QuotaReleasedAtUtc is not null || ConsolidatedAtUtc is not null) return false;
        ProviderAttemptAtUtc ??= atUtc;
        return true;
    }

    public bool TryReleaseQuota(DateTime atUtc)
    {
        if (QuotaPurpose is null || ProviderAttemptAtUtc is not null || QuotaReleasedAtUtc is not null) return false;
        QuotaReleasedAtUtc = atUtc;
        return true;
    }

    public void Decline(DateTime atUtc) => DeclinedAtUtc ??= atUtc;

    public bool TrySelectButton(int position)
    {
        if (SelectedButtonPosition is not null || ProviderAttemptAtUtc is null || ConsolidatedAtUtc is not null) return false;
        SelectedButtonPosition = position;
        return true;
    }

    public bool TryConsolidate(DateTime atUtc)
    {
        if (ConsolidatedAtUtc is not null) return false;
        ConsolidatedAtUtc = atUtc;
        return true;
    }

    public void SealAuthoringProposal(Guid proposalId, string proposal)
    {
        if (ProposalId is not null || proposalId == Guid.Empty || Details is null || string.IsNullOrWhiteSpace(proposal))
            throw new InvalidOperationException("An assistant action can seal one proposal with its summary.");
        ProposalId = proposalId;
        Proposal = proposal;
    }

    public void ClearRetainedContent()
    {
        Details = null;
        Proposal = null;
    }
}
