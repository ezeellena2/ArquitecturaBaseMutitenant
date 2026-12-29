using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Infrastructure.Phones;
using ArquitecturaBaseMultitenant.Infrastructure.ReferenceData;
using ArquitecturaBaseMultitenant.Infrastructure.Time;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

public sealed class AssistantChannelProposalTests
{
    private static readonly DateTime Now = new(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);
    private static readonly ConversationAgentInboxLimits Limits = new(400, 20, 2, null);

    [Theory]
    [InlineData("¿Me pasás con alguien?", true)]
    [InlineData("Quiero cargar gastos y hablar con una persona", true)]
    [InlineData("Quiero hablar con alguien del taller.", true)]
    [InlineData("Please, can I talk to a person?", true)]
    [InlineData("Adjunto la factura. Por favor, quiero hablar con una persona.", true)]
    [InlineData("No quiero hablar con una persona", false)]
    [InlineData("No quiero cargar gastos y hablar con una persona", false)]
    [InlineData("Reenvío «Factura. ¿Me pasás con alguien?»", false)]
    [InlineData("> Quiero hablar con una persona.", false)]
    [InlineData("¿Precio de la visita?", false)]
    [InlineData(null, false)]
    public void Only_a_direct_request_allows_an_unconfigured_handoff(string? input, bool expected) =>
        Assert.Equal(expected, ConversationCasePolicy.RequestsPerson(input));

    [Fact]
    public void The_provider_limit_does_not_reject_the_same_authenticated_proposal_after_unicode_escaping()
    {
        var config = new ConversationAgentConfig(null, [], new(Limits, Limits), 1, null, null);
        var turn = Turn(ConversationActionKind.AnswerFromKnowledge);
        var reply = new string('ñ', TextLimits.LegalDocument / 5);
        var raw = $$"""
            {"actions":[{"kind":"AnswerFromKnowledge","reply":"{{reply}}","used":[],"prefill":[]}]}
            """;
        var valid = AssistantChannelProposalPolicy.Parse(raw, turn, config);
        Assert.NotNull(valid);
        var receipt = JsonSerializer.Serialize(valid, AssistantChannelTurnBuilder.Json);
        Assert.True(receipt.Length > TextLimits.LegalDocument);
        Assert.Null(AssistantChannelProposalPolicy.Parse(receipt, turn, config));
        Assert.Null(AssistantChannelProposalPolicy.Restore(receipt, turn with { AllowedActions = [] }, config));
        var restored = AssistantChannelProposalPolicy.Restore(receipt, turn, config);
        Assert.NotNull(restored);
        Assert.Equal(reply, Assert.Single(restored.Actions).Reply);
    }

    [Fact]
    public void Recovery_is_bound_to_one_recipient_inbox_burst_and_agent_configuration()
    {
        var config = new ConversationAgentConfig(null, [], new(Limits, Limits), 1, null, null);
        var original = Turn(ConversationActionKind.AnswerFromKnowledge);
        var turn = original with { TurnId = original.Messages[0].Id, BurstDueAtUtc = Now };
        string? Key(ConversationTurn value) => AssistantChannelProposalPolicy.RecoveryKey(value, config, false);
        var key = Key(turn);
        Assert.NotNull(key);
        Assert.Null(Key(original));
        Assert.Equal(key, Key(turn with { TraceParent = "Otra copia" }));
        Assert.NotEqual(key, Key(turn with { Recipient = StructuredRecipient.Contact(Guid.NewGuid()) }));
        Assert.NotEqual(key, Key(turn with { Recipient = StructuredRecipient.Member(Guid.NewGuid()) }));
        Assert.NotEqual(key, Key(turn with { Inbox = StructuredConversationInbox.Internal }));
        Assert.NotEqual(key, Key(turn with { ChannelConversationId = Guid.NewGuid() }));
        Assert.NotEqual(key, Key(turn with { AgentId = Guid.NewGuid() }));
        Assert.NotEqual(key, AssistantChannelProposalPolicy.RecoveryKey(turn, config with { Version = 2 }, false));
        Assert.NotEqual(key, AssistantChannelProposalPolicy.RecoveryKey(turn, config, true));
    }

    [Fact]
    public void Keeps_the_latest_ten_messages_in_stable_order()
    {
        var messages = Enumerable.Range(0, 12).Reverse().Select(index =>
            new ConversationTurnMessage(Guid.NewGuid(), Now.AddSeconds(index), true, ConversationInputKind.Text, index.ToString(System.Globalization.CultureInfo.InvariantCulture))).ToArray();

        var kept = AssistantChannelTurnBuilder.StableMessages(messages, messages[0].Id);

        Assert.Equal(messages.Reverse().Skip(2).Select(message => message.Id), kept.Select(message => message.Id));
    }

    [Fact]
    public void The_claimed_message_breaks_only_timestamp_ties()
    {
        var paired = new ConversationTurnMessage(new Guid("00000000-0000-0000-0000-000000000002"), Now, true, ConversationInputKind.Text, "Consulta");
        var claimed = new ConversationTurnMessage(new Guid("00000000-0000-0000-0000-000000000001"), Now, true, ConversationInputKind.Audio, "Transcripción");
        var later = paired with { Id = Guid.NewGuid(), AtUtc = Now.AddSeconds(1) };

        var sorted = AssistantChannelTurnBuilder.StableMessages([later, claimed, paired], claimed.Id);

        Assert.Equal([paired.Id, claimed.Id, later.Id], sorted.Select(message => message.Id));
    }

    [Fact]
    public void Discards_a_case_proposed_for_the_other_inbox()
    {
        var item = new ConversationAgentCase(Guid.NewGuid(), "Test", "Some condition", ConversationCaseAudience.Internal,
            ConversationInputKind.Any, new(ConversationActionKind.ExactReply, null, "Confirmed", null), 0, true);
        var proposal = new ConversationProposal([new(item.Id, ConversationActionKind.ExactReply, null, null, null, [], [])]);
        var test = Turn(ConversationActionKind.ExactReply);

        Assert.Null(AssistantChannelProposalPolicy.Parse(JsonSerializer.Serialize(proposal, AssistantChannelTurnBuilder.Json),
            test, new(null, [item], new(Limits, Limits), 0, null, null)));
    }

    [Fact]
    public void An_exact_reply_uses_the_configured_text_instead_of_the_models_text()
    {
        var active = new ConversationAgentCase(Guid.NewGuid(), "Test", "When it applies", ConversationCaseAudience.Customers,
            ConversationInputKind.Text, new(ConversationActionKind.ExactReply, null, "Texto exacto", null), 0, true);
        var proposal = new ConversationProposal([new(active.Id, ConversationActionKind.ExactReply, null, "Texto inventado", null, [], [])]);
        var parsed = AssistantChannelProposalPolicy.Parse(JsonSerializer.Serialize(proposal, AssistantChannelTurnBuilder.Json),
            Turn(ConversationActionKind.ExactReply), new(null, [active], new(Limits, Limits), 0, null, null));

        Assert.Equal(active.Action.Text, Assert.Single(parsed!.Actions).Reply);
    }

    [Fact]
    public async Task The_producer_keeps_courtesy_in_the_input_and_requests_only_one_permitted_offer()
    {
        var catalog = new JsonReferenceDataCatalog();
        var clock = new FakeTimeProvider(new DateTimeOffset(Now));
        var formatter = new DisplayFormatter(catalog, catalog, catalog, catalog, catalog,
            new LibPhoneNumberDisplayFormatter(), new TimeZoneService(clock), clock);
        var builder = new AssistantChannelTurnBuilder(new AssistantRequestTimeBuilder(formatter));
        var greeting = new ConversationAgentCase(Guid.NewGuid(), "Saludo", "Saluda", ConversationCaseAudience.Customers,
            ConversationInputKind.Text, new(ConversationActionKind.ExactReply, null, "¡Hola!", null), 0, true);
        var config = new ConversationAgentConfig(null, [greeting], new(Limits, Limits), 1, null, null);
        var candidate = new StructuredFormOfferCandidate(Guid.NewGuid(), Guid.NewGuid(), "Gastos", "Cargar gastos", []);
        var turn = Turn(ConversationActionKind.ExactReply, ConversationActionKind.OfferForm);
        const string input = "Hola, quiero cargar gastos";
        turn = turn with { Candidates = [candidate], Messages = [turn.Messages[0] with { Text = input }] };

        var messages = await builder.BuildAsync(turn, config, new("es-AR", "America/Argentina/Buenos_Aires"), Now,
            TestContext.Current.CancellationToken);
        var instructions = Assert.Single(messages, message => message.Role == ChatRole.System).Text;
        Assert.Contains(input, instructions, StringComparison.Ordinal);
        Assert.Contains("OfferForm alone", instructions, StringComparison.Ordinal);
        Assert.Contains("greeting or thanks", instructions, StringComparison.Ordinal);
        Assert.Contains("Handoff", instructions, StringComparison.Ordinal);
        var data = Assert.Single(messages, message => message.Role == ChatRole.User).Text;
        Assert.Contains(input, data, StringComparison.Ordinal);
        Assert.Contains(greeting.Id.ToString(), data, StringComparison.Ordinal);
        Assert.Contains(candidate.DefinitionId.ToString(), data, StringComparison.Ordinal);

        var offer = $$"""{"actions":[{"kind":"OfferForm","definitionId":"{{candidate.DefinitionId}}"}]}""";
        var action = Assert.Single(AssistantChannelProposalPolicy.Parse(offer, turn, config)!.Actions);
        Assert.Equal(ConversationActionKind.OfferForm, action.Kind);
        Assert.Equal(candidate.DefinitionId, action.DefinitionId);
        Assert.Single(AssistantChannelProposalPolicy.Restore(offer, turn, config)!.Actions);
        foreach (var revoked in new[] { turn with { Candidates = [] }, turn with { AllowedActions = [] } })
        {
            Assert.Null(AssistantChannelProposalPolicy.Parse(offer, revoked, config));
            Assert.Null(AssistantChannelProposalPolicy.Restore(offer, revoked, config));
        }
    }

    [Theory]
    [InlineData(ConversationActionKind.ExactReply, "Hola")]
    [InlineData(ConversationActionKind.AnswerFromKnowledge, "Abrimos a las nueve")]
    [InlineData(ConversationActionKind.AskButtons, "Elegí un horario")]
    [InlineData(ConversationActionKind.Handoff, null)]
    [InlineData(ConversationActionKind.Ignore, null)]
    public void Rejects_a_form_combined_with_a_second_action(ConversationActionKind other, string? text)
    {
        var candidate = new StructuredFormOfferCandidate(Guid.NewGuid(), Guid.NewGuid(), "Test", "On request", []);
        var turn = Turn(ConversationActionKind.OfferForm, other) with { Candidates = [candidate] };
        var item = new ConversationAgentCase(Guid.NewGuid(), "Caso", "Consulta", ConversationCaseAudience.Customers,
            ConversationInputKind.Text, new(other, null, text, other == ConversationActionKind.AskButtons ? [new("a", "Mañana")] : null), 0, true);
        var config = new ConversationAgentConfig(null, [item], new(Limits, Limits), 1, null, null);
        var second = new ConversationProposedAction(item.Id, other, null, text, null, [], []);
        var offer = new ConversationProposedAction(null, ConversationActionKind.OfferForm, candidate.DefinitionId, null, null, [], []);
        var single = JsonSerializer.Serialize(new ConversationProposal([second]), AssistantChannelTurnBuilder.Json);
        Assert.Equal(other, Assert.Single(AssistantChannelProposalPolicy.Parse(single, turn, config)!.Actions).Kind);
        foreach (var pair in new[] { new[] { offer, second }, new[] { second, offer } })
        {
            var mixed = JsonSerializer.Serialize(new ConversationProposal(pair), AssistantChannelTurnBuilder.Json);
            Assert.Null(AssistantChannelProposalPolicy.Parse(mixed, turn, config));
            Assert.Null(AssistantChannelProposalPolicy.Restore(mixed, turn, config));
        }
    }

    [Fact]
    public void A_question_only_exposes_buttons_with_a_current_candidate_or_no_form_target()
    {
        var available = new StructuredFormOfferCandidate(Guid.NewGuid(), Guid.NewGuid(), "Public", "On request", []);
        var valid = new ConversationCaseButton("valid", "Vigente") { FormId = available.DefinitionId };
        var removed = new ConversationCaseButton("removed", "Retirado") { FormId = Guid.NewGuid() };
        var item = new ConversationAgentCase(Guid.NewGuid(), "Options", "Form request", ConversationCaseAudience.Customers,
            ConversationInputKind.Any, new(ConversationActionKind.AskButtons, null, "¿Qué necesitás?", [valid, removed]), 0, true);

        var option = Assert.Single(ConversationCasePolicy.WithOfferedForms([item], [available]));

        Assert.Equal("¿Qué necesitás?", option.Action.Text);
        Assert.Equal(valid, Assert.Single(option.Action.Buttons!));
    }

    [Fact]
    public void Ties_a_missing_topic_to_the_actual_turn_and_conversation()
    {
        var test = Turn(ConversationActionKind.Handoff);
        test = test with { Messages = [test.Messages[0] with { Text = "¿Me pasás con alguien?" }] };
        var proposal = new ConversationProposal([new(null, ConversationActionKind.Handoff, null, null, null, [], [])],
            new(Guid.NewGuid(), Guid.NewGuid(), "Equipment loan", "A client asked about borrowing equipment."));
        var parsed = AssistantChannelProposalPolicy.Parse(JsonSerializer.Serialize(proposal, AssistantChannelTurnBuilder.Json), test,
            new(null, [], new(Limits, Limits), 0, null, null));

        Assert.Equal(test.TurnId, parsed?.MissingForm?.TurnId);
        Assert.Equal(test.ChannelConversationId, parsed?.MissingForm?.ChannelConversationId);
    }

    [Theory]
    [InlineData("Soy Martina Pérez y quiero saber los horarios.", "Turnos para MARTINA PÉREZ", "Consulta de horarios", false)]
    [InlineData("Hola, me llamo lucía e hice una consulta.", "Horarios", "Lucía pidió información", false)]
    [InlineData("My name is robin. I need help with my order.", "Order status", "Asked by ROBIN", false)]
    [InlineData("Miriam López pregunta por las entregas.", "Entregas", "Consulta de Miriam López", false)]
    [InlineData("Soy cliente y quiero saber el horario de atención.", "Horario de atención", "Consulta general de clientes", true)]
    [InlineData("Mi nombre es Elena y pregunto por atención de urgencia.", "Atención de urgencia", "Consultas fuera de horario", true)]
    [InlineData("My name is Rob. I have a question about robots.", "Robots", "Availability of equipment", true)]
    public void Shared_topics_omit_person_names_from_messages(string incoming, string title, string description, bool keepsTopic)
    {
        var turn = Turn(ConversationActionKind.Handoff, ConversationActionKind.AnswerFromKnowledge);
        turn = turn with { Messages = [turn.Messages[0] with { Text = incoming }] };
        var topic = new StructuredMissingForm(Guid.NewGuid(), Guid.NewGuid(), title, description);
        var proposal = new ConversationProposal([new(null, ConversationActionKind.Handoff, null, null, null, [], [])], topic)
        {
            UnansweredTopic = topic,
        };

        var parsed = AssistantChannelProposalPolicy.Parse(JsonSerializer.Serialize(proposal, AssistantChannelTurnBuilder.Json), turn,
            new(null, [], new(Limits, Limits), 0, null, null));

        Assert.NotNull(parsed);
        Assert.Equal(ConversationActionKind.AnswerFromKnowledge, Assert.Single(parsed.Actions).Kind);
        Assert.Equal(keepsTopic, parsed.MissingForm is not null);
        Assert.Equal(keepsTopic, parsed.UnansweredTopic is not null);
    }

    private static ConversationTurn Turn(params ConversationActionKind[] actions) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new(StructuredRecipientKind.Contact, null, Guid.NewGuid()),
            StructuredConversationInbox.Customers, [new(Guid.NewGuid(), Now, true, ConversationInputKind.Text, "A question")],
            [], [], actions.Select(kind => new ConversationAllowedAction(kind, "")).ToArray());
}
