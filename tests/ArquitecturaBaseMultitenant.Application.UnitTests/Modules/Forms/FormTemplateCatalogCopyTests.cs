using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

public sealed class FormTemplateCatalogCopyTests
{
    [Fact]
    public void Copies_assign_new_catalog_and_item_ids_and_resolve_source_codes_without_changing_field_ids()
    {
        var draft = Template("frio", out var sourceRef, out var dependentRef, out var fieldId);
        var copied = FormTemplateCatalogPolicy.BuildCopies(draft);
        Assert.True(copied.IsSuccess, copied.Error.Code);
        var source = copied.Value[sourceRef];
        var dependent = copied.Value[dependentRef];
        var field = Assert.Single(dependent.Catalog.ReadFields());
        var sourceItem = Assert.Single(source.Items);
        var dependentItem = Assert.Single(dependent.Items);

        Assert.NotEqual(sourceRef, source.Catalog.Id);
        Assert.NotEqual(dependentRef, dependent.Catalog.Id);
        Assert.Equal(fieldId, field.Id);
        Assert.Equal(source.Catalog.Id, field.SourceCatalogId);
        Assert.Equal(1, sourceItem.Position);
        Assert.Equal(1, dependentItem.Position);
        Assert.Equal(sourceItem.Id, dependentItem.ReadFieldValues()[field.Key].GetGuid());
    }

    [Fact]
    public void A_reference_to_an_unknown_source_code_is_invalid_at_its_field()
    {
        var draft = Template("otro", out _, out _, out var fieldId);
        var copied = FormTemplateCatalogPolicy.BuildCopies(draft);
        Assert.True(copied.IsFailure);
        Assert.Equal(FormTemplateErrors.Invalid.Code, copied.Error.Code);
        var error = Assert.IsType<ArquitecturaBaseMultitenant.Domain.Results.ValidationError>(copied.Error);
        Assert.Contains($"catalogs.1.items.0.fields.{fieldId:D}", error.Errors.Keys);
    }

    private static FormTemplateDraft Template(string code, out Guid sourceRef, out Guid dependentRef, out Guid fieldId)
    {
        sourceRef = Guid.NewGuid();
        dependentRef = Guid.NewGuid();
        fieldId = Guid.NewGuid();
        var source = new FormTemplateCatalog(sourceRef, "Rubros", FormCatalogSource.Manual, FormCatalogValueType.Text,
            [], [new FormTemplateCatalogItem("FRIO", "Frío")]);
        var field = new FormTemplateCatalogField(fieldId, "rubro", "Rubro", FormCatalogFieldType.Catalog,
            FormCatalogFieldRole.Filter, true, false, SourceCatalogRef: sourceRef);
        var dependent = new FormTemplateCatalog(dependentRef, "Productos", FormCatalogSource.Manual, FormCatalogValueType.Text,
            [field], [new FormTemplateCatalogItem("P1", "Producto", Fields: new Dictionary<Guid, JsonElement?>
            {
                [fieldId] = JsonSerializer.SerializeToElement(code),
            })]);
        return new FormTemplateDraft("Productos", null, "PRO", "Guardar", FormAudience.Employees, [], [], [source, dependent], []);
    }
}
