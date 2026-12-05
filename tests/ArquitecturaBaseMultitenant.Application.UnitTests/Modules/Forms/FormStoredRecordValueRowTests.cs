using System.Reflection;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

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
        Assert.Equal(14, rowProperties.Length);
        Assert.All(rowProperties, property =>
        {
            var source = typeof(FormRecordValue).GetProperty(property.Name, BindingFlags.Public | BindingFlags.Instance);
            Assert.NotNull(source);
            Assert.Equal(source.GetValue(value), property.GetValue(row));
        });
    }
}
