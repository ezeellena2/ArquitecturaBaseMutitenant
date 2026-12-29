using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Actions;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed class ConversationActionCatalogTests
{
    private static readonly ConversationAgentInboxLimits Limits = new(200, 20, 2, null);

    [Fact]
    public void A_reply_needs_no_case_but_requires_current_permission_and_a_handoff_requires_a_request()
    {
        var catalog = new ConversationActionCatalog(Strategies());
        var config = Config([]);
        var restricted = config with { Limits = new(Limits with { AllowedActions = [ConversationActionKind.Handoff] }, Limits) };
        var menu = catalog.Seal(config, StructuredConversationInbox.Customers, ConversationInputKind.Text, [], "es-AR");
        var turn = Turn(menu, []);
        var input = new ConversationTurnMessage(turn.TurnId, DateTime.UnixEpoch, true, ConversationInputKind.Text, "¿A qué hora abren?");
        turn = turn with { Messages = [input] };
        var reply = new ConversationProposedAction(null, ConversationActionKind.AnswerFromKnowledge, null, "A las 9.", null, [], []);
        Assert.True(catalog.Plan(turn, menu, config, new([reply]), Limits).IsSuccess);
        Assert.True(catalog.Plan(turn, menu, restricted, new([reply]), Limits).IsFailure);
        var closed = catalog.Seal(restricted, turn.Inbox, input.Kind, [], "es-AR");
        Assert.DoesNotContain(closed.Actions, action => action.Kind == ConversationActionKind.AnswerFromKnowledge);

        var handoff = new ConversationProposal([reply with { Kind = ConversationActionKind.Handoff, Reply = null }]);
        Assert.True(catalog.Plan(turn, menu, config, handoff, Limits).IsFailure);
        var asked = turn with { Messages = [input with { Text = "Quiero hablar con una persona." }] };
        Assert.True(catalog.Plan(asked, menu, config, handoff, Limits).IsSuccess);
        Assert.True(catalog.Plan(turn with { Messages = [input with { Text = "No quiero hablar con una persona" }] },
            menu, config, handoff, Limits).IsFailure);
    }

    [Fact]
    public void The_catalog_requires_each_action_and_allows_its_description_in_both_languages()
    {
        var strategies = Strategies();
        Assert.Equal(Enum.GetValues<ConversationActionKind>(), strategies.Select(action => action.Kind));
        Assert.Throws<InvalidOperationException>(() => new ConversationActionCatalog(strategies.Skip(1)));
        Assert.Throws<InvalidOperationException>(() => new ConversationActionCatalog([.. strategies, strategies[0]]));

        var offer = new StructuredFormOfferCandidate(Guid.NewGuid(), Guid.NewGuid(), "Consulta", null, []);
        var cases = strategies.Select((action, position) => Case(action.Kind, position, ConversationCaseAudience.Both,
            form: action.Kind == ConversationActionKind.OfferForm ? offer.DefinitionId : null)).ToArray();
        var catalog = new ConversationActionCatalog(strategies);
        var es = catalog.Seal(Config(cases), StructuredConversationInbox.Customers, ConversationInputKind.Text, [offer], "es-AR");
        var en = catalog.Seal(Config(cases), StructuredConversationInbox.Customers, ConversationInputKind.Text, [offer], "en");
        Assert.Equal(strategies.Where(action => action.CanSealInCaseMenu).Select(action => action.Kind), es.Actions.Select(action => action.Kind));
        Assert.Equal(es.Actions.Count, en.Actions.Count);
        Assert.All(es.Actions.Zip(en.Actions), labels => Assert.NotEqual(labels.First.Description, labels.Second.Description));
        Assert.All(strategies, action => Assert.NotEqual(WhatsAppTexts.Get(action.DescriptionKey, "es-AR"), WhatsAppTexts.Get(action.DescriptionKey, "en")));
    }

    [Fact]
    public void Ordinary_assistant_case_cannot_offer_or_request_authoring()
    {
        var authoring = Case(ConversationActionKind.ProposeAuthoring, 0, ConversationCaseAudience.Both);
        var config = Config([authoring]);
        var catalog = new ConversationActionCatalog(Strategies());
        var menu = catalog.Seal(config, StructuredConversationInbox.Customers, ConversationInputKind.Text, [], "es-AR");
        Assert.DoesNotContain(menu.Actions, action => action.Kind == ConversationActionKind.ProposeAuthoring);
        Assert.DoesNotContain(authoring.Id, menu.CaseIds);
        Assert.True(catalog.Plan(Turn(menu, []), menu, config, new([Proposed(authoring)]), Limits).IsFailure);
    }

    [Fact]
    public void Seals_both_inboxes_in_case_order_and_rejects_unavailable_or_new_cases()
    {
        var both = Case(ConversationActionKind.ExactReply, 2, ConversationCaseAudience.Both);
        var customers = Case(ConversationActionKind.ExactReply, 1, ConversationCaseAudience.Customers);
        var staff = Case(ConversationActionKind.AskButtons, 1, ConversationCaseAudience.Internal);
        var inactive = Case(ConversationActionKind.AnswerFromKnowledge, 0, ConversationCaseAudience.Both) with { Active = false };
        var audio = Case(ConversationActionKind.AnswerFromKnowledge, 0, ConversationCaseAudience.Both) with { Input = ConversationInputKind.Audio };
        var catalog = new ConversationActionCatalog(Strategies());
        var config = Config([both, inactive, audio, staff, customers]);
        var publicMenu = catalog.Seal(config, StructuredConversationInbox.Customers, ConversationInputKind.Text, [], "es-AR");
        var staffMenu = catalog.Seal(config, StructuredConversationInbox.Internal, ConversationInputKind.Text, [], "es-AR");
        Assert.Equal([customers.Id, both.Id], publicMenu.CaseIds);
        Assert.Equal([staff.Id, both.Id], staffMenu.CaseIds);
        Assert.DoesNotContain(publicMenu.Actions, action => action.Kind == ConversationActionKind.AskButtons);

        var turn = Turn(publicMenu, []);
        var newCase = Case(ConversationActionKind.ExactReply, 0, ConversationCaseAudience.Customers);
        var changed = Config([both, customers with { Active = false }, newCase]);
        Assert.True(catalog.Plan(turn, publicMenu, changed, new([Proposed(customers)]), Limits).IsFailure);
        Assert.True(catalog.Plan(turn, publicMenu, changed, new([Proposed(newCase)]), Limits).IsFailure);
    }

    [Fact]
    public void Fixed_text_and_buttons_are_current_and_form_must_be_the_only_action()
    {
        var offer = new StructuredFormOfferCandidate(Guid.NewGuid(), Guid.NewGuid(), "Consulta", null, []);
        var form = Case(ConversationActionKind.OfferForm, 3, ConversationCaseAudience.Both, offer.DefinitionId);
        var text = Case(ConversationActionKind.ExactReply, 1, ConversationCaseAudience.Both);
        var options = Case(ConversationActionKind.AskButtons, 2, ConversationCaseAudience.Both);
        var current = Config([form, text with { Action = text.Action with { Text = "Texto actualizado" } }, options]);
        var catalog = new ConversationActionCatalog(Strategies());
        var menu = catalog.Seal(Config([form, text, options]), StructuredConversationInbox.Customers, ConversationInputKind.Text, [offer], "es-AR");
        var turn = Turn(menu, [offer]);
        var plan = catalog.Plan(turn, menu, current, new([Proposed(options), Proposed(text)]), Limits).Value;
        Assert.Equal([ConversationActionKind.AskButtons, ConversationActionKind.ExactReply], plan.Select(action => action.Kind));
        Assert.Equal("Texto actualizado", plan[1].Text);
        Assert.Equal("Contacto", Assert.Single(plan[0].Buttons).Text);
        Assert.True(catalog.Plan(turn, menu, current, new([Proposed(form), Proposed(text)]), Limits).IsFailure);
        Assert.Equal(offer, Assert.Single(catalog.Plan(turn, menu, current, new([Proposed(form)]), Limits).Value).Candidate);
    }

    [Fact]
    public void A_button_question_reserves_only_one_offer_and_seals_only_available_form_versions()
    {
        var offered = new StructuredFormOfferCandidate(Guid.NewGuid(), Guid.NewGuid(), "Consulta", null, []);
        var removedForm = Guid.NewGuid();
        var options = Case(ConversationActionKind.AskButtons, 1, ConversationCaseAudience.Both);
        options = options with
        {
            Action = options.Action with
            {
                Buttons = [new("consulta", "Consulta") { FormId = offered.DefinitionId },
            new("retirado", "Retirado") { FormId = removedForm }]
            }
        };
        var config = Config([options]);
        var catalog = new ConversationActionCatalog(Strategies());
        var menu = catalog.Seal(config, StructuredConversationInbox.Customers, ConversationInputKind.Text, [offered], "es-AR");
        var plan = Assert.Single(catalog.Plan(Turn(menu, [offered]), menu, config, new([Proposed(options)]), Limits).Value);
        Assert.Equal(WhatsAppConversationCharge.Offer, plan.Charge);
        var button = Assert.Single(plan.Buttons);
        Assert.Equal(offered.DefinitionId, button.DefinitionId);
        Assert.Equal(offered.VersionId, button.VersionId);
    }

    private static IConversationAction[] Strategies() =>
        [new OfferFormConversationAction(), new ExactReplyConversationAction(), new AnswerFromKnowledgeConversationAction(),
        new AskButtonsConversationAction(), new HandoffConversationAction(), new IgnoreConversationAction(), new ProposeAuthoringConversationAction()];

    private static ConversationAgentConfig Config(IReadOnlyList<ConversationAgentCase> cases) =>
        new(new("Atención", "", "", "", "", "", "Te paso con una persona."), cases, new(Limits, Limits), 1, null, null);

    private static ConversationAgentCase Case(ConversationActionKind kind, int position, ConversationCaseAudience audience,
        Guid? form = null) => new(Guid.NewGuid(), "Caso", "Cuando corresponde", audience, ConversationInputKind.Any,
        new(kind, form, "Texto configurado", [new("contacto", "Contacto")]), position, true);

    private static ConversationProposedAction Proposed(ConversationAgentCase current) =>
        new(current.Id, current.Action.Kind, current.Action.FormId, "Texto del modelo", null, [], []);

    private static ConversationTurn Turn(WhatsAppConversationMenu menu, IReadOnlyList<StructuredFormOfferCandidate> candidates) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new(StructuredRecipientKind.Contact, null, Guid.NewGuid()),
            StructuredConversationInbox.Customers, [], candidates, [], menu.Actions);
}
