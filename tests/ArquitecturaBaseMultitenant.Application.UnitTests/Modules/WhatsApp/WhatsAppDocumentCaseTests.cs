using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Actions;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed class WhatsAppDocumentCaseTests
{
    [Fact]
    public void Only_an_explicit_active_case_can_take_precedence_over_form_reading()
    {
        var documentCase = Case(ConversationInputKind.Document);
        var any = Case(ConversationInputKind.Any);
        var fallback = Case(ConversationInputKind.Any) with { IsFallback = true };
        var cases = Config(documentCase, any, fallback);
        var eligible = ConversationCasePolicy.ActiveCases(cases, StructuredConversationInbox.Customers, ConversationInputKind.Document);
        Assert.Equal(new[] { documentCase.Id, fallback.Id }, eligible.Select(item => item.Id));

        var prepared = Prepare(documentCase, fallback);
        var proposal = new ConversationProposal([Action(fallback), Action(documentCase)]);
        var selected = Assert.IsType<ConversationProposal>(WhatsAppDocumentCaseService.SelectProposal(cases,
            StructuredConversationInbox.Customers, prepared, proposal));
        Assert.Equal(documentCase.Id, Assert.Single(selected.Actions).CaseId);
        Assert.Null(WhatsAppDocumentCaseService.SelectProposal(cases, StructuredConversationInbox.Customers, prepared, new([Action(fallback)])));
        Assert.Null(WhatsAppDocumentCaseService.SelectProposal(Config(documentCase with { Active = false }, fallback),
            StructuredConversationInbox.Customers, prepared, proposal));
    }

    [Fact]
    public void A_changed_action_is_not_applied_after_preparation()
    {
        var before = Case(ConversationInputKind.Document);
        var after = before with { Action = new(ConversationActionKind.ExactReply, null, "Hola", null) };
        Assert.Null(WhatsAppDocumentCaseService.SelectProposal(Config(after), StructuredConversationInbox.Customers,
            Prepare(before), new([Action(before)])));
    }

    private static ConversationAgentCase Case(ConversationInputKind input) => new(Guid.NewGuid(), "Datos", "Un documento",
        ConversationCaseAudience.Both, input, new(ConversationActionKind.Ignore, null, null, null), 0, true);

    private static ConversationAgentConfig Config(params ConversationAgentCase[] cases)
    {
        var limits = new ConversationAgentInboxLimits(300, 10, 5, null);
        return new(null, cases, new(limits, limits), 1, null, null);
    }

    private static ConversationProposedAction Action(ConversationAgentCase item) => new(item.Id, item.Action.Kind, null, null, null, [], []);

    private static WhatsAppPreparedConversationTurn Prepare(params ConversationAgentCase[] cases)
    {
        var turn = new ConversationTurn(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), StructuredRecipient.Contact(Guid.NewGuid()),
            StructuredConversationInbox.Customers, [], [], [], []);
        return new(turn, new WhatsAppConversationMenu([], [.. cases.Select(item => item.Id)], ConversationInputKind.Document, "es-AR"), "UTC");
    }
}
