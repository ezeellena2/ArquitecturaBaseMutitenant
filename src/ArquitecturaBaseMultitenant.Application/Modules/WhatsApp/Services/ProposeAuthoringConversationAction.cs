using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class ProposeAuthoringConversationAction : IConversationAction
{
    public ConversationActionKind Kind => ConversationActionKind.ProposeAuthoring;
    public bool MustBeAlone => true;
    public bool CanSealInCaseMenu => false;

    public Result<WhatsAppPlannedAction> Plan(ConversationProposedAction proposal, WhatsAppConversationActionContext context) =>
        WhatsAppAssistantErrors.ReplyNotAllowed;

    internal static WhatsAppAuthoringActionPlan? Build(StructuredAuthoringProposal proposal, CultureProfile culture)
    {
        if (proposal.Channel != StructuredAuthoringChannel.WhatsApp || WhatsAppAuthoringSummaryBuilder.Build(proposal, culture) is not { } summary)
            return null;
        var createKey = proposal.Kind == StructuredAuthoringKind.Form ? "Authoring.CreateForm" : "Authoring.CreateCatalog";
        return new(summary, WhatsAppTexts.Get(createKey, culture), WhatsAppTexts.Get("Authoring.Change", culture));
    }
}

internal sealed record WhatsAppAuthoringActionPlan(string Summary, string Create, string Change)
{
    public override string ToString() => nameof(WhatsAppAuthoringActionPlan);
}
