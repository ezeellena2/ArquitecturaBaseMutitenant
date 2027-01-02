using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Assistant;

/// <summary>
/// El cambio que el Asistente le preparó a un operador (ADR 0068, enmienda de Plataforma): solo de su dueño y sin organización.
/// Siempre es una acción. La confirma el operador en su pantalla, con el motivo que escribe y su segundo factor reciente.
/// </summary>
public sealed class PlatformAssistantProposal : AssistantProposalBase, IGrowsWithoutBound
{
    private PlatformAssistantProposal() { }
    private PlatformAssistantProposal(Guid id) : base(id) { }

    public static PlatformAssistantProposal Create(Guid id, Guid conversationId, Guid messageId, Guid ownerUserId, string actionId,
        int actionVersion, string values, Guid? targetId, uint? baseVersion, DateTime nowUtc, string? sealedJson = null)
    {
        var proposal = new PlatformAssistantProposal(id);
        proposal.InitializeAction(conversationId, messageId, ownerUserId, actionId, actionVersion, values, targetId, baseVersion, nowUtc, sealedJson);
        return proposal;
    }
}
