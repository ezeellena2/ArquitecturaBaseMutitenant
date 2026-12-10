using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

public sealed class FormRecordLogicPolicyTests
{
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
    public void A_catalog_formula_in_an_item_uses_the_numeric_field_in_the_sealed_option()
    {
        var block = Question(FormQuestionType.Rows) with { Rows = new FormRowsRange(1, 2) };
        var catalogFieldId = Guid.NewGuid();
        var product = Question(FormQuestionType.Choice) with { CatalogId = Guid.NewGuid(), RowsOf = block.FieldId };
        var subtotal = Question(FormQuestionType.Calculation) with
        {
            RowsOf = block.FieldId,
            Calculation = new([new(FormFormulaTokenKind.CatalogField, FieldId: product.FieldId, CatalogFieldId: catalogFieldId)], "USD", 2),
        };
        var chosen = FormSealedChoiceField.ToJson([new(catalogFieldId, "precio", "Precio", FormCatalogFieldType.DecimalNumber,
            JsonSerializer.SerializeToElement(2.205m))]);
        var item = new FormRecordPreparedValues([recordId => FormRecordValue.ForChoice(recordId, product.FieldId, FormQuestionType.Choice,
            0, Guid.NewGuid(), "Caño", product.CatalogId, choiceFieldsJson: chosen)], []);
        var plan = new FormRecordCapturePlan([block], [], [], block, [product, subtotal], [[]]);
        var sealedCapture = new FormRecordSealedCapture(plan, new FormRecordPreparedValues([], []), [item]);

        var materialized = FormRecordLogicPolicy.Materialize(Guid.NewGuid(), sealedCapture);
        var result = Assert.Single(materialized.Rows, row => row.Type == FormQuestionType.Calculation);
        Assert.Equal((2.20m, "USD"), (result.NumberValue!.Value, result.Currency));
        Assert.Equal(product.CatalogId, Assert.Single(materialized.Rows, row => row.Type == FormQuestionType.Choice).CatalogId);
    }

    private static FormDraftQuestion Question(FormQuestionType type) =>
        new(Guid.NewGuid(), type, type.ToString(), null, false, null, null, null, null, null, null, []);

    private static StructuredRecordCapture Capture(params StructuredCapturedValue[] values) =>
        new("local:formulario", Guid.NewGuid(), Guid.NewGuid(),
            new StructuredRecipient(StructuredRecipientKind.Contact, null, Guid.NewGuid()),
            new DateTime(2026, 12, 3, 17, 0, 0, DateTimeKind.Utc), values);
}
