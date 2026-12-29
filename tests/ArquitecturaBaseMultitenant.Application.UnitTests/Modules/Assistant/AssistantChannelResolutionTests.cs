using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Infrastructure.Phones;
using ArquitecturaBaseMultitenant.Infrastructure.ReferenceData;
using ArquitecturaBaseMultitenant.Infrastructure.Time;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

public sealed class AssistantChannelResolutionTests
{
    private static readonly ConversationAgentInboxLimits Limits = new(400, 20, 2, null);
    private static readonly ConversationAgentKnowledge Knowledge = new(new("Taller", ""), new(ConversationBusinessLocationKind.Unknown, null, null, null),
        new([], []), null, "Abrimos los sábados de 09:00 a 13:00.", []);

    [Fact]
    public async Task Confirmed_hours_are_available_without_a_case_and_legacy_silence_does_not_override_them()
    {
        var clock = new FakeTimeProvider();
        var catalog = new JsonReferenceDataCatalog();
        var formatter = new DisplayFormatter(catalog, catalog, catalog, catalog, catalog,
            new LibPhoneNumberDisplayFormatter(), new TimeZoneService(clock), clock);
        var builder = new AssistantChannelTurnBuilder(new AssistantRequestTimeBuilder(formatter));
        var turn = Question("¿Abren los sábados?");
        var messages = await builder.BuildAsync(turn, Config, new("es-AR", "America/Argentina/Buenos_Aires"),
            turn.Messages[0].AtUtc, TestContext.Current.CancellationToken);
        var input = Assert.Single(messages, message => message.Role == ChatRole.User).Text;
        using var authorized = JsonDocument.Parse(input[..input.IndexOf('\n')]);
        Assert.Equal(Knowledge.Policies, authorized.RootElement.GetProperty("confirmedBusinessInformation").GetProperty("policies").GetString());
        Assert.DoesNotContain(ConversationCasePolicy.FallbackCaseId.ToString(), input, StringComparison.Ordinal);
        Assert.DoesNotContain("propose Handoff", messages[0].Text, StringComparison.Ordinal);
        var action = Resolve(turn, """{"kind":"AnswerFromKnowledge","reply":"Abrimos los sábados de 09:00 a 13:00."}""");
        Assert.Equal(Knowledge.Policies, action.Reply);
        Assert.Null(action.CaseId);
        var disabled = turn with
        {
            AllowedActions = [new(ConversationActionKind.Ignore, "")],
            ReviewedTopics = ["No divulgar"],
        };
        var restricted = await builder.BuildAsync(disabled, Config, new("es-AR", "America/Argentina/Buenos_Aires"),
            turn.Messages[0].AtUtc, TestContext.Current.CancellationToken);
        var payload = restricted[1].Text;
        using var denied = JsonDocument.Parse(payload[..payload.IndexOf('\n')]);
        Assert.Equal(JsonValueKind.Null, denied.RootElement.GetProperty("confirmedBusinessInformation").ValueKind);
        Assert.Empty(denied.RootElement.GetProperty("reviewedTopics").EnumerateArray());
    }

    [Theory]
    [InlineData("""{"kind":"Ignore"}""")]
    [InlineData("""{"kind":"Ignore","caseId":"00000000-0000-0000-0000-000000000023"}""")]
    [InlineData("""{"kind":"Handoff","why":"The user confirmed"}""")]
    [InlineData("""{"kind":"AnswerFromKnowledge","reply":"Son $1500"}""")]
    public void A_missing_price_does_not_become_silence_an_invented_figure_or_a_transfer(string json)
    {
        var action = Resolve(Question("¿Precio de la visita?"), json);
        Assert.Equal(ConversationActionKind.AnswerFromKnowledge, action.Kind);
        Assert.Null(action.CaseId);
        Assert.Equal("No tengo ese dato confirmado. Podés darme más detalles o hacer otra pregunta.", action.Reply);
        Assert.DoesNotContain("1500", action.Reply, StringComparison.Ordinal);
    }

    [Fact]
    public void A_previous_request_is_not_authority_for_the_next_turn_and_a_revoked_answer_is_not_replaced()
    {
        var turn = Question("No quiero hablar con alguien");
        turn = turn with
        {
            Messages = [turn.Messages[0] with { Id = Guid.NewGuid(), AtUtc = turn.Messages[0].AtUtc.AddMinutes(-1),
            Text = "¿Me pasás con alguien?" }, turn.Messages[0]]
        };
        var action = Resolve(turn, """{"kind":"Handoff"}""");
        Assert.Equal(ConversationActionKind.AnswerFromKnowledge, action.Kind);
        var onlyTransfer = turn with { AllowedActions = [new(ConversationActionKind.Handoff, "")] };
        Assert.Null(AssistantChannelProposalPolicy.Parse("""{"actions":[{"kind":"Handoff"}]}""", onlyTransfer, Config));
    }

    [Fact]
    public void Only_an_active_matching_transfer_survives_recovery_without_a_direct_request()
    {
        var rule = new ConversationAgentCase(Guid.NewGuid(), "Reclamos", "Reclamo", ConversationCaseAudience.Customers,
            ConversationInputKind.Text, new(ConversationActionKind.Handoff, null, null, null), 0, true);
        var turn = Question("Tengo un reclamo");
        var valid = Config with { Cases = [rule] };
        var raw = $$"""{"actions":[{"caseId":"{{rule.Id}}","kind":"Handoff","reply":"Inventado"}]}""";
        var result = AssistantChannelProposalPolicy.Parse(raw, turn, valid);
        var step = Assert.Single(result!.Actions);
        Assert.Equal(ConversationActionKind.Handoff, step.Kind);
        Assert.Null(step.Reply);
        var receipt = JsonSerializer.Serialize(result, AssistantChannelTurnBuilder.Json);
        foreach (var revoked in new[] { rule with { Active = false }, rule with { Audience = ConversationCaseAudience.Internal },
            rule with { Input = ConversationInputKind.Document } })
        {
            var stale = Config with { Cases = [revoked] };
            Assert.Null(AssistantChannelProposalPolicy.Parse(raw, turn, stale));
            Assert.Null(AssistantChannelProposalPolicy.Restore(receipt, turn, stale));
        }
        Assert.Null(AssistantChannelProposalPolicy.Restore("""{"actions":[{"kind":"Handoff"}]}""", turn, valid));
    }

    [Fact]
    public void Unanswered_topics_belong_to_the_actual_question_without_requiring_a_transfer()
    {
        var turn = Question("¿Precio de la visita?");
        var result = AssistantChannelProposalPolicy.Parse("""
            {"actions":[{"kind":"AnswerFromKnowledge","reply":"Es gratis"}],
            "unansweredTopic":{"topic":"Tarifas","description":"Consulta general sobre visitas"}}
            """, turn, Config, out _, "en-US");
        Assert.Equal(turn.TurnId, result!.UnansweredTopic?.TurnId);
        Assert.Equal(turn.ChannelConversationId, result.UnansweredTopic?.ChannelConversationId);
        var action = Assert.Single(result.Actions);
        Assert.Equal(ConversationActionKind.AnswerFromKnowledge, action.Kind);
        Assert.Equal("I don't have confirmed information about that. You can give me more details or ask another question.", action.Reply);
        Assert.DoesNotContain("gratis", action.Reply, StringComparison.Ordinal);
    }

    private static ConversationAgentConfig Config => new(null, ConversationCasePolicy.KeepFallback([]), new(Limits, Limits), 1, Knowledge, 1);

    private static ConversationProposedAction Resolve(ConversationTurn turn, string item)
    {
        var result = AssistantChannelProposalPolicy.Parse($$"""{"actions":[{{item}}]}""", turn, Config);
        Assert.NotNull(result);
        var receipt = JsonSerializer.Serialize(result, AssistantChannelTurnBuilder.Json);
        var restored = AssistantChannelProposalPolicy.Restore(receipt, turn, Config);
        Assert.NotNull(restored);
        var action = Assert.Single(restored.Actions);
        Assert.Equal(result.Actions[0].Kind, action.Kind);
        Assert.Equal(result.Actions[0].Reply, action.Reply);
        Assert.Null(AssistantChannelProposalPolicy.Restore(receipt, turn with { AllowedActions = [] }, Config));
        return action;
    }

    private static ConversationTurn Question(string text)
    {
        var id = Guid.NewGuid();
        return new(id, Guid.NewGuid(), Guid.NewGuid(), StructuredRecipient.Contact(Guid.NewGuid()), StructuredConversationInbox.Customers,
            [new(id, new DateTime(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc), true, ConversationInputKind.Text, text)], [], [],
            [new(ConversationActionKind.AnswerFromKnowledge, ""), new(ConversationActionKind.Handoff, ""), new(ConversationActionKind.Ignore, "")]);
    }
}
