using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Forms;

/// <summary>Comprueba que cada opción de catálogo conserve y exija el tipo de valor de su catálogo (KAN-145).</summary>
public sealed class FormCatalogItemValueTypeTests
{
    [Fact]
    public void Option_captures_catalog_value_type_and_rejects_mismatched_catalog_on_edit()
    {
        var wholeCatalog = FormCatalog.CreateManual("Pisos", null, FormCatalogValueType.WholeNumber);
        var created = FormCatalogItem.Create(wholeCatalog, 0, "piso_1", "Primero", null, "1", isActive: true, position: 0);
        Assert.True(created.IsSuccess);
        Assert.Equal(FormCatalogValueType.WholeNumber, created.Value.ValueType);

        var draft = FormCatalogItem.Create(wholeCatalog, 1, "piso_0", "Borrador", null, "0", isActive: false, position: 1);
        Assert.True(draft.IsSuccess);
        Assert.Equal(FormCatalogValueType.WholeNumber, draft.Value.ValueType);
        Assert.Equal(0m, draft.Value.NumberValue);
        Assert.Null(draft.Value.DateValue);

        var textCatalog = FormCatalog.CreateManual("Otros", null, FormCatalogValueType.Text);
        var clonedTextCatalogWithWrongType = textCatalog;
        var editWrongCatalog = Assert.Throws<InvalidOperationException>(() =>
            created.Value.Edit(clonedTextCatalogWithWrongType, 0, "piso_1", "Primero", null, "x"));
        Assert.Contains("another catalog", editWrongCatalog.Message, StringComparison.OrdinalIgnoreCase);
    }
}
