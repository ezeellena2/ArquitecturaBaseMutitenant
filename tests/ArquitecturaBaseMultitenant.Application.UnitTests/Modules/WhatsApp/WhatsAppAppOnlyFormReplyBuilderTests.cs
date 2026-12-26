using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed class WhatsAppAppOnlyFormReplyBuilderTests
{
    private const string Answer = "El formulario «Parte {0} diario» ya existe y se completa desde la app.";
    private static readonly StructuredAppOnlyForm Form = new(Guid.NewGuid(), "Parte {0} diario");

    [Fact]
    public void A_handoff_still_reaches_a_person_and_carries_the_answer()
    {
        var action = Assert.Single(Replace([Planned(ConversationActionKind.ExactReply, "No lo tenemos"), Planned(ConversationActionKind.Handoff, "Te paso con alguien")]));

        Assert.Equal((ConversationActionKind.Handoff, WhatsAppConversationCharge.None, Answer), (action.Kind, action.Charge, action.Text));
    }

    [Fact]
    public void Any_other_answer_is_replaced_by_one_that_counts_as_a_reply()
    {
        var action = Assert.Single(Replace([Planned(ConversationActionKind.Ignore, null)]));

        Assert.Equal((ConversationActionKind.AnswerFromKnowledge, WhatsAppConversationCharge.Reply, Answer), (action.Kind, action.Charge, action.Text));
    }

    [Fact]
    public void An_offered_form_and_an_inbox_without_own_answers_stay_as_planned()
    {
        WhatsAppPlannedAction[] offer =
        [
            Planned(ConversationActionKind.OfferForm, null) with { Candidate = new(Guid.NewGuid(), Guid.NewGuid(), "Visita", null, []) },
        ];
        WhatsAppPlannedAction[] silent = [Planned(ConversationActionKind.Ignore, null)];

        Assert.Same(offer, Replace(offer));
        Assert.Same(silent, Replace(silent, [ConversationActionKind.Ignore]));
    }

    private static WhatsAppPlannedAction Planned(ConversationActionKind kind, string? text) =>
        new(new(null, kind, null, null, null, [], []), kind == ConversationActionKind.ExactReply ? WhatsAppConversationCharge.Reply : WhatsAppConversationCharge.None)
        { Text = text };

    private static IReadOnlyList<WhatsAppPlannedAction> Replace(IReadOnlyList<WhatsAppPlannedAction> plan,
        IReadOnlyList<ConversationActionKind>? allowed = null)
    {
        var limits = new ConversationAgentInboxLimits(200, 2, 1, null) { AllowedActions = allowed };
        var config = new ConversationAgentConfig(new("Asistente", "", "", "", "", "", "Te paso con alguien"), [], new(limits, limits), 1, null, null);
        var origin = InterfaceStub.Of<IPublicOrigin>(new() { ["get_" + nameof(IPublicOrigin.Value)] = _ => null });
        return new WhatsAppAppOnlyFormReplyBuilder(InterfaceStub.Of<IStructuredFormSource>([]), origin, new FakeTenantContext())
            .Replace(plan, Form, config, StructuredConversationInbox.Internal, "es-AR");
    }
}
