using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Forms;

public sealed class FormRecordRowValueTests
{
    [Fact]
    public void A_block_stores_its_count_even_when_every_item_is_empty()
    {
        var count = FormRecordValue.ForRows(Guid.NewGuid(), Guid.NewGuid(), 3);
        Assert.Equal(FormQuestionType.Rows, count.Type);
        Assert.Equal(3m, count.NumberValue);
        Assert.Equal(0, count.Position);
        Assert.Null(count.Currency);

        Assert.Throws<ArgumentOutOfRangeException>(() => FormRecordValue.ForRows(count.RecordId, count.FieldId, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => FormRecordValue.ForRows(count.RecordId, count.FieldId, FormDraftLogic.MaxRows + 1));
    }

    [Fact]
    public void Calculations_and_catalog_options_are_copied_with_their_sealed_values()
    {
        var recordId = Guid.NewGuid();
        var fieldId = Guid.NewGuid();
        var blockId = Guid.NewGuid();
        var calculation = FormRecordValue.ForCalculation(recordId, fieldId, 3.25m, CurrencyCode.Create("USD").Value);

        var total = FormRecordRowValue.From(blockId, 1, calculation);
        Assert.Equal((recordId, blockId, (short)1, fieldId), (total.RecordId, total.BlockFieldId, total.RowPosition, total.FieldId));
        Assert.Equal((FormQuestionType.Calculation, 3.25m, "USD"), (total.Type, total.NumberValue!.Value, total.Currency));

        var choiceId = Guid.NewGuid();
        var catalogId = Guid.NewGuid();
        var choice = FormRecordValue.ForChoice(recordId, fieldId, FormQuestionType.Choice, 0, choiceId, "Tubo", catalogId,
            "A", "Chico", "10", "{}");
        var selected = FormRecordRowValue.From(blockId, 2, choice);
        Assert.Equal(choiceId, selected.ChoiceId);
        Assert.Equal(catalogId, selected.CatalogId);
        Assert.Equal(("Tubo", "A", "Chico", "10", "{}"),
            (selected.ChoiceLabel, selected.ChoiceCode, selected.ChoiceDetail, selected.ChoiceValue, selected.ChoiceFields));

        Assert.Throws<ArgumentOutOfRangeException>(() => FormRecordRowValue.From(blockId, FormDraftLogic.MaxRows, choice));
        Assert.Throws<ArgumentException>(() => FormRecordRowValue.From(blockId, 0, FormRecordValue.ForRows(recordId, fieldId, 1)));
    }
}
