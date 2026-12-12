using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>
/// Corregir una respuesta conserva los campos sellados (el precio) de cada opción de catálogo que no se cambió: corregir el
/// comentario no cambia el total aunque el precio haya subido. Una opción nueva se sella con el catálogo de hoy.
/// </summary>
public sealed class FormRecordKeptChoiceFieldsTests
{
    [Fact]
    public void A_correction_keeps_the_sealed_price_of_an_unchanged_option_and_seals_a_new_one_with_todays_price()
    {
        var catalog = FormCatalog.CreateManual("Productos", null, FormCatalogValueType.Text);
        var price = catalog.ChangeFields(
            [new FormCatalogFieldDraft(null, "precio", "Precio", FormCatalogFieldType.WholeNumber, null, false, false, null, null, null)],
            name => name).Value[0];
        var hammer = Item(catalog, 0, "Martillo", price, 1200);
        var pliers = Item(catalog, 1, "Pinza", price, 800);
        var question = new FormDraftQuestion(Guid.NewGuid(), FormQuestionType.MultiChoice, "Productos", null, false, null, null, 0, 2,
            catalog.Id, null, []);
        var kept = FormSealedChoiceField.ToJson([new(price.Id, price.Key, price.Name, price.Type, JsonSerializer.SerializeToElement("1000"))]);
        var context = new FormRecordCatalogContext(
            new Dictionary<Guid, FormCatalog> { [catalog.Id] = catalog },
            new Dictionary<(Guid, Guid), FormCatalogItem> { [(catalog.Id, hammer.Id)] = hammer, [(catalog.Id, pliers.Id)] = pliers },
            new Dictionary<(Guid, Guid), string>())
        {
            KeptChoiceFields = new Dictionary<(Guid, Guid), string> { [(question.FieldId, hammer.Id)] = kept },
        };
        var captured = new StructuredCapturedValue(question.FieldId, Choices:
            [new(hammer.Id, "Martillo", catalog.Id), new(pliers.Id, "Pinza", catalog.Id)]);

        var prepared = FormRecordValuesBuilder.Prepare([question], new() { [question.FieldId] = captured }, context);

        Assert.True(prepared.IsSuccess, prepared.IsFailure ? prepared.Error.Code : null);
        var values = prepared.Value.ValueFactories.Select(factory => factory(Guid.NewGuid())).ToArray();
        Assert.Equal([1000m, 800m], values.Select(value => Price(value.ChoiceFields)));
    }

    private static FormCatalogItem Item(FormCatalog catalog, int index, string text, FormCatalogField price, int amount)
    {
        var item = FormCatalogItem.Create(catalog, index, $"P{index}", text, null, null, isActive: true, position: index).Value;
        Assert.True(item.SetFieldValues(catalog, index,
            new Dictionary<Guid, JsonElement?> { [price.Id] = JsonSerializer.SerializeToElement(amount.ToString(CultureInfo.InvariantCulture)) }).IsSuccess);
        return item;
    }

    private static decimal Price(string? sealedFields) =>
        decimal.Parse(Assert.Single(FormSealedChoiceField.ListFromJson(sealedFields)).Value.GetString()!, CultureInfo.InvariantCulture);
}
