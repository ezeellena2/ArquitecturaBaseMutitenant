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

    [Theory]
    [InlineData("¿Precio de la visita?", "Es gratis", false)]
    [InlineData("¿Precio de la visita?", "Cuesta 1500 pesos", true)]
    [InlineData("¿Precio de la visita?", "1500", true)]
    [InlineData("¿Precio de la visita?", "No tiene costo", false)]
    [InlineData("¿Dónde queda?", "Av. Norte 1500. La visita es gratis.", true)]
    [InlineData("¿Dónde queda?", "Av. Norte 1500. La visita es sin costo.", true)]
    [InlineData("¿Abren los sábados y cuánto cuesta la visita?", "Abrimos los sábados. Son 1500", true)]
    [InlineData("¿La visita cuesta 1500 pesos?", "Sí", true)]
    [InlineData("¿Cuánto?", "1500", true)]
    [InlineData("¿Qué valor tiene la visita?", "Son 1500", true)]
    [InlineData("¿Qué me podés contar de la visita?", "Son 1500", true)]
    [InlineData("Tell me about the visit.", "It's 1500", true)]
    [InlineData("¿Dónde queda?", "La visita sale 1500", true)]
    [InlineData("How much is a visit?", "It's free", false)]
    [InlineData("How much is a visit?", "It costs 1500 pesos", true)]
    [InlineData("Where are you?", "The visit is USD 1500.", true)]
    public void A_price_needs_more_than_a_number_or_an_unreported_gap(string question, string reply, bool address)
    {
        var turn = Question(question);
        var knowledge = address ? Knowledge with { Location = new(ConversationBusinessLocationKind.Physical, "Av. Norte 1500", null, null) } : Knowledge;
        var agent = Config with { Knowledge = knowledge };
        var raw = ModelReply(reply);
        var proposal = AssistantChannelProposalPolicy.Parse(raw, turn, agent, out _, "es-AR");
        var action = Assert.Single(proposal!.Actions);
        Assert.Equal(ConversationActionKind.AnswerFromKnowledge, action.Kind);
        Assert.Equal("No tengo ese dato confirmado. Podés darme más detalles o hacer otra pregunta.", action.Reply);
        var safe = JsonSerializer.Serialize(proposal, AssistantChannelTurnBuilder.Json);
        Assert.Equal(action.Reply, Assert.Single(AssistantChannelProposalPolicy.Restore(safe, turn, agent)!.Actions).Reply);
    }

    [Theory]
    [InlineData("Es gratis")]
    [InlineData("Cuesta 1500 pesos")]
    public void An_old_receipt_is_not_proof_of_a_price(string reply)
    {
        var turn = Question("¿Precio de la visita?");
        var knowledge = Knowledge with { Location = new(ConversationBusinessLocationKind.Physical, "Av. Norte 1500", null, null) };
        Assert.Null(AssistantChannelProposalPolicy.Restore(ModelReply(reply), turn, Config with { Knowledge = knowledge }));
    }

    [Theory]
    [InlineData("¿Precio de la visita?", "Es gratis")]
    [InlineData("¿Precio de la visita?", "Cuesta 1500 pesos")]
    [InlineData("¿Precio de la visita?", "La visita cuesta $1500.")]
    [InlineData("¿Precio de la visita?", "La visita es gratis solo para socios.")]
    [InlineData("What does a visit cost?", "It's free")]
    public void Only_current_authorized_knowledge_can_support_a_price_on_both_paths(string question, string reply)
    {
        var turn = Question(question);
        var raw = ModelReply(reply);
        var knowledge = Knowledge with { Faq = [new(Guid.NewGuid(), question, reply)] };
        var agent = Config with { Knowledge = knowledge };
        var valid = AssistantChannelProposalPolicy.Parse(raw, turn, agent);
        Assert.Equal(reply, Assert.Single(valid!.Actions).Reply);
        var receipt = JsonSerializer.Serialize(valid, AssistantChannelTurnBuilder.Json);
        Assert.Equal(reply, Assert.Single(AssistantChannelProposalPolicy.Restore(receipt, turn, agent)!.Actions).Reply);
        var revoked = turn with { AllowedActions = [] };
        Assert.Null(AssistantChannelProposalPolicy.Parse(raw, revoked, agent));
        Assert.Null(AssistantChannelProposalPolicy.Restore(receipt, revoked, agent));
        var unrelated = Knowledge with { Faq = [new(Guid.NewGuid(), "¿Precio del envío?", reply)] };
        foreach (var changed in new[] { Knowledge, unrelated, knowledge with { Faq = [new(Guid.NewGuid(), question, "Cuesta 2500 pesos")] } })
        {
            var current = Config with { Knowledge = changed, KnowledgeVersion = 2 };
            Assert.Null(AssistantChannelProposalPolicy.Restore(receipt, turn, current));
            Assert.NotEqual(reply, Assert.Single(AssistantChannelProposalPolicy.Parse(raw, turn, current)!.Actions).Reply);
        }
    }

    [Theory]
    [InlineData("¿Precio de la visita?", "La visita cuesta 1500 pesos.", true)]
    [InlineData("¿Precio del Plan A?", "El Plan A cuesta 1500 pesos.", true)]
    [InlineData("What does Plan A cost?", "Plan A costs 1500 pesos.", true)]
    [InlineData("¿Precio del plan?", "El plan cuesta 1500 pesos.", true)]
    [InlineData("¿Cuánto sale la visita?", "La visita cuesta 1500 pesos.", true)]
    [InlineData("¿Precio de la visita?", "La visita es gratuita.", false)]
    [InlineData("How much is a visit?", "A visit costs 1500 pesos.", true)]
    [InlineData("How much is a visit?", "A visit is free.", false)]
    public void A_confirmed_price_or_free_service_can_be_quoted_and_recovered(string question, string fact, bool product)
    {
        var knowledge = product ? Knowledge with { Products = fact } : Knowledge with { Policies = fact };
        var agent = Config with { Knowledge = knowledge };
        var turn = Question(question);
        var proposal = AssistantChannelProposalPolicy.Parse(ModelReply(fact), turn, agent);
        Assert.Equal(fact, Assert.Single(proposal!.Actions).Reply);
        var receipt = JsonSerializer.Serialize(proposal, AssistantChannelTurnBuilder.Json);
        Assert.Equal(fact, Assert.Single(AssistantChannelProposalPolicy.Restore(receipt, turn, agent)!.Actions).Reply);
        Assert.Null(AssistantChannelProposalPolicy.Restore(receipt, turn, Config));
    }

    [Theory]
    [InlineData("La visita no es gratis.", "La visita es gratis.")]
    [InlineData("La visita es gratis solo para socios.", "La visita es gratis.")]
    [InlineData("La visita cuesta 1500 pesos.", "La visita cuesta 1500 dólares.")]
    [InlineData("La visita cuesta 1500 pesos.", "La visita cuesta 15000 pesos.")]
    [InlineData("El envío cuesta 1500 pesos.", "La visita cuesta 1500 pesos.")]
    [InlineData("El envío cuesta 1500 pesos.", "El envío cuesta 1500 pesos.")]
    public void A_different_service_amount_currency_or_condition_is_not_price_evidence(string source, string reply)
    {
        var agent = Config with { Knowledge = Knowledge with { Products = source } };
        var turn = Question("¿Precio de la visita?");
        var raw = ModelReply(reply);
        var result = AssistantChannelProposalPolicy.Parse(raw, turn, agent, out _, "en-US");
        var safe = Assert.Single(result!.Actions);
        Assert.Equal("I don't have confirmed information about that. You can give me more details or ask another question.", safe.Reply);
        Assert.Null(AssistantChannelProposalPolicy.Restore(raw, turn, agent));
        Assert.Equal(safe.Reply, Assert.Single(AssistantChannelProposalPolicy.Restore(
            JsonSerializer.Serialize(result, AssistantChannelTurnBuilder.Json), turn, agent)!.Actions).Reply);
    }

    [Theory]
    [InlineData("¿Cuánto me sale la visita?", "1500", false)]
    [InlineData("¿Cuánto me sale la visita?", "1500", true)]
    [InlineData("¿Dónde queda?", "La visita: 1500 ars", false)]
    [InlineData("¿Dónde queda?", "La visita: 1500 ars", true)]
    [InlineData("¿Dónde queda?", "Av. Norte 1500. Visita 1500", false)]
    [InlineData("¿Dónde queda?", "Av. Norte 1500. Visita 1500", true)]
    [InlineData("¿Cuánto me sale la visita?", "Av. Norte 1500", true)]
    [InlineData("¿Cuánto me sale la visita?", "Av. Norte 1500", false)]
    [InlineData("¿Cuánto me saldría?", "1 500", false)]
    [InlineData("¿Qué ofrecen?", "Visita → 1500", false)]
    [InlineData("Where is the shop?", "Visit: 1500 ars", true)]
    [InlineData("¿Precio del Plan A?", "El plan cuesta 1500 pesos.", false)]
    [InlineData("¿Precio del Plan A?", "El plan cuesta 1500 pesos.", true)]
    [InlineData("¿Precio del Plan A?", "El plan B cuesta 1500 pesos.", false)]
    [InlineData("¿Precio del Plan A?", "El plan B cuesta 1500 pesos.", true)]
    [InlineData("What does Plan A cost?", "The plan costs 1500 pesos.", false)]
    [InlineData("What does Plan A cost?", "The plan costs 1500 pesos.", true)]
    public void A_figure_needs_its_own_fact_and_the_complete_service_identity(string question, string reply, bool replay)
    {
        var turn = Question(question);
        var facts = Knowledge with
        {
            Location = new(ConversationBusinessLocationKind.Physical, "Av. Norte 1500", null, null),
            Products = question.Contains("Plan A", StringComparison.Ordinal) ? reply : null,
        };
        var config = Config with { Knowledge = facts };
        var raw = ModelReply(reply);
        if (replay)
        {
            Assert.Null(AssistantChannelProposalPolicy.Restore(raw, turn, config));
            return;
        }
        var action = Assert.Single(AssistantChannelProposalPolicy.Parse(raw, turn, config)!.Actions);
        Assert.Equal(ConversationActionKind.AnswerFromKnowledge, action.Kind);
        Assert.Equal("No tengo ese dato confirmado. Podés darme más detalles o hacer otra pregunta.", action.Reply);
    }

    [Fact]
    public void Duration_is_not_treated_as_a_price()
    {
        const string duration = "La visita dura 20 minutos.";
        var agent = Config with { Knowledge = Knowledge with { Policies = duration } };
        var turn = Question("¿Cuánto dura la visita?");
        var result = AssistantChannelProposalPolicy.Parse(ModelReply(duration), turn, agent);
        Assert.Equal(duration, Assert.Single(result!.Actions).Reply);
        Assert.Equal(duration, Assert.Single(AssistantChannelProposalPolicy.Restore(ModelReply(duration), turn, agent)!.Actions).Reply);
        var price = Question("¿Cuánto me saldría la visita?");
        var raw = ModelReply("20");
        Assert.NotEqual("20", Assert.Single(AssistantChannelProposalPolicy.Parse(raw, price, agent)!.Actions).Reply);
        Assert.Null(AssistantChannelProposalPolicy.Restore(raw, price, agent));
    }

    [Fact]
    public void A_price_in_a_question_or_review_topic_is_not_a_confirmed_answer()
    {
        const string question = "¿La visita cuesta 1500 pesos?";
        var turn = Question(question) with { ReviewedTopics = ["La visita cuesta 1500 pesos."] };
        var knowledge = Knowledge with { Faq = [new(Guid.NewGuid(), question, "Consultá en recepción.")] };
        var agent = Config with { Knowledge = knowledge };
        var raw = ModelReply("La visita cuesta 1500 pesos.");
        var result = AssistantChannelProposalPolicy.Parse(raw, turn, agent);
        Assert.Equal("No tengo ese dato confirmado. Podés darme más detalles o hacer otra pregunta.", Assert.Single(result!.Actions).Reply);
        Assert.Null(AssistantChannelProposalPolicy.Restore(raw, turn, agent));
    }

    [Fact]
    public void An_address_remains_usable_and_a_missing_price_does_not_erase_the_other_answer()
    {
        var agent = Config with { Knowledge = Knowledge with { Location = new(ConversationBusinessLocationKind.Physical, "Av. Norte 1500", null, null) } };
        var address = AssistantChannelProposalPolicy.Parse(ModelReply("Av. Norte 1500"), Question("¿Dónde queda?"), agent);
        Assert.Equal("Av. Norte 1500", Assert.Single(address!.Actions).Reply);
        Assert.Equal("Av. Norte 1500", Assert.Single(AssistantChannelProposalPolicy.Restore(
            ModelReply("Av. Norte 1500"), Question("¿Dónde queda?"), agent)!.Actions).Reply);
        var turn = Question("¿Abren los sábados y cuánto cuesta la visita?");
        var result = AssistantChannelProposalPolicy.Parse("""
            {"actions":[{"kind":"AnswerFromKnowledge","reply":"Abrimos los sábados de 09:00 a 13:00."},
            {"kind":"AnswerFromKnowledge","reply":"Cuesta 1500 pesos"}]}
            """, turn, agent);
        var receipt = JsonSerializer.Serialize(result, AssistantChannelTurnBuilder.Json);
        foreach (var proposal in new[] { result, AssistantChannelProposalPolicy.Restore(receipt, turn, agent) })
            Assert.Collection(proposal!.Actions, hours => Assert.Equal(Knowledge.Policies, hours.Reply),
                missing => Assert.Equal("No tengo ese dato confirmado. Podés darme más detalles o hacer otra pregunta.", missing.Reply));
    }

    [Theory]
    [InlineData("¿Qué horario tienen hoy?", "09:00 – 13:00", true, false)]
    [InlineData("¿Qué horario tienen hoy?", "09:00 – 13:00", true, true)]
    [InlineData("¿Qué horario tienen hoy?", "09:00 – 13:00", false, false)]
    [InlineData("¿Qué horario tienen hoy?", "09:00 – 13:00", false, true)]
    [InlineData("What are your hours today?", "09:00 – 13:00", true, false)]
    [InlineData("What are your hours today?", "09:00 – 13:00", false, true)]
    [InlineData("¿Abren hoy?", "Hoy abrimos.", true, false)]
    [InlineData("Are you open today?", "We are open today.", true, true)]
    public void Today_cannot_borrow_a_weekly_slot_against_a_special_date(string question, string reply, bool closed, bool replay)
    {
        var turn = Question(question);
        var today = new DateOnly(2026, 12, 29);
        var special = closed ? new ConversationKnowledgeSpecialDate(today, ConversationBusinessDayState.Closed, [])
            : new ConversationKnowledgeSpecialDate(today, ConversationBusinessDayState.Open, [new("14:00", "18:00", false)]);
        var agent = Schedule([special]);
        var raw = ModelReply(reply);
        if (replay)
        {
            Assert.Null(AssistantChannelProposalPolicy.Restore(raw, turn, agent, out _, localDate: today));
            return;
        }
        var proposal = AssistantChannelProposalPolicy.Parse(raw, turn, agent, out _, "es-AR", "Hora del pedido: 29/12/2026 09:00", localDate: today);
        var action = Assert.Single(proposal!.Actions);
        Assert.Equal(ConversationActionKind.AnswerFromKnowledge, action.Kind);
        Assert.Equal("No tengo ese dato confirmado. Podés darme más detalles o hacer otra pregunta.", action.Reply);
    }

    [Theory]
    [InlineData("¿Qué horario tienen hoy?", "09:00 – 13:00", null)]
    [InlineData("What are your hours today?", "09:00 – 13:00", null)]
    [InlineData("¿Qué horario tienen hoy?", "14:00 – 18:00", ConversationBusinessDayState.Open)]
    [InlineData("What are your hours today?", "14:00 – 18:00", ConversationBusinessDayState.Open)]
    [InlineData("¿Abren hoy?", "Hoy estamos cerrados.", ConversationBusinessDayState.Closed)]
    [InlineData("Are you open today?", "We are closed today.", ConversationBusinessDayState.Closed)]
    public void Today_uses_the_organizations_local_date_on_both_paths(string question, string reply, ConversationBusinessDayState? state)
    {
        var turn = Question(question);
        // Ya es miércoles en UTC, todavía es martes para el negocio.
        var instant = new DateTime(2026, 12, 30, 1, 30, 0, DateTimeKind.Utc);
        turn = turn with { Messages = [turn.Messages[0] with { AtUtc = instant }] };
        var zones = new TimeZoneService(new FakeTimeProvider());
        var day = AssistantChannelTurnBuilder.LocalDate(turn, new("es-AR", "America/Argentina/Buenos_Aires"), zones);
        var today = new DateOnly(2026, 12, 29);
        Assert.Equal(today, day);
        Assert.Equal(today.AddDays(1), AssistantChannelTurnBuilder.LocalDate(turn, new("en-US", "UTC"), zones));
        var agent = Schedule(state is null ? [] : [new(today, state.Value,
            state == ConversationBusinessDayState.Open ? [new("14:00", "18:00", false)] : [])]);
        var proposal = AssistantChannelProposalPolicy.Parse(ModelReply(reply), turn, agent, out _, localDate: day);
        Assert.Equal(reply, Assert.Single(proposal!.Actions).Reply);
        var receipt = JsonSerializer.Serialize(proposal, AssistantChannelTurnBuilder.Json);
        Assert.Equal(reply, Assert.Single(AssistantChannelProposalPolicy.Restore(receipt, turn, agent, out _, localDate: day)!.Actions).Reply);
        var unknown = Schedule([new(today, ConversationBusinessDayState.Unknown, [])]);
        Assert.Null(AssistantChannelProposalPolicy.Restore(receipt, turn, unknown, out _, localDate: day));
    }

    [Theory]
    [InlineData("09:00 – 13:00", null)]
    [InlineData("09:00 – 13:00", 28)]
    [InlineData("14:00 – 18:00", 29)]
    [InlineData("09:00 – 18:00", 29)]
    [InlineData("Hoy estamos cerrados.", 29)]
    public void An_unknown_or_different_day_cannot_supply_todays_hours(string reply, int? day)
    {
        var turn = Question("¿Qué horario tienen hoy?");
        var agent = Schedule([]);
        var raw = ModelReply(reply);
        DateOnly? local = day.HasValue ? new DateOnly(2026, 12, day.Value) : null;
        var result = AssistantChannelProposalPolicy.Parse(raw, turn, agent, out _, "es-AR", localDate: local);
        Assert.Equal("No tengo ese dato confirmado. Podés darme más detalles o hacer otra pregunta.", Assert.Single(result!.Actions).Reply);
        Assert.Null(AssistantChannelProposalPolicy.Restore(raw, turn, agent, out _, localDate: local));
    }

    [Fact]
    public void A_closure_overrides_the_weekly_faq_without_erasing_a_separate_confirmed_price()
    {
        const string query = "¿Abren hoy y cuánto cuesta la visita?";
        const string price = "La visita cuesta 1500 pesos.";
        var turn = Question(query);
        var today = new DateOnly(2026, 12, 29);
        var schedule = Schedule([new(today, ConversationBusinessDayState.Closed, [])]);
        var agent = schedule with
        {
            Knowledge = schedule.Knowledge! with
            {
                Products = price,
                Faq = [new(Guid.NewGuid(), query, "09:00 – 13:00")],
            }
        };
        var proposal = AssistantChannelProposalPolicy.Parse("""
            {"actions":[{"kind":"AnswerFromKnowledge","reply":"09:00 – 13:00"},
            {"kind":"AnswerFromKnowledge","reply":"La visita cuesta 1500 pesos."}]}
            """, turn, agent, out _, "es-AR", localDate: today);
        var receipt = JsonSerializer.Serialize(proposal, AssistantChannelTurnBuilder.Json);
        foreach (var current in new[] { proposal, AssistantChannelProposalPolicy.Restore(receipt, turn, agent, out _, localDate: today) })
            Assert.Collection(current!.Actions,
                missing => Assert.Equal("No tengo ese dato confirmado. Podés darme más detalles o hacer otra pregunta.", missing.Reply),
                quote => Assert.Equal(price, quote.Reply));
    }

    [Theory]
    [InlineData("¿Trabajan hoy?", "09:00 – 13:00", true, false)]
    [InlineData("¿Trabajan hoy?", "09:00 – 13:00", true, true)]
    [InlineData("¿Trabajan hoy?", "09:00 – 13:00", false, false)]
    [InlineData("¿Trabajan hoy?", "09:00 – 13:00", false, true)]
    [InlineData("¿Y hoy?", "09:00-13:00", true, false)]
    [InlineData("¿Y hoy?", "09:00-13:00", false, true)]
    [InlineData("Do you work today?", "09:00 to 13:00", true, false)]
    [InlineData("Do you work today?", "09:00 to 13:00", false, true)]
    [InlineData("¿Trabajan hoy?", "De 09:00 a 13:00", true, true)]
    [InlineData("¿Trabajan hoy?", "De 9 a 13", true, false)]
    [InlineData("Are you working today?", "9 AM to 1 PM", true, true)]
    [InlineData("¿Trabajan hoy?", "Sí", true, false)]
    [InlineData("¿Trabajan hoy?", "Hoy trabajamos.", true, true)]
    [InlineData("Are you working today?", "Yes", true, false)]
    public void A_range_in_a_faq_depends_on_todays_calendar_even_without_schedule_keywords(
        string question, string interval, bool closed, bool replay)
    {
        var turn = Question(question);
        var date = new DateOnly(2026, 12, 29);
        var schedule = Schedule(closed ? [new(date, ConversationBusinessDayState.Closed, [])] : []);
        var config = schedule with { Knowledge = schedule.Knowledge! with { Faq = [new(Guid.NewGuid(), question, interval)] } };
        var raw = ModelReply(interval);
        DateOnly? localDate = closed ? date : null;
        if (replay)
        {
            Assert.Null(AssistantChannelProposalPolicy.Restore(raw, turn, config, out _, localDate));
            return;
        }
        var result = AssistantChannelProposalPolicy.Parse(raw, turn, config, out _, "es-AR", localDate: localDate);
        Assert.Equal("No tengo ese dato confirmado. Podés darme más detalles o hacer otra pregunta.", Assert.Single(result!.Actions).Reply);
    }

    [Theory]
    [InlineData("¿Trabajan hoy?", "09:00 – 13:00")]
    [InlineData("Do you work today?", "09:00 to 13:00")]
    public void A_range_is_supported_on_the_open_day_without_a_faq(string question, string interval)
    {
        var turn = Question(question);
        var date = new DateOnly(2026, 12, 29);
        var config = Schedule([]);
        var raw = ModelReply(interval);
        var result = AssistantChannelProposalPolicy.Parse(raw, turn, config, out _, localDate: date);
        Assert.Equal(interval, Assert.Single(result!.Actions).Reply);
        Assert.Equal(interval, Assert.Single(AssistantChannelProposalPolicy.Restore(raw, turn, config, out _, date)!.Actions).Reply);
    }

    [Theory]
    [InlineData("¿Abren hoy y dónde queda?", false)]
    [InlineData("¿Abren hoy y dónde queda?", true)]
    [InlineData("Are you open today and where are you?", false)]
    [InlineData("Are you open today and where are you?", true)]
    public void An_authorized_address_survives_the_missing_hours_in_a_double_question(string question, bool replay)
    {
        const string address = "Av. Norte 1500";
        const string missing = "No tengo ese dato confirmado. Podés darme más detalles o hacer otra pregunta.";
        var turn = Question(question);
        var config = Config with { Knowledge = Knowledge with { Location = new(ConversationBusinessLocationKind.Physical, address, null, null) } };
        var raw = JsonSerializer.Serialize(new
        {
            actions = new[]
        {
            new { kind = "AnswerFromKnowledge", reply = replay ? missing : "09:00 – 13:00" },
            new { kind = "AnswerFromKnowledge", reply = address },
        }
        });
        var result = replay ? AssistantChannelProposalPolicy.Restore(raw, turn, config)
            : AssistantChannelProposalPolicy.Parse(raw, turn, config, out _, "es-AR");
        Assert.NotNull(result);
        Assert.Collection(result.Actions, first => Assert.Equal(missing, first.Reply), second => Assert.Equal(address, second.Reply));
    }

    [Theory]
    [InlineData("¿Cuánto cuesta la visita hoy?", "09:00 – 13:00")]
    [InlineData("¿Abren hoy?", "Av. Norte 1500")]
    [InlineData("¿Abren hoy y dónde queda?", "1500")]
    [InlineData("¿Abren hoy y dónde queda?", "Av. Norte 1500. Es gratis.")]
    [InlineData("¿Abren hoy y dónde queda?", "Av. Norte 1500 de 09:00 a 13:00")]
    public void Todays_hours_and_address_do_not_prove_a_different_answer(string question, string reply)
    {
        var turn = Question(question);
        var agent = Schedule([]);
        var config = agent with { Knowledge = agent.Knowledge! with { Location = new(ConversationBusinessLocationKind.Physical, "Av. Norte 1500", null, null) } };
        var date = new DateOnly(2026, 12, 29);
        var raw = ModelReply(reply);
        var proposed = AssistantChannelProposalPolicy.Parse(raw, turn, config, out _, "es-AR", localDate: date);
        Assert.Equal("No tengo ese dato confirmado. Podés darme más detalles o hacer otra pregunta.", Assert.Single(proposed!.Actions).Reply);
        Assert.Null(AssistantChannelProposalPolicy.Restore(raw, turn, config, out _, date));
    }

    private static ConversationAgentConfig Schedule(ConversationKnowledgeSpecialDate[] special)
    {
        var days = Enumerable.Repeat(new ConversationKnowledgeDay(ConversationBusinessDayState.Unknown, []), 7).ToArray();
        days[1] = new(ConversationBusinessDayState.Open, [new("09:00", "13:00", false)]);
        days[2] = new(ConversationBusinessDayState.Open, [new("14:00", "18:00", false)]);
        return Config with { Knowledge = Knowledge with { Hours = new(days, special) } };
    }

    private static string ModelReply(string reply) => JsonSerializer.Serialize(new
    {
        actions = new[] { new { kind = "AnswerFromKnowledge", reply } },
    });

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
