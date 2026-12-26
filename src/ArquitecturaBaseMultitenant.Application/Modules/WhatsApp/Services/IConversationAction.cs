using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal interface IConversationAction
{
    ConversationActionKind Kind { get; }
    string DescriptionKey => $"Action.Channel.{Kind}";
    bool MustBeAlone => false;
    bool CanSealInCaseMenu => true;
    Result<WhatsAppPlannedAction> Plan(ConversationProposedAction proposal, WhatsAppConversationActionContext context);
}

internal sealed record WhatsAppConversationActionContext(ConversationCaseAction? Case, ConversationAgentProfile Profile,
    ConversationAgentInboxLimits Limits, IReadOnlyList<StructuredFormOfferCandidate> Candidates, string Culture)
{
    public override string ToString() => nameof(WhatsAppConversationActionContext);
}

internal enum WhatsAppConversationCharge { None, Reply, Offer }

internal sealed record WhatsAppPlannedAction(ConversationProposedAction Proposal, WhatsAppConversationCharge Charge)
{
    internal ConversationActionKind Kind => Proposal.Kind;
    internal string? Text { get; init; }
    internal string? CaseName { get; init; }
    internal IReadOnlyList<SealedWhatsAppConversationButton> Buttons { get; init; } = [];
    internal StructuredFormOfferCandidate? Candidate { get; init; }
    /// <summary>El formulario «Solo en la app» cuyo enlace lleva el texto: el envío vuelve a mirar si la persona puede cargarlo.</summary>
    internal Guid? AppOnlyFormId { get; init; }

    public override string ToString() => nameof(WhatsAppPlannedAction);
}
