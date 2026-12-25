using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

public sealed class FormRecordLogicPolicyTests
{
    [Fact]
    public void Location_is_sealed_as_three_numbers_rounded_away_from_zero()
    {
        var question = Question(FormQuestionType.Location) with { Required = true };
        var capture = Capture();
        var answers = $$$"""[{"fieldId":"{{{question.FieldId:D}}}","value":{"latitude":-34.6037225,"longitude":-58.3815925,"accuracyMeters":3.5678915}}]""";
        var parsed = FormEntryAnswerPolicy.Parse(answers, capture.DefinitionId, capture.VersionId, capture.Respondent, [question]).Value;

        var plan = FormRecordLogicPolicy.Prepare([question], parsed, FormRecord.WebChannel).Value;
        var sealedCapture = FormRecordLogicPolicy.Seal(plan, FormRecordCatalogContext.Empty, FormRecord.WebChannel).Value;
        var values = FormRecordLogicPolicy.Materialize(Guid.NewGuid(), sealedCapture, new HashSet<(Guid, Guid)>()).Values;

        Assert.Equal([(0, -34.603723m), (1, -58.381593m), (2, 3.567892m)],
            values.Select(value => ((int)value.Position, value.NumberValue!.Value)));
    }

    [Fact]
    public void A_location_and_a_calculation_are_sealed_together()
    {
        var location = Question(FormQuestionType.Location);
        var hours = Question(FormQuestionType.Number);
        var total = Question(FormQuestionType.Calculation) with
        {
            Calculation = new([new(FormFormulaTokenKind.Question, FieldId: hours.FieldId),
                new(FormFormulaTokenKind.Operator, Operator: FormFormulaOperator.Multiply),
                new(FormFormulaTokenKind.Number, Number: 2)], null, 0),
        };
        FormDraftQuestion[] questions = [location, hours, total];
        var capture = Capture();
        var answers = $$$"""[{"fieldId":"{{{location.FieldId:D}}}","value":{"latitude":-34.6,"longitude":-58.38,"accuracyMeters":12}},{"fieldId":"{{{hours.FieldId:D}}}","value":"3"}]""";
        var parsed = FormEntryAnswerPolicy.Parse(answers, capture.DefinitionId, capture.VersionId, capture.Respondent, questions).Value;

        var plan = FormRecordLogicPolicy.Prepare(questions, parsed, FormRecord.WebChannel).Value;
        var sealedCapture = FormRecordLogicPolicy.Seal(plan, FormRecordCatalogContext.Empty, FormRecord.WebChannel).Value;
        var values = FormRecordLogicPolicy.Materialize(Guid.NewGuid(), sealedCapture, new HashSet<(Guid, Guid)>()).Values;

        Assert.Equal(3, values.Count(value => value.FieldId == location.FieldId));
        Assert.Equal(6m, Assert.Single(values, value => value.FieldId == total.FieldId).NumberValue);
    }

    [Theory]
    [InlineData("{\"latitude\":91,\"longitude\":-58}")]
    [InlineData("{\"latitude\":-34,\"longitude\":181}")]
    [InlineData("{\"latitude\":-34,\"longitude\":-58,\"accuracyMeters\":100000.1}")]
    [InlineData("{\"latitude\":-34,\"longitude\":-58,\"address\":\"sobrante\"}")]
    [InlineData("{\"latitude\":-34,\"latitude\":-35,\"longitude\":-58}")]
    [InlineData("{\"latitude\":\"-34\",\"longitude\":-58}")]
    public void Invalid_location_is_rejected_at_its_question(string value)
    {
        var question = Question(FormQuestionType.Location);
        var capture = Capture();
        var answers = $$$"""[{"fieldId":"{{{question.FieldId:D}}}","value":{{{value}}}}]""";
        var parsed = FormEntryAnswerPolicy.Parse(answers, capture.DefinitionId, capture.VersionId, capture.Respondent, [question]).Value;
        var result = FormRecordLogicPolicy.Prepare([question], parsed, FormRecord.WebChannel);

        Assert.Equal(FormRecordErrors.LocationInvalidCode, result.Error.Code);
    }

    [Theory]
    [InlineData("2.5", 0, FormRecordErrors.NumberDecimalsCode)]
    [InlineData("2.555", 2, FormRecordErrors.NumberDecimalsCode)]
    [InlineData("1234567890123456", 0, FormRecordErrors.NumberInvalidCode)]
    [InlineData("12345678901234567890", 0, FormRecordErrors.NumberInvalidCode)]
    [InlineData("dos", 0, FormRecordErrors.NumberInvalidCode)]
    public void A_number_that_does_not_fit_says_why_at_its_question_and_in_an_item(string value, int decimals, string expected)
    {
        var question = Question(FormQuestionType.Number) with { Decimals = decimals };
        var block = Question(FormQuestionType.Rows) with { Rows = new FormRowsRange(1, 2) };
        var child = question with { FieldId = Guid.NewGuid(), RowsOf = block.FieldId };

        var single = Submit([question], $$"""[{"fieldId":"{{question.FieldId:D}}","value":"{{value}}"}]""");
        var item = Submit([block, child], $$"""[{"fieldId":"{{block.FieldId:D}}","rows":[[{"fieldId":"{{child.FieldId:D}}","value":"{{value}}"}]]}]""");

        Assert.Equal([$"questions.{question.FieldId:D}:{expected}"], Fields(single));
        Assert.Equal([$"questions.{block.FieldId:D}.0.{child.FieldId:D}:{expected}"], Fields(item));

        static Error Submit(FormDraftQuestion[] questions, string answers)
        {
            var capture = Capture();
            var parsed = FormEntryAnswerPolicy.Parse(answers, capture.DefinitionId, capture.VersionId, capture.Respondent, questions);
            if (parsed.IsFailure) return parsed.Error;
            var plan = FormRecordLogicPolicy.Prepare(questions, parsed.Value, FormRecord.WebChannel);
            return plan.IsFailure ? plan.Error
                : FormRecordLogicPolicy.Seal(plan.Value, FormRecordCatalogContext.Empty, FormRecord.WebChannel).Error;
        }

        static string[] Fields(Error error)
        {
            var validation = Assert.IsType<ValidationError>(error);
            Assert.Equal(FormEntryErrors.AnswersInvalid.Code, validation.Code);
            return [.. validation.Errors.Select(entry => $"{entry.Key}:{Assert.Single(entry.Value)}")];
        }
    }

    [Fact]
    public void A_number_that_does_not_fit_keeps_the_code_of_the_channel_that_has_no_field()
    {
        var question = Question(FormQuestionType.Number);
        var plan = FormRecordLogicPolicy.Prepare([question], Capture(new StructuredCapturedValue(question.FieldId, Number: 2.5m))).Value;

        Assert.Equal(FormRecordErrors.InvalidResponseCode, FormRecordLogicPolicy.Seal(plan, FormRecordCatalogContext.Empty).Error.Code);
    }

    [Fact]
    public void A_list_whose_source_is_hidden_is_also_hidden_and_its_value_is_discarded()
    {
        var gate = Question(FormQuestionType.YesNo);
        var source = Question(FormQuestionType.Choice) with
        {
            VisibleIf = [new(gate.FieldId, FormConditionOperators.In, ["true"])],
        };
        var dependent = Question(FormQuestionType.Choice) with
        {
            Required = true,
            RecipientFilters = [FormRecipientFilter.Answer(Guid.NewGuid(), source.FieldId)],
        };
        var capture = Capture(new(gate.FieldId, Bool: false), new(source.FieldId, Choices: [new(Guid.NewGuid(), "Zona")]),
            new(dependent.FieldId, Choices: [new(Guid.NewGuid(), "Proveedor")]));

        var plan = FormRecordLogicPolicy.Prepare([gate, source, dependent], capture, FormRecord.WebChannel).Value;

        Assert.Equal([source.FieldId, dependent.FieldId], plan.HiddenFields);
        Assert.Single(plan.Values);
        Assert.True(FormRecordLogicPolicy.Seal(plan, FormRecordCatalogContext.Empty).IsSuccess);
    }

    [Fact]
    public void A_hidden_malformed_value_does_not_satisfy_later_conditions_but_does_count_as_unanswered()
    {
        var first = Question(FormQuestionType.YesNo);
        var hidden = Question(FormQuestionType.ShortText) with
        {
            Required = true,
            VisibleIf = [new(first.FieldId, FormConditionOperators.In, ["true"])],
        };
        var cascaded = Question(FormQuestionType.Number) with
        {
            VisibleIf = [new(hidden.FieldId, FormConditionOperators.Answered, [])],
        };
        var shown = Question(FormQuestionType.ShortText) with
        {
            VisibleIf = [new(hidden.FieldId, FormConditionOperators.Unanswered, [])],
        };

        var received = Capture(new(first.FieldId, Bool: false), new(hidden.FieldId, Text: "dato oculto"),
            new(cascaded.FieldId, Number: 10), new(shown.FieldId, Text: "visible")) with
        {
            InvalidFieldIds = new HashSet<Guid> { hidden.FieldId },
        };
        var plan = FormRecordLogicPolicy.Prepare([first, hidden, cascaded, shown], received).Value;

        Assert.Equal([first.FieldId, shown.FieldId], plan.Questions.Select(question => question.FieldId));
        Assert.Equal([hidden.FieldId, cascaded.FieldId], plan.HiddenFields);
        Assert.False(plan.Values.ContainsKey(hidden.FieldId));
        Assert.False(plan.Values.ContainsKey(cascaded.FieldId));
        Assert.Equal("visible", plan.Values[shown.FieldId].Text);

        Assert.Equal(FormRecordErrors.InvalidResponse.Code, FormRecordLogicPolicy.Prepare([first, hidden],
            received with { Values = [new(first.FieldId, Bool: true)] }).Error.Code);
    }

    [Fact]
    public void An_unvisited_optional_block_has_no_items_and_an_empty_visited_item_keeps_its_position()
    {
        var block = Question(FormQuestionType.Rows) with { Rows = new FormRowsRange(0, 2) };
        var child = Question(FormQuestionType.Number) with { RowsOf = block.FieldId };

        var unvisited = FormRecordLogicPolicy.Prepare([block, child], Capture()).Value;
        Assert.Empty(unvisited.Rows);

        var received = Capture() with
        {
            Rows = new(block.FieldId, [[], [new StructuredCapturedValue(child.FieldId, Number: 2)]]),
        };
        var visited = FormRecordLogicPolicy.Prepare([block, child], received).Value;
        Assert.Equal(2, visited.Rows.Count);
        Assert.Empty(visited.Rows[0]);
        Assert.Equal(2m, visited.Rows[1][child.FieldId].Number);

        var unknown = received with { Rows = new(block.FieldId, [[new StructuredCapturedValue(Guid.NewGuid(), Number: 5)]]) };
        Assert.Equal(FormRecordErrors.RowsInvalidCode, FormRecordLogicPolicy.Prepare([block, child], unknown).Error.Code);
        Assert.Equal(FormRecordErrors.RowsInvalidCode,
            FormRecordLogicPolicy.Prepare([block with { Rows = new(1, 2) }, child], Capture()).Error.Code);

        var required = FormRecordLogicPolicy.Prepare([block, child with { Required = true }], received).Value;
        Assert.Equal(FormRecordErrors.RowsInvalidCode, FormRecordLogicPolicy.Seal(required, FormRecordCatalogContext.Empty).Error.Code);
    }

    [Fact]
    public void Web_accepts_items_above_the_Flow_ceiling_up_to_the_forms_maximum()
    {
        var block = Question(FormQuestionType.Rows) with { Rows = new FormRowsRange(1, 20) };
        var child = Question(FormQuestionType.Number) with { RowsOf = block.FieldId };
        var items = Enumerable.Repeat<IReadOnlyList<StructuredCapturedValue>>([], 20).ToArray();
        var capture = Capture() with { Rows = new(block.FieldId, items) };

        Assert.Equal(20, FormRecordLogicPolicy.Prepare([block, child], capture, FormRecord.WebChannel).Value.Rows.Count);
        Assert.Equal(FormRecordErrors.RowsInvalidCode,
            FormRecordLogicPolicy.Prepare([block, child], capture, FormRecord.WhatsAppChannel).Error.Code);
        var excessive = FormRecordLogicPolicy.Prepare([block, child], capture with { Rows = new(block.FieldId, [.. items, []]) },
            FormRecord.WebChannel);
        var validation = Assert.IsType<ValidationError>(excessive.Error);
        Assert.Equal(FormEntryErrors.AnswersInvalid.Code, validation.Code);
        Assert.Equal(FormRecordErrors.RowsInvalidCode, Assert.Single(validation.Errors[$"questions.{block.FieldId:D}"]));
    }

    [Theory]
    [InlineData(FormCatalogFieldType.DecimalNumber, "2.205", 220)]
    [InlineData(FormCatalogFieldType.DecimalNumber, "\"2.205\"", 220)]
    [InlineData(FormCatalogFieldType.WholeNumber, "3", 300)]
    [InlineData(FormCatalogFieldType.WholeNumber, "\"3\"", 300)]
    [InlineData(FormCatalogFieldType.WholeNumber, "\"3.5\"", null)]
    [InlineData(FormCatalogFieldType.DecimalNumber, "\"2,205\"", null)]
    [InlineData(FormCatalogFieldType.DecimalNumber, "true", null)]
    [InlineData(FormCatalogFieldType.Text, "\"3\"", null)]
    public void A_catalog_formula_uses_the_sealed_numeric_field_and_totals_the_rounded_items(
        FormCatalogFieldType fieldType, string sealedJson, int? expectedCents)
    {
        var block = Question(FormQuestionType.Rows) with { Rows = new FormRowsRange(1, 2) };
        var catalogFieldId = Guid.NewGuid();
        var product = Question(FormQuestionType.Choice) with { CatalogId = Guid.NewGuid(), RowsOf = block.FieldId };
        var subtotal = Question(FormQuestionType.Calculation) with
        {
            RowsOf = block.FieldId,
            Calculation = new([new(FormFormulaTokenKind.CatalogField, FieldId: product.FieldId, CatalogFieldId: catalogFieldId)], "USD", 2),
        };
        var total = Question(FormQuestionType.Calculation) with
        {
            Calculation = new([new(FormFormulaTokenKind.RowSum, FieldId: subtotal.FieldId)], "USD", 2),
        };
        using var sealedValue = JsonDocument.Parse(sealedJson);
        var chosen = FormSealedChoiceField.ToJson([new(catalogFieldId, "precio", "Precio", fieldType, sealedValue.RootElement)]);
        var item = new FormRecordPreparedValues([recordId => FormRecordValue.ForChoice(recordId, product.FieldId, FormQuestionType.Choice,
            0, Guid.NewGuid(), "Caño", product.CatalogId, choiceFieldsJson: chosen)], []);
        var plan = new FormRecordCapturePlan([block, total], [], [], block, [product, subtotal], [[], []]);
        var sealedCapture = new FormRecordSealedCapture(plan, new FormRecordPreparedValues([], []), [item, item]);

        var materialized = FormRecordLogicPolicy.Materialize(Guid.NewGuid(), sealedCapture, new HashSet<(Guid, Guid)>());
        var subtotals = materialized.Rows.Where(row => row.FieldId == subtotal.FieldId).ToArray();
        var choices = materialized.Rows.Where(row => row.FieldId == product.FieldId).ToArray();
        Assert.Equal(2, choices.Length);
        Assert.All(choices, row => Assert.Equal(product.CatalogId, row.CatalogId));
        if (expectedCents is { } cents)
        {
            var amount = cents / 100m;
            Assert.Equal(2, subtotals.Length);
            Assert.All(subtotals, row => Assert.Equal((amount, "USD"), (row.NumberValue!.Value, row.Currency)));
            var sum = Assert.Single(materialized.Values, row => row.FieldId == total.FieldId);
            Assert.Equal((amount * 2, "USD"), (sum.NumberValue!.Value, sum.Currency));
        }
        else
        {
            Assert.Empty(subtotals);
            Assert.DoesNotContain(materialized.Values, row => row.FieldId == total.FieldId);
        }
    }

    private static FormDraftQuestion Question(FormQuestionType type) =>
        new(Guid.NewGuid(), type, type.ToString(), null, false, null, null, null, null, null, null, []);

    private static StructuredRecordCapture Capture(params StructuredCapturedValue[] values) =>
        new("local:formulario", Guid.NewGuid(), Guid.NewGuid(),
            new StructuredRecipient(StructuredRecipientKind.Contact, null, Guid.NewGuid()),
            new DateTime(2026, 12, 3, 17, 0, 0, DateTimeKind.Utc), values);
}
