using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

/// <summary>
/// E14 (B9, §6.7, §10, §14, T9, O30 y decisión 207): verificación de <c>interactive.nfm_reply</c> por tipo de pregunta, lectura numérica
/// regional en español e inglés, rechazo de ambiguos con la pregunta nombrada, presupuesto de 16 KiB, oferta de catálogo y perfiles
/// desconocidos para convivencia entre versiones (ADR 0060).
/// </summary>
public sealed class WhatsAppFlowReplyVerifierTests
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);
    private static readonly Guid DefinitionId = Guid.Parse("01930000-0000-7000-8000-000000000101");
    private static readonly Guid VersionId = Guid.Parse("01930000-0000-7000-8000-000000000102");
    private static readonly Guid NumberFieldId = Guid.Parse("01930000-0000-7000-8000-000000000201");

    [Theory]
    [InlineData("es-AR", "1,5", 1.5)]
    [InlineData("es-AR", "1.5", 1.5)]
    [InlineData("es-AR", "1500", 1500)]
    [InlineData("es", "1,500", 1.5)]
    [InlineData("en-US", "1.500", 1.5)]
    [InlineData("en-US", "1,5", 1.5)]
    [InlineData("en-US", "1.5", 1.5)]
    [InlineData("en", "1500", 1500)]
    public void Number_parsing_reads_unambiguous_values_according_to_session_culture(string culture, string input, double expected)
    {
        var built = BuildSingleQuestionFlow(new StructuredFormQuestion(
            NumberFieldId, StructuredQuestionType.Number, "Cantidad aplicada", null, true, null, 2, null, null, null, null, []));
        var responseJson = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["flow_token"] = "tok-123",
            [WhatsAppFlowBuilder.FieldKey(NumberFieldId)] = input,
        });

        var result = WhatsAppFlowReplyVerifier.Verify(responseJson, built.Profile, built.FieldMapJson, culture, offerJson: null);

        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.Verified, result.Outcome);
        var captured = Assert.Single(result.Values!);
        Assert.Equal(NumberFieldId, captured.FieldId);
        Assert.Equal((decimal)expected, captured.Number);
    }

    [Theory]
    [InlineData("es-AR", "1.500", 2)]
    [InlineData("es", "1.500", 1)]
    [InlineData("es-AR", "125.500", 0)]
    [InlineData("en-US", "1,500", 2)]
    [InlineData("en", "1,500", 0)]
    public void Number_parsing_rejects_thousands_ambiguous_values_and_names_the_question(string culture, string input, int decimals)
    {
        var built = BuildSingleQuestionFlow(new StructuredFormQuestion(
            NumberFieldId, StructuredQuestionType.Number, "Hectáreas tratadas", null, true, null, decimals, null, null, null, null, []));
        var responseJson = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["flow_token"] = "tok-amb",
            [WhatsAppFlowBuilder.FieldKey(NumberFieldId)] = input,
        });

        var result = WhatsAppFlowReplyVerifier.Verify(responseJson, built.Profile, built.FieldMapJson, culture, offerJson: null);

        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.Rejected, result.Outcome);
        Assert.Equal(WhatsAppErrors.FlowNumberAmbiguousCode, result.ErrorCode);
        Assert.Equal("Hectáreas tratadas", result.ErrorFieldLabel);
    }

    [Theory]
    [InlineData("es-AR", "1,25", 1)]
    [InlineData("es-AR", "1,5", 0)]
    [InlineData("en-US", "1234567890123456", 2)]
    [InlineData("es-AR", "1.234.567", 0)]
    [InlineData("en-US", "1e3", 2)]
    public void Number_parsing_rejects_excess_decimals_or_invalid_formats(string culture, string input, int decimals)
    {
        var built = BuildSingleQuestionFlow(new StructuredFormQuestion(
            NumberFieldId, StructuredQuestionType.Number, "Superficie", null, true, null, decimals, null, null, null, null, []));
        var responseJson = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["flow_token"] = "tok-inv",
            [WhatsAppFlowBuilder.FieldKey(NumberFieldId)] = input,
        });

        var result = WhatsAppFlowReplyVerifier.Verify(responseJson, built.Profile, built.FieldMapJson, culture, offerJson: null);

        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.Rejected, result.Outcome);
        Assert.Equal(FormRecordErrors.InvalidResponseCode, result.ErrorCode);
    }

    [Fact]
    public void Verifier_decodes_all_question_types_preserves_multichoice_order_and_omits_optional_empty_fields()
    {
        var shortId = Guid.Parse("01930000-0000-7000-8000-000000000301");
        var longId = Guid.Parse("01930000-0000-7000-8000-000000000302");
        var dateId = Guid.Parse("01930000-0000-7000-8000-000000000303");
        var yesNoId = Guid.Parse("01930000-0000-7000-8000-000000000304");
        var ownChoiceId = Guid.Parse("01930000-0000-7000-8000-000000000305");
        var catMultiId = Guid.Parse("01930000-0000-7000-8000-000000000306");

        var optA = Guid.Parse("01930000-0000-7000-8000-000000000401");
        var optB = Guid.Parse("01930000-0000-7000-8000-000000000402");
        var catalogId = Guid.Parse("01930000-0000-7000-8000-000000000501");
        var item1 = Guid.Parse("01930000-0000-7000-8000-000000000601");
        var item2 = Guid.Parse("01930000-0000-7000-8000-000000000602");

        var version = new StructuredFormVersion(
            DefinitionId,
            VersionId,
            1,
            "VIS",
            "Visita técnica",
            StructuredFormAudience.Both,
            "Enviar",
            [
                new StructuredFormQuestion(shortId, StructuredQuestionType.ShortText, "Cliente", null, true, 40, null, null, null, null, null, []),
                new StructuredFormQuestion(longId, StructuredQuestionType.LongText, "Notas", null, false, 200, null, null, null, null, null, []),
                new StructuredFormQuestion(dateId, StructuredQuestionType.Date, "Fecha", null, true, null, null, null, null, null, null, []),
                new StructuredFormQuestion(yesNoId, StructuredQuestionType.YesNo, "Conformidad", null, true, null, null, null, null, null, null, []),
                new StructuredFormQuestion(ownChoiceId, StructuredQuestionType.Choice, "Prioridad", null, true, null, null, null, null, null, null,
                    [new StructuredQuestionChoice(optA, "Alta"), new StructuredQuestionChoice(optB, "Media")]),
                new StructuredFormQuestion(catMultiId, StructuredQuestionType.MultiChoice, "Insumos", null, true, null, null, 1, 3, catalogId, null, []),
            ],
            [],
            new string('a', 64));

        var built = WhatsAppFlowBuilder.Build(version);
        var offerJson = JsonSerializer.Serialize(
            new[]
            {
                new WhatsAppStoredFieldOffer(catMultiId,
                [
                    new WhatsAppStoredOfferedOption("o1", catalogId, item1, "Herbicida A", " Bidón 20L ", "HER-1", "20"),
                    new WhatsAppStoredOfferedOption("o2", catalogId, item2, "Coadyuvante B", null, "COA-2", null),
                ]),
            },
            WebJson);

        var responseJson = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["flow_token"] = "tok-full",
            [WhatsAppFlowBuilder.FieldKey(shortId)] = "  Estancia Sur  ",
            [WhatsAppFlowBuilder.FieldKey(longId)] = "",
            [WhatsAppFlowBuilder.FieldKey(dateId)] = "2026-12-03",
            [WhatsAppFlowBuilder.FieldKey(yesNoId)] = "false",
            [WhatsAppFlowBuilder.FieldKey(ownChoiceId)] = optB.ToString("D"),
            [WhatsAppFlowBuilder.FieldKey(catMultiId)] = new[] { "o2", "o1" },
        });

        var result = WhatsAppFlowReplyVerifier.Verify(responseJson, built.Profile, built.FieldMapJson, "es-AR", offerJson);

        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.Verified, result.Outcome);
        Assert.Equal(5, result.Values!.Count);
        Assert.DoesNotContain(result.Values, v => v.FieldId == longId);
        Assert.Equal("Estancia Sur", result.Values.Single(v => v.FieldId == shortId).Text);
        Assert.Equal(new DateOnly(2026, 12, 3), result.Values.Single(v => v.FieldId == dateId).Date);
        Assert.Equal(false, result.Values.Single(v => v.FieldId == yesNoId).Bool);

        var ownChosen = Assert.Single(result.Values.Single(v => v.FieldId == ownChoiceId).Choices!);
        Assert.Equal(optB, ownChosen.ChoiceId);
        Assert.Equal("Media", ownChosen.Label);

        var multiChosen = result.Values.Single(v => v.FieldId == catMultiId).Choices!;
        Assert.Equal([item2, item1], multiChosen.Select(c => c.ChoiceId));
        Assert.Equal(["Coadyuvante B", "Herbicida A"], multiChosen.Select(c => c.Label));
        Assert.Equal("HER-1", multiChosen[1].Code);
        Assert.Equal("20", multiChosen[1].Value);
    }

    [Fact]
    public void Verifier_rejects_unoffered_catalog_option_duplicate_multichoice_nul_text_and_oversize_payloads()
    {
        var catalogId = Guid.Parse("01930000-0000-7000-8000-000000000501");
        var fieldId = Guid.Parse("01930000-0000-7000-8000-000000000701");
        var item1 = Guid.Parse("01930000-0000-7000-8000-000000000702");

        var builtCatalog = BuildSingleQuestionFlow(new StructuredFormQuestion(
            fieldId, StructuredQuestionType.MultiChoice, "Equipos", null, true, null, null, 1, 3, catalogId, null, []));
        var offerJson = JsonSerializer.Serialize(
            new[] { new WhatsAppStoredFieldOffer(fieldId, [new WhatsAppStoredOfferedOption("o1", catalogId, item1, "Tractor")]) },
            WebJson);

        // 1) localId fuera de la oferta -> WhatsApp.Flow.OptionNotOffered
        var unoffered = WhatsAppFlowReplyVerifier.Verify(
            JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["flow_token"] = "tok-1",
                [WhatsAppFlowBuilder.FieldKey(fieldId)] = new[] { "o99" },
            }),
            builtCatalog.Profile, builtCatalog.FieldMapJson, "es-AR", offerJson);
        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.Rejected, unoffered.Outcome);
        Assert.Equal(WhatsAppErrors.FlowOptionNotOfferedCode, unoffered.ErrorCode);
        Assert.Equal("Equipos", unoffered.ErrorFieldLabel);

        // 2) IDs repetidos en MultiChoice -> InvalidResponse
        var repeated = WhatsAppFlowReplyVerifier.Verify(
            JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["flow_token"] = "tok-2",
                [WhatsAppFlowBuilder.FieldKey(fieldId)] = new[] { "o1", "o1" },
            }),
            builtCatalog.Profile, builtCatalog.FieldMapJson, "es-AR", offerJson);
        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.Rejected, repeated.Outcome);
        Assert.Equal(FormRecordErrors.InvalidResponseCode, repeated.ErrorCode);

        // 3) Texto con carácter NUL -> InvalidResponse
        var textBuilt = BuildSingleQuestionFlow(new StructuredFormQuestion(
            fieldId, StructuredQuestionType.ShortText, "Detalle", null, true, 80, null, null, null, null, null, []));
        var withNul = WhatsAppFlowReplyVerifier.Verify(
            JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["flow_token"] = "tok-3",
                [WhatsAppFlowBuilder.FieldKey(fieldId)] = "Hola\0Mundo",
            }),
            textBuilt.Profile, textBuilt.FieldMapJson, "es-AR", offerJson: null);
        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.Rejected, withNul.Outcome);
        Assert.Equal(FormRecordErrors.InvalidResponseCode, withNul.ErrorCode);

        // 4) Más de 16 KiB -> WhatsApp.Flow.ResponseTooLarge, extrayendo igualmente el flow_token.
        var hugeJson = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["flow_token"] = "tok-oversize-16k",
            [WhatsAppFlowBuilder.FieldKey(fieldId)] = new string('x', 17_000),
        });
        Assert.True(WhatsAppFlowReplyVerifier.TryExtractFlowToken(hugeJson, out var extractedToken, out var isOversize));
        Assert.Equal("tok-oversize-16k", extractedToken);
        Assert.True(isOversize);

        var oversizeResult = WhatsAppFlowReplyVerifier.Verify(hugeJson, textBuilt.Profile, textBuilt.FieldMapJson, "es-AR", offerJson: null);
        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.Rejected, oversizeResult.Outcome);
        Assert.Equal(WhatsAppErrors.FlowResponseTooLargeCode, oversizeResult.ErrorCode);
    }

    [Fact]
    public void Verifier_marks_unknown_profile_or_unrecognized_field_map_for_another_instance_instead_of_rejecting()
    {
        var built = BuildSingleQuestionFlow(new StructuredFormQuestion(
            NumberFieldId, StructuredQuestionType.ShortText, "Observación", null, false, 80, null, null, null, null, null, []));
        var responseJson = JsonSerializer.Serialize(new Dictionary<string, object?> { ["flow_token"] = "tok-future" });

        var unknownProfile = WhatsAppFlowReplyVerifier.Verify(responseJson, "flow-static-9.0-r1", built.FieldMapJson, "es-AR", offerJson: null);
        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.UnknownProfile, unknownProfile.Outcome);

        var unknownMap = WhatsAppFlowReplyVerifier.Verify(responseJson, built.Profile, "{\"Profile\":\"flow-static-9.0-r1\",\"Fields\":[]}", "es-AR", offerJson: null);
        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.UnknownProfile, unknownMap.Outcome);

        var corruptedMap = WhatsAppFlowReplyVerifier.Verify(responseJson, built.Profile, "{\"Profile\":\"flow-static-7.3-r9\",\"Fields\":[{\"Type\":\"FutureType\"}]}", "es-AR", offerJson: null);
        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.UnknownProfile, corruptedMap.Outcome);
    }

    [Theory]
    [InlineData(StructuredQuestionType.ShortText, "max-chars")]
    [InlineData(StructuredQuestionType.LongText, "max-length")]
    public void A_text_without_its_own_limit_lets_write_in_the_flow_exactly_what_the_capture_accepts(StructuredQuestionType type,
        string flowProperty)
    {
        var fieldId = Guid.Parse("01930000-0000-7000-8000-000000000801");
        var limit = type == StructuredQuestionType.ShortText
            ? StructuredAnswerRules.DefaultShortTextChars
            : StructuredAnswerRules.DefaultLongTextChars;
        var built = BuildSingleQuestionFlow(new StructuredFormQuestion(
            fieldId, type, "Detalle", null, true, null, null, null, null, null, null, []));
        string Reply(int length) => JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["flow_token"] = "tok-limit",
            [WhatsAppFlowBuilder.FieldKey(fieldId)] = new string('a', length),
        });

        // El Flow deja escribir el mismo largo por defecto que acepta el guardado de Formularios, y rechaza con su mismo código.
        Assert.Contains($"\"{flowProperty}\":{limit}", built.FlowJson, StringComparison.Ordinal);
        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.Verified,
            WhatsAppFlowReplyVerifier.Verify(Reply(limit), built.Profile, built.FieldMapJson, "es-AR", offerJson: null).Outcome);
        var tooLong = WhatsAppFlowReplyVerifier.Verify(Reply(limit + 1), built.Profile, built.FieldMapJson, "es-AR", offerJson: null);
        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.Rejected, tooLong.Outcome);
        Assert.Equal(FormRecordErrors.InvalidResponseCode, tooLong.ErrorCode);
        Assert.Equal(FormRecordErrors.InvalidResponseCode, StructuredAnswerRules.InvalidResponseCode);
    }

    private static WhatsAppBuiltFlow BuildSingleQuestionFlow(StructuredFormQuestion question) =>
        WhatsAppFlowBuilder.Build(new StructuredFormVersion(
            DefinitionId,
            VersionId,
            1,
            "VIS",
            "Control",
            StructuredFormAudience.Both,
            "Enviar",
            [question],
            [],
            new string('b', 64)));
}
