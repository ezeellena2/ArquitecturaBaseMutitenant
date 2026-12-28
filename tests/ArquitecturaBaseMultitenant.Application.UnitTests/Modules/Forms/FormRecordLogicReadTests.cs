using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

public sealed class FormRecordLogicReadTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public void Published_columns_keep_retired_block_questions_inside_their_block_and_expose_a_numeric_calculation()
    {
        var blockId = Guid.NewGuid();
        var currentField = Guid.NewGuid();
        var retiredField = Guid.NewGuid();
        var calculationId = Guid.NewGuid();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var block = Question(blockId, FormQuestionType.Rows, "Productos") with { Rows = new(0, 20) };
        var calculation = Question(calculationId, FormQuestionType.Calculation, "Total") with { Calculation = new([], "ARS", 2) };

        var schema = Schema(second, [
            (first, 1, [block, Question(retiredField, FormQuestionType.Number, "Unidades") with { RowsOf = blockId }]),
            (second, 2, [block, Question(currentField, FormQuestionType.LongText, "Nota") with { RowsOf = blockId }, calculation]),
        ]);

        Assert.Equal([blockId, calculationId], schema.Response.Columns.Select(column => column.FieldId));
        using var columns = JsonSerializer.SerializeToDocument(schema.Response.Columns, JsonOptions);
        var nested = columns.RootElement[0].GetProperty("questions");
        Assert.Equal([currentField, retiredField], nested.EnumerateArray().Select(column => column.GetProperty("fieldId").GetGuid()));
        Assert.True(nested[1].GetProperty("retired").GetBoolean());
        Assert.False(nested[0].GetProperty("sortable").GetBoolean());
        Assert.False(columns.RootElement[0].GetProperty("sortable").GetBoolean());
        Assert.True(columns.RootElement[1].GetProperty("sortable").GetBoolean());
        Assert.Equal(2, columns.RootElement[1].GetProperty("decimals").GetInt32());
        Assert.Equal("ARS", columns.RootElement[1].GetProperty("currency").GetString());
    }

    [Fact]
    public void Sheet_contains_the_block_count_without_item_values()
    {
        var versionId = Guid.NewGuid();
        var blockId = Guid.NewGuid();
        var childId = Guid.NewGuid();
        var schema = Schema(versionId, [(versionId, 1, [
            Question(blockId, FormQuestionType.Rows, "Productos") with { Rows = new(0, 20) },
            Question(childId, FormQuestionType.Number, "Unidades") with { RowsOf = blockId },
        ])]);

        var value = new FormRecordValueRow(Guid.NewGuid(), blockId, 0, FormQuestionType.Rows, null, 3, null, null,
            null, null, null, null, null, null, null);
        var values = FormRecordRowBuilder.BuildValues(schema, versionId, [value]);
        using var response = JsonSerializer.SerializeToDocument(values, JsonOptions);
        var block = response.RootElement.GetProperty(blockId.ToString());
        Assert.Equal("rows", block.GetProperty("kind").GetString());
        Assert.Equal(3, block.GetProperty("count").GetInt32());
        Assert.False(block.TryGetProperty("rows", out _));
        Assert.False(response.RootElement.TryGetProperty(childId.ToString(), out _));
    }

    // El detalle, el PDF y la corrección leen de acá: «sin valores» no es lo mismo que «no se pidieron los ítems».
    [Fact]
    public void Items_without_any_value_are_listed_blank_instead_of_counted_only()
    {
        var versionId = Guid.NewGuid();
        var blockId = Guid.NewGuid();
        var childId = Guid.NewGuid();
        var schema = Schema(versionId, [(versionId, 1, [
            Question(blockId, FormQuestionType.Rows, "Productos") with { Rows = new(0, 20) },
            Question(childId, FormQuestionType.Number, "Unidades") with { RowsOf = blockId },
        ])]);
        var count = new FormRecordValueRow(Guid.NewGuid(), blockId, 0, FormQuestionType.Rows, null, 2, null, null,
            null, null, null, null, null, null, null);

        var values = FormRecordRowBuilder.BuildValues(schema, versionId, [count], itemValues: []);

        var rows = Assert.IsType<FormRecordRowsValueResponse>(values[blockId]).Rows!;
        Assert.Equal(new short[] { 0, 1 }, rows.Select(row => row.Position));
        Assert.All(rows, row => Assert.Null(row.Values[childId]));
    }

    [Fact]
    public void Hydrated_items_keep_empty_positions_and_answers_from_the_sealed_version()
    {
        var versionId = Guid.NewGuid();
        var activeVersionId = Guid.NewGuid();
        var recordId = Guid.NewGuid();
        var blockId = Guid.NewGuid();
        var childId = Guid.NewGuid();
        var laterId = Guid.NewGuid();
        var hiddenId = Guid.NewGuid();
        var block = Question(blockId, FormQuestionType.Rows, "Productos") with { Rows = new(0, 20) };
        var schema = Schema(activeVersionId, [
            (versionId, 1, [block, Question(childId, FormQuestionType.Calculation, "Monto") with { RowsOf = blockId },
                Question(hiddenId, FormQuestionType.LongText, "Nota")]),
            (activeVersionId, 2, [block, Question(laterId, FormQuestionType.Number, "Otra pregunta") with { RowsOf = blockId }]),
        ]);
        var count = new FormRecordValueRow(recordId, blockId, 0, FormQuestionType.Rows, null, 3, null, null,
            null, null, null, null, null, null, null);
        var value = new FormRecordValueRow(recordId, childId, 0, FormQuestionType.Calculation, null, 2.5m, null, null,
            null, null, null, null, null, null, null, "ARS");

        var values = FormRecordRowBuilder.BuildValues(schema, versionId, [count], hiddenFieldIds: [hiddenId],
            itemValues: [new(blockId, 1, value)]);
        var rows = Assert.IsType<FormRecordRowsValueResponse>(values[blockId]).Rows!;
        Assert.Equal(new short[] { 0, 1, 2 }, rows.Select(row => row.Position));
        Assert.Null(rows[0].Values[childId]);
        Assert.Null(rows[2].Values[childId]);
        Assert.False(rows[1].Values.ContainsKey(laterId));
        var money = Assert.IsType<FormRecordMoneyValueResponse>(rows[1].Values[childId]);
        Assert.Equal(2.5m, money.Amount);
        Assert.Equal("ARS", money.Currency);
        Assert.IsType<FormRecordHiddenValueResponse>(values[hiddenId]);
    }

    internal static FormRecordSchema Schema(Guid active, (Guid Id, int Number, FormDraftQuestion[] Questions)[] versions) =>
        FormRecordColumnsBuilder.Build(new FormRecordSchemaSourceRow(Guid.NewGuid(), "Pedido", "PED", active,
                [.. versions.Select(version => new FormRecordVersionSnapshotRow(version.Id, version.Number, "Pedido", version.Id.ToString()))],
                [], new Dictionary<Guid, FormRecordCatalogSummaryRow>()),
            key => versions.Single(version => version.Id == Guid.Parse(key)).Questions);

    internal static FormDraftQuestion Question(Guid fieldId, FormQuestionType type, string label) =>
        new(fieldId, type, label, null, false, null, null, null, null, null, null, []);
}
