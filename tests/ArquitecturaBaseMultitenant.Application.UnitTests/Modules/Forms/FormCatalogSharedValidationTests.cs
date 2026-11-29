using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Forms;
using FluentValidation.Results;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>
/// El alta y el guardado de un catálogo validan igual las opciones, los campos y la presentación: los mismos campos del error, en
/// el mismo orden y con los mismos textos. El guardado conserva lo suyo antes (si está activo y la versión), y el alta, que sus
/// opciones son todas nuevas.
/// </summary>
public sealed class FormCatalogSharedValidationTests
{
    private static string Required => ValidationTexts.Required;
    private static string Repeated => FormCatalogInputRules.Repeated;

    [Fact]
    public void Creating_and_saving_report_the_same_items_fields_and_presentation_and_saving_adds_its_own_first()
    {
        var saved = Guid.NewGuid();
        IReadOnlyList<FormCatalogItemInput> items =
        [
            null!,
            new(null, "n1", null, null, null, null, null),
            new(null, "r", "C1", "Texto", null, null, true),
            new(null, "r", "C2", "Texto", null, null, true),
        ];
        IReadOnlyList<FormCatalogFieldInput> fields = [null!, Field(null, "a") with { Name = null }, Field(saved, null), Field(saved, null)];
        var presentation = new FormCatalogPresentationInput(null, [""]);
        string[] shared =
        [
            $"Items[0]: {Required}", $"Items[1].Code: {Required}", $"Items[1].Text: {Required}", $"Items[1].IsActive: {Required}",
            $"Items[2]: {Repeated}", $"Items[3]: {Repeated}",
            $"Fields[0]: {Required}", $"Fields[1].Name: {Required}", $"Fields[2]: {Repeated}", $"Fields[3]: {Repeated}",
            $"Presentation.Title: {Required}", $"Presentation.Description[0]: {Required}",
        ];

        Assert.Equal(shared, Errors(new CreateFormCatalogRequestValidator().Validate(Create() with
        {
            Items = items,
            Fields = fields,
            Presentation = presentation,
        })));
        Assert.Equal([$"IsActive: {Required}", $"Version: {Required}", .. shared], Errors(new UpdateFormCatalogRequestValidator().Validate(
            Update() with { IsActive = null, Version = null, Items = items, Fields = fields, Presentation = presentation })));
    }

    [Fact]
    public void Only_creating_requires_every_item_to_be_new()
    {
        IReadOnlyList<FormCatalogItemInput> items = [new(Guid.NewGuid(), null, "C", "Texto", null, null, true)];

        Assert.Equal([$"Items[0].LocalId: {Required}", $"Items[0].ItemId: {FormsTexts.Get(FormCatalogErrors.ItemNotFoundCode)}"],
            Errors(new CreateFormCatalogRequestValidator().Validate(Create() with { Items = items })));
        Assert.Empty(Errors(new UpdateFormCatalogRequestValidator().Validate(Update() with { Items = items })));
    }

    [Fact]
    public void Creating_and_saving_cut_more_than_twenty_fields_the_same_way()
    {
        IReadOnlyList<FormCatalogFieldInput> fields =
            [.. Enumerable.Range(0, FormCatalogLimits.MaxFields + 1).Select(index => Field(null, $"n{index}") with { Name = null })];
        string[] expected = [$"Fields: {FormCatalogInputRules.TooManyFields}"];

        Assert.Equal(expected, Errors(new CreateFormCatalogRequestValidator().Validate(Create() with { Fields = fields })));
        Assert.Equal(expected, Errors(new UpdateFormCatalogRequestValidator().Validate(Update() with { Fields = fields })));
    }

    private static FormCatalogFieldInput Field(Guid? id, string? localId) =>
        new(id, localId, null, "Campo", FormCatalogFieldType.Text, null, false, false, null, null, null);

    private static CreateFormCatalogRequest Create() => new("Talles", null, FormCatalogSource.Manual, null, null, null, null, null);

    private static UpdateFormCatalogRequest Update() =>
        new(Guid.NewGuid(), "Talles", null, true, 7, null, null, null, null, null, null, null);

    private static string[] Errors(ValidationResult result) =>
        [.. result.Errors.Select(error => $"{error.PropertyName}: {error.ErrorMessage}")];
}
