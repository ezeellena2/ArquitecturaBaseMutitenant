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

    [Theory]
    [InlineData(FormCatalogSource.Members)]
    [InlineData(FormCatalogSource.Contacts)]
    public void A_catalog_field_sourcing_a_members_or_contacts_catalog_is_invalid(FormCatalogSource sourceKind)
    {
        var sourceRef = Guid.NewGuid();
        var source = new FormTemplateCatalog(sourceRef, "Personas", sourceKind, FormCatalogValueType.Text, [], []);
        var field = new FormTemplateCatalogField(Guid.NewGuid(), "persona", "Persona", FormCatalogFieldType.Catalog,
            FormCatalogFieldRole.Filter, false, false, SourceCatalogRef: sourceRef);
        var dependent = new FormTemplateCatalog(Guid.NewGuid(), "Productos", FormCatalogSource.Manual, FormCatalogValueType.Text,
            [field], [new FormTemplateCatalogItem("P1", "Producto")]);
        var draft = new FormTemplateDraft("Productos", null, "PRO", "Guardar", FormAudience.Employees, [], [], [source, dependent], []);

        var copied = FormTemplateCatalogPolicy.BuildCopies(draft);

        Assert.True(copied.IsFailure);
        var error = Assert.IsType<ArquitecturaBaseMultitenant.Domain.Results.ValidationError>(copied.Error);
        Assert.Contains("catalogs.1.fields", error.Errors.Keys);
    }

    [Theory]
    [InlineData("detail")]
    [InlineData("text")]
    [InlineData("field")]
    [InlineData("name")]
    public void A_text_longer_than_its_limit_is_rejected_when_saving_the_draft(string where)
    {
        var draft = Template("frio", out _, out _, out var fieldId);
        var source = draft.Catalogs[0];
        var dependent = draft.Catalogs[1];
        var item = dependent.Items[0];
        dependent = where switch
        {
            "detail" => dependent with { Items = [item with { Detail = new string('d', FormsTextLimits.OptionDetail + 1) }] },
            "text" => dependent with { Items = [item with { Text = new string('t', FormsTextLimits.OptionText + 1) }] },
            "field" => dependent with
            {
                Items = [item with { Fields = new Dictionary<Guid, JsonElement?>
                { [fieldId] = JsonSerializer.SerializeToElement(new string('f', FormsTextLimits.FieldTextLength + 1)) } }]
            },
            _ => dependent with { Name = new string('n', 61) },
        };

        var checkedShape = FormTemplateCatalogPolicy.CheckShape(draft with { Catalogs = [source, dependent] });

        Assert.True(checkedShape.IsFailure);
        var error = Assert.IsType<ArquitecturaBaseMultitenant.Domain.Results.ValidationError>(checkedShape.Error);
        Assert.Contains("catalogs.1", error.Errors.Keys);
    }

    [Fact]
    public void The_publication_lists_what_changed_outside_questions_catalogs_and_rules()
    {
        var previous = new FormTemplateDraft("Visita", null, "VIS", "Enviar", FormAudience.Employees, [], [], [], []);
        var latest = previous with { Name = "Visita técnica", Description = "Para el equipo", Audience = FormAudience.Customers };

        var changes = FormTemplateChangeBuilder.Build(latest, previous, categoryChanged: true);

        Assert.Equal(["name", "category", "description", "audience"], changes.Select(change => change.Ref));
        Assert.All(changes, change => Assert.Equal(FormTemplateChangeTarget.Setting, change.Target));
        Assert.All(changes, change => Assert.False(string.IsNullOrWhiteSpace(change.Label)));
        Assert.Empty(FormTemplateChangeBuilder.Build(previous, previous));
    }

    [Fact]
    public void Draft_texts_are_cleaned_at_any_depth()
    {
        var draft = Template("frio", out _, out _, out var fieldId);
        draft = draft with
        {
            Name = "Visita\u200B",
            Questions = [new FormTemplateQuestion(Guid.NewGuid(), FormQuestionType.ShortText, "Direcci\u00F3n\u202E", true)],
            Catalogs = [draft.Catalogs[0] with { Items = [new FormTemplateCatalogItem("FRIO", "Norte\u0007")] }, draft.Catalogs[1]],
        };

        var cleaned = draft.Clean();

        Assert.Equal("Visita", cleaned.Name);
        Assert.Equal("Dirección", cleaned.Questions[0].Label);
        Assert.Equal("Norte", cleaned.Catalogs[0].Items[0].Text);
        Assert.Equal("frio", cleaned.Catalogs[1].Items[0].Fields![fieldId]!.Value.GetString());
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
