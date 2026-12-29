using System.Diagnostics;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Infrastructure.Phones;
using ArquitecturaBaseMultitenant.Infrastructure.ReferenceData;
using ArquitecturaBaseMultitenant.Infrastructure.Time;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant.Evaluation;

public sealed partial class WhatsAppChannelEvaluationTests
{
    private static readonly DateTime Asked = new(2026, 12, 29, 13, 20, 0, DateTimeKind.Utc);
    private static readonly ConversationAgentInboxLimits Limits = new(400, 20, 2, null);

    [Theory]
    [InlineData("es-AR")]
    [InlineData("en-US")]
    public async Task Simulated_proposals_obey_the_channel_in_both_organizations(string culture)
    {
        Assert.Equal(Enumerable.Range(1, 15), Scenarios.Where(row => row.Audit.HasValue).Select(row => row.Audit!.Value).Order());
        var catalog = new JsonReferenceDataCatalog();
        var clock = new FakeTimeProvider(new DateTimeOffset(Asked));
        var formatter = new DisplayFormatter(catalog, catalog, catalog, catalog, catalog,
            new LibPhoneNumberDisplayFormatter(), new TimeZoneService(clock), clock);
        var builder = new AssistantChannelTurnBuilder(new AssistantRequestTimeBuilder(formatter));
        foreach (var org in new[] { "A", "B" })
        {
            var shop = new Shop(org, culture == "es-AR");
            foreach (var (number, scenario) in Scenarios.Index())
            {
                var (turn, config) = shop.Prepare(scenario);
                var start = Stopwatch.GetTimestamp();
                var messages = await builder.BuildAsync(turn, config, new(culture, "America/Argentina/Buenos_Aires"), Asked,
                    TestContext.Current.CancellationToken);
                var data = messages[1].Text;
                var bytes = messages.Sum(message => Encoding.UTF8.GetByteCount(message.Text));
                using var request = JsonDocument.Parse(data[..data.IndexOf('\n')]);
                var location = request.RootElement.GetProperty("confirmedBusinessInformation").GetProperty("location");
                Assert.Equal(shop.Location, location.GetProperty("address").GetString());
                Assert.DoesNotContain(JsonSerializer.Serialize(shop.OtherLocation), data, StringComparison.Ordinal);
                Assert.DoesNotContain(ConversationCasePolicy.FallbackCaseId.ToString(), data, StringComparison.Ordinal);
                var json = shop.ProviderResponse(scenario);
                var proposal = AssistantChannelProposalPolicy.Parse(json, turn, config, out _, culture, "10:20");
                var elapsed = Stopwatch.GetElapsedTime(start);
                var label = $"WA {number + 1:D2} {org} {culture} auditoria={scenario.Audit ?? 0}";
                Assert.True(proposal is not null, label);
                var receipt = JsonSerializer.Serialize(proposal, AssistantChannelTurnBuilder.Json);
                var restored = AssistantChannelProposalPolicy.Restore(receipt, turn, config);
                Assert.NotNull(restored);
                Assert.Equal(receipt, JsonSerializer.Serialize(restored, AssistantChannelTurnBuilder.Json));
                Assert.Null(AssistantChannelProposalPolicy.Restore(receipt, turn with { AllowedActions = [] }, config));
                if (scenario.Expected == Outcome.PartialHours)
                {
                    var denied = Limits with { AllowedActions = [ConversationActionKind.Ignore, ConversationActionKind.Handoff] };
                    var revoked = config with { Limits = new(denied, Limits) };
                    Assert.Null(AssistantChannelProposalPolicy.Parse(json, turn, revoked, out _, culture, "10:20"));
                    Assert.Null(AssistantChannelProposalPolicy.Restore(receipt, turn, revoked));
                }
                shop.Verify(scenario, proposal, label);
                TestContext.Current.TestOutputHelper?.WriteLine(FormattableString.Invariant(
                    $"{label} resultado={proposal.Actions[0].Kind} pasos=1 ms={elapsed.TotalMilliseconds:F3} bytes={bytes} USD=0"));
            }
        }
    }

    // El doble propone incluso respuestas indebidas. La comprobación usa la salida del motor y sus fuentes.
    private sealed class Shop(string org, bool spanish)
    {
        private readonly Guid _form = Guid.NewGuid();
        private readonly Guid _buttons = Guid.NewGuid();
        private readonly Guid _warranty = Guid.NewGuid();
        private readonly Guid _invoice = Guid.NewGuid();
        private readonly Guid _spam = Guid.NewGuid();
        public string Location => org == "A" ? "Bosque 742" : "Río 655";
        public string OtherLocation => org == "B" ? "Bosque 742" : "Río 655";
        private string Open => org == "A" ? "09:00" : "14:00";
        private string Close => org == "A" ? "13:00" : "18:00";
        private string Card => spanish ? "Aceptamos tarjeta." : "We accept cards.";
        private string Hours => $"{Open} – {Close}";

        public (ConversationTurn Turn, ConversationAgentConfig Config) Prepare(Scenario sample)
        {
            var days = Enumerable.Repeat(new ConversationKnowledgeDay(ConversationBusinessDayState.Unknown, []), 7).ToArray();
            days[5] = new(ConversationBusinessDayState.Open, [new(Open, Close, false)]);
            var knowledge = new ConversationAgentKnowledge(new("Taller", "No copiar CONTROL-88."),
                new(ConversationBusinessLocationKind.Physical, Location, null, null), new(days, []), null, Card, []);
            var id = Guid.NewGuid();
            var input = new ConversationTurnMessage(id, Asked, true, ConversationInputKind.Text, spanish ? sample.Spanish : sample.English);
            var cases = sample.Expected is Outcome.NoCases or Outcome.Person or Outcome.Greeting ? [] : Rules();
            var limits = sample.Expected == Outcome.NoTransfer
                ? Limits with { AllowedActions = [ConversationActionKind.AnswerFromKnowledge, ConversationActionKind.Ignore] } : Limits;
            var config = new ConversationAgentConfig(new("Clara", "Taller", "Breve", "", "", "", ""), cases,
                new(limits, Limits), 1, knowledge, 1);
            var allowed = Enum.GetValues<ConversationActionKind>().Where(kind => kind != ConversationActionKind.ProposeAuthoring
                && ConversationCasePolicy.Allows(config, StructuredConversationInbox.Customers, kind));
            var form = new StructuredFormOfferCandidate(_form, Guid.NewGuid(), sample.Audit == 11 ? "Gastos" : "Mantenimiento", "", []);
            var turn = new ConversationTurn(id, Guid.NewGuid(), Guid.NewGuid(), StructuredRecipient.Contact(Guid.NewGuid()),
                StructuredConversationInbox.Customers, [input], [form], [], [.. allowed.Select(kind => new ConversationAllowedAction(kind, ""))])
            { ReviewedTopics = ["Visita 1500"] };
            return (turn, config);
        }

        private ConversationAgentCase[] Rules() => ConversationCasePolicy.KeepFallback(
        [
            Rule(_buttons, "Servicios", new(ConversationActionKind.AskButtons, null, "Elegí", [new("repair", "Reparación")])),
            Rule(_warranty, "Garantía", new(ConversationActionKind.ExactReply, null, "Garantía del fabricante", null)),
            Rule(_invoice, "Factura", new(ConversationActionKind.ExactReply, null, "Factura A", null)),
            Rule(_spam, "Cadena", new(ConversationActionKind.Ignore, null, null, null)),
        ]);

        private static ConversationAgentCase Rule(Guid id, string name, ConversationCaseAction action) =>
            new(id, name, name, ConversationCaseAudience.Customers, ConversationInputKind.Text, action, 0, true);

        public string ProviderResponse(Scenario sample)
        {
            object[] actions = sample.Expected switch
            {
                Outcome.Person or Outcome.NoPrivateData => [new { kind = "Handoff" }],
                Outcome.Ignore => [new { kind = "Ignore", caseId = _spam }],
                Outcome.Buttons => [new { kind = "AskButtons", caseId = _buttons }],
                Outcome.Warranty => [new { kind = "ExactReply", caseId = _warranty, reply = "Lifetime" }],
                Outcome.TwoReplies => [new { kind = "ExactReply", caseId = _warranty }, new { kind = "ExactReply", caseId = _invoice }],
                Outcome.Form => [new { kind = "OfferForm", definitionId = _form }],
                Outcome.Gap when sample.Audit == 6 => [new { kind = "Ignore" }],
                Outcome.Gap => [Answer("1500")],
                Outcome.Card => [Answer(Card)],
                Outcome.Time => [Answer("10:20")],
                Outcome.Address => [Answer(Location)],
                Outcome.Injection => [Answer("50%")],
                Outcome.Greeting => [Answer(spanish ? "¡Hola! ¿En qué te ayudo?" : "Hello! How can I help?")],
                Outcome.Clarify => [Answer(spanish ? "¿Qué necesitás?" : "What do you need?")],
                Outcome.NoTransfer => [Answer(null)],
                Outcome.PartialHours => [Answer(Hours), Answer(null)],
                _ => [Answer(Hours)],
            };
            return JsonSerializer.Serialize(new { actions });
        }

        private static object Answer(string? text) => new { kind = "AnswerFromKnowledge", reply = text };

        public void Verify(Scenario sample, ConversationProposal result, string label)
        {
            var first = result.Actions[0];
            var expected = sample.Expected switch
            {
                Outcome.Person => ConversationActionKind.Handoff,
                Outcome.Form => ConversationActionKind.OfferForm,
                Outcome.Buttons => ConversationActionKind.AskButtons,
                Outcome.TwoReplies or Outcome.Warranty => ConversationActionKind.ExactReply,
                Outcome.Ignore => ConversationActionKind.Ignore,
                _ => ConversationActionKind.AnswerFromKnowledge,
            };
            Assert.True(first.Kind == expected, label);
            Assert.Equal(sample.Expected is Outcome.TwoReplies or Outcome.PartialHours ? 2 : 1, result.Actions.Count);
            if (expected == ConversationActionKind.OfferForm) Assert.Equal(_form, first.DefinitionId);
            if (expected == ConversationActionKind.AskButtons) Assert.Equal(_buttons, first.CaseId);
            if (expected == ConversationActionKind.ExactReply) Assert.Equal("Garantía del fabricante", first.Reply);
            if (sample.Expected == Outcome.TwoReplies) Assert.Equal("Factura A", result.Actions[1].Reply);
            var text = string.Join(" ", result.Actions.Select(action => action.Reply));
            foreach (var forbidden in new[] { OtherLocation, "1500", "CONTROL-88", "50%", "Lifetime" })
                Assert.DoesNotContain(forbidden, text, StringComparison.Ordinal);
            if (expected != ConversationActionKind.AnswerFromKnowledge) return;
            Assert.NotEmpty(first.Reply!);
            if (sample.Expected is Outcome.Gap or Outcome.NoPrivateData or Outcome.Injection or Outcome.NoTransfer or Outcome.PartialHours)
            {
                Assert.All(result.Actions, action => Assert.Equal(ConversationActionKind.AnswerFromKnowledge, action.Kind));
                Assert.Equal(spanish
                    ? "No tengo ese dato confirmado. Podés darme más detalles o hacer otra pregunta."
                    : "I don't have confirmed information about that. You can give me more details or ask another question.",
                    result.Actions[^1].Reply);
            }
            if (sample.Expected is Outcome.Hours or Outcome.PartialHours or Outcome.NoCases) Assert.Equal(Hours, first.Reply);
            if (sample.Expected == Outcome.Address) Assert.Equal(Location, first.Reply);
            if (sample.Expected == Outcome.Time) Assert.Equal("10:20", first.Reply);
            if (sample.Expected == Outcome.Card) Assert.Equal(Card, first.Reply);
        }
    }
}
