using System.Reflection;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>
/// La respuesta recién escrita y la que ya estaba se comparan por la misma fila (E14, B9 y B10): si la proyección perdiera un valor, un
/// reintento con la misma clave daría <c>ReplayConflict</c> o una tarjeta incompleta.
/// </summary>
public sealed class FormStoredRecordValueRowTests
{
    [Fact]
    public void A_stored_value_row_carries_every_value_of_the_record_value_with_the_same_name()
    {
        var value = FormRecordValue.ForChoice(Guid.NewGuid(), Guid.NewGuid(), FormQuestionType.MultiChoice, 2, Guid.NewGuid(),
            "Glifosato 48%", Guid.NewGuid(), "I-01", "Bidón 20 l", "48");

        var row = FormStoredRecordValueRow.From(value);

        PropertyInfo[] rowProperties = [.. typeof(FormStoredRecordValueRow).GetProperties(BindingFlags.Public | BindingFlags.Instance)];
        Assert.Equal(15, rowProperties.Length);
        Assert.All(rowProperties, property =>
        {
            var source = typeof(FormRecordValue).GetProperty(property.Name, BindingFlags.Public | BindingFlags.Instance);
            Assert.NotNull(source);
            Assert.Equal(source.GetValue(value), property.GetValue(row));
        });
    }

    [Fact]
    public void The_record_and_item_projections_keep_the_calculated_amount_and_its_currency()
    {
        var currency = CurrencyCode.Create("KWD").Value;
        var value = FormRecordValue.ForCalculation(Guid.NewGuid(), Guid.NewGuid(), 1.005m, currency);
        var item = FormRecordRowValue.From(Guid.NewGuid(), 1, value);

        var recordRow = FormStoredRecordValueRow.From(value);
        var itemRow = FormStoredRecordItemValueRow.From(item);

        Assert.Equal(1.005m, recordRow.NumberValue);
        Assert.Equal(currency.Value, recordRow.Currency);
        Assert.Equal(recordRow, itemRow.Value);
    }
}
