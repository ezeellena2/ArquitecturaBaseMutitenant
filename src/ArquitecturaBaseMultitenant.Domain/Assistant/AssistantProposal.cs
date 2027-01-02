namespace ArquitecturaBaseMultitenant.Domain.Assistant;

/// <summary>La propuesta de un turno en una organización (ADR 0068 §8): privada de su dueño y con RLS, como el mensaje que la lleva.</summary>
public sealed class AssistantProposal : AssistantProposalBase, IAssistantMessageItem
{
    private AssistantProposal() { }
    private AssistantProposal(Guid id) : base(id) { }

    public Guid TenantId { get; private set; }

    public static AssistantProposal CreateAuthoring(Guid id, Guid conversationId, Guid messageId, Guid ownerUserId,
        string kind, string content, DateTime nowUtc)
    {
        var proposal = new AssistantProposal(id);
        proposal.InitializeAuthoring(conversationId, messageId, ownerUserId, kind, content, nowUtc);
        return proposal;
    }

    public static AssistantProposal Create(Guid id, Guid conversationId, Guid messageId, Guid ownerUserId, string actionId, int actionVersion,
        string values, Guid? targetId, uint? baseVersion, DateTime nowUtc, string? sealedJson = null)
    {
        var proposal = new AssistantProposal(id);
        proposal.InitializeAction(conversationId, messageId, ownerUserId, actionId, actionVersion, values, targetId, baseVersion, nowUtc, sealedJson);
        return proposal;
    }
}
