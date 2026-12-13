using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed class WhatsAppFlowLogicReplyTests
{
    [Fact]
    public void Keeps_empty_visited_items_and_ignores_every_value_after_no()
    {
        var block = Block(0, 5);
        var item = Question(StructuredQuestionType.ShortText, "Producto") with { RowsOf = block.FieldId };
        var result = Verify(Version(block, item), new()
        {
            [Key(block, 0)] = "true",
            [Key(block, 1)] = "true",
            [Key(block, 2)] = "true",
            [Key(block, 3)] = "false",
            [Key(block, 4)] = "No es una decisión",
            [Key(item, 1)] = "Martillo",
            [Key(item, 3)] = "Pinza",
            [Key(item, 4)] = 99,
        });

        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.Verified, result.Outcome);
        Assert.Empty(result.Values!);
        Assert.NotNull(result.Rows);
        Assert.Equal(block.FieldId, result.Rows.BlockFieldId);
        Assert.Collection(result.Rows.Items,
            first => Assert.Equal("Martillo", Assert.Single(first).Text),
            second => Assert.Empty(second),
            third => Assert.Equal("Pinza", Assert.Single(third).Text));
    }

    [Fact]
    public void Optional_block_starts_with_no_items_and_ignores_fields_from_a_previous_visit()
    {
        var block = Block(0, 2);
        var item = Question(StructuredQuestionType.ShortText, "Requerida") with { Required = true, RowsOf = block.FieldId };

        var result = Verify(Version(block, item), new() { [Key(block, 0)] = "false", [Key(item, 1)] = 123 });

        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.Verified, result.Outcome);
        Assert.Empty(result.Rows!.Items);
    }

    [Fact]
    public void Rejects_missing_required_item_data_and_missing_and_excess_row_decisions()
    {
        var block = Block(1, 2);
        var required = Question(StructuredQuestionType.ShortText, "Requerida") with { Required = true, RowsOf = block.FieldId };
        var form = Version(block, required);
        var noSecond = Verify(form, new() { [Key(block, 1)] = "true", [Key(required, 1)] = "Primera" });
        var noDecision = Verify(form, new() { [Key(required, 1)] = "Primera" });
        var tooMany = Verify(form, new()
        {
            [Key(required, 1)] = "Primera",
            [Key(block, 1)] = "true",
            [Key(required, 2)] = "Segunda",
            [Key(required, 3)] = "Tercera",
        });

        Assert.All(new[] { noSecond, noDecision, tooMany }, rejected =>
        {
            Assert.Equal(WhatsAppFlowReplyVerifyOutcome.Rejected, rejected.Outcome);
            Assert.Equal(StructuredAnswerRules.RowsInvalidCode, rejected.ErrorCode);
        });
        Assert.Equal(required.FieldId, noSecond.ErrorFieldId);
        Assert.Equal(block.FieldId, noDecision.ErrorFieldId);
    }

    [Fact]
    public void An_unreadable_item_keeps_its_own_reason()
    {
        var block = Block(1, 1);
        var quantity = Question(StructuredQuestionType.Number, "Cantidad") with { RowsOf = block.FieldId };

        var result = Verify(Version(block, quantity), new() { [Key(quantity, 1)] = "1.500" });

        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.Rejected, result.Outcome);
        Assert.Equal((WhatsAppErrors.FlowNumberAmbiguousCode, quantity.FieldId), (result.ErrorCode, result.ErrorFieldId));
    }

    [Theory]
    [InlineData("")]
    [InlineData("_r")]
    [InlineData("_r01")]
    [InlineData("_r9999")]
    public void Rejects_malformed_row_keys_in_a_recognized_binding(string suffix)
    {
        var block = Block(0, 2);
        var item = Question(StructuredQuestionType.ShortText, "Producto") with { RowsOf = block.FieldId };
        var result = Verify(Version(block, item), new() { [Key(block, 0)] = "false", [Key(item) + suffix] = "No corresponde" });

        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.Rejected, result.Outcome);
        Assert.Equal(StructuredAnswerRules.InvalidResponseCode, result.ErrorCode);
    }

    [Fact]
    public void Resolves_the_same_catalog_offer_for_each_row_without_merging_their_values()
    {
        var catalog = Guid.CreateVersion7();
        var option = Guid.CreateVersion7();
        var block = Block(2, 2);
        var item = Question(StructuredQuestionType.Choice, "Producto") with { Required = true, CatalogId = catalog, RowsOf = block.FieldId };
        var offer = JsonSerializer.Serialize(new[]
        {
            new WhatsAppStoredFieldOffer(item.FieldId, [new("o1", catalog, option, "Martillo", null, null, null)]),
        }, JsonSerializerOptions.Web);
        var result = Verify(Version(block, item), new() { [Key(item, 1)] = "o1", [Key(item, 2)] = "o1" }, offer);

        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.Verified, result.Outcome);
        Assert.Collection(result.Rows!.Items,
            first => Assert.Equal(option, Assert.Single(Assert.Single(first).Choices!).ChoiceId),
            second => Assert.Equal(option, Assert.Single(Assert.Single(second).Choices!).ChoiceId));
    }

    [Fact]
    public void Defers_conditional_scalar_validation_to_the_owner_of_the_sealed_visibility_rules()
    {
        var shows = Question(StructuredQuestionType.YesNo, "¿Hay dato?");
        var number = Question(StructuredQuestionType.Number, "Cantidad") with
        {
            Required = true,
            VisibleIf = [new(shows.FieldId, "in", ["true"])],
        };
        var omitted = Verify(Version(shows, number), new() { [Key(shows)] = false });
        var malformed = Verify(Version(shows, number), new() { [Key(shows)] = false, [Key(number)] = new { value = "ignorable" } });

        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.Verified, omitted.Outcome);
        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.Verified, malformed.Outcome);
        Assert.Equal(number.FieldId, Assert.Single(omitted.InvalidFieldIds!));
        Assert.Equal(number.FieldId, Assert.Single(malformed.InvalidFieldIds!));
        Assert.Equal(false, Assert.Single(malformed.Values!).Bool);
    }

    [Fact]
    public void Never_produces_downloadable_references_for_a_hidden_photo()
    {
        var shows = Question(StructuredQuestionType.YesNo, "¿Hay foto?");
        var photo = Question(StructuredQuestionType.Photo, "Foto") with
        {
            Required = true,
            PhotoSource = StructuredPhotoSource.CameraOrGallery,
            MinFiles = 1,
            MaxFiles = 1,
            VisibleIf = [new(shows.FieldId, "in", ["true"])],
        };
        var form = Version(shows, photo);
        var hidden = Verify(form, new() { [Key(shows)] = false, [Key(photo)] = new[] { "Una referencia no válida" } });
        var visible = Verify(form, new() { [Key(shows)] = true, [Key(photo)] = new[] { "Una referencia no válida" } });

        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.Verified, hidden.Outcome);
        Assert.Empty(hidden.Files!);
        Assert.Equal(StructuredAnswerRules.FileRejectedCode, visible.ErrorCode);
    }

    [Fact]
    public void Allows_more_than_fifty_properties_and_uses_the_file_sized_budget_only_if_needed()
    {
        var block = Block(10, 10);
        var items = Enumerable.Range(1, 8).Select(i => Question(StructuredQuestionType.ShortText, $"Producto {i}") with
        {
            RowsOf = block.FieldId,
        }).ToArray();
        var answers = new Dictionary<string, object?>();
        for (var row = 1; row <= 10; row++)
            foreach (var item in items) answers[Key(item, row)] = "hola";
        var flow = WhatsAppFlowBuilder.Build(Version([block, .. items]));
        var json = JsonSerializer.Serialize(answers);
        var atBudget = json.PadRight(WhatsAppFlowLimits.MaxResponseBytesWithFiles);

        var result = WhatsAppFlowReplyVerifier.Verify(atBudget, flow.Profile, flow.FieldMapJson, "es-AR", null);
        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.Verified, result.Outcome);
        Assert.All(result.Rows!.Items, item => Assert.Equal(8, item.Count));
        Assert.Equal(WhatsAppErrors.FlowResponseTooLargeCode, WhatsAppFlowReplyVerifier.Verify(
            atBudget + " ", flow.Profile, flow.FieldMapJson, "es-AR", null).ErrorCode);

        var controller = Question(StructuredQuestionType.YesNo, "¿Hay dato?");
        var dependent = Question(StructuredQuestionType.ShortText, "Dato") with { VisibleIf = [new(controller.FieldId, "in", ["true"])] };
        var scalar = WhatsAppFlowBuilder.Build(Version(controller, dependent));
        Assert.Equal(WhatsAppErrors.FlowResponseTooLargeCode, WhatsAppFlowReplyVerifier.Verify(
            "{}".PadRight(WhatsAppFlowLimits.MaxResponseBytes + 1), scalar.Profile, scalar.FieldMapJson, "es-AR", null).ErrorCode);
    }

    private static StructuredFormQuestion Block(int min, int max) =>
        Question(StructuredQuestionType.Rows, "Productos") with { Rows = new(min, max) };

    private static StructuredFormQuestion Question(StructuredQuestionType type, string label) =>
        new(Guid.CreateVersion7(), type, label, null, false, null, null, null, null, null, null, []);

    private static StructuredFormVersion Version(params StructuredFormQuestion[] questions) =>
        new(Guid.CreateVersion7(), Guid.CreateVersion7(), 1, "PED", "Pedido", StructuredFormAudience.Both, "Enviar", questions, [], "hash");

    private static string Key(StructuredFormQuestion question, int? row = null) =>
        WhatsAppFlowBuilder.FieldKey(question.FieldId) + (row is int index ? "_r" + index.ToString(CultureInfo.InvariantCulture) : string.Empty);

    private static WhatsAppFlowReplyVerification Verify(StructuredFormVersion form, Dictionary<string, object?> answers, string? offer = null)
    {
        var flow = WhatsAppFlowBuilder.Build(form);
        return WhatsAppFlowReplyVerifier.Verify(JsonSerializer.Serialize(answers), flow.Profile, flow.FieldMapJson, "es-AR", offer);
    }
}
