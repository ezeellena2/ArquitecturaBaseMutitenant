using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>
/// El alta marca los ids locales repetidos de una pasada y rechaza de una vez más de 10.000 opciones (KAN-136) o valores de
/// filtro por encima de su tope (KAN-138).
/// </summary>
public sealed class CreateFormCatalogRequestValidatorTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact(Timeout = 30_000)]
    public async Task Many_items_are_checked_in_one_pass_and_only_the_repeated_local_ids_are_marked()
    {
        var items = Enumerable.Range(0, FormCatalogLimits.MaxItems - 1).Select(index => new FormCatalogItemInput(null, $"n{index}", $"C{index}", "Texto", null, null, true))
            .Append(new FormCatalogItemInput(null, "n3", "R", "Repetida", null, null, true)).ToList();

        var failure = await Task.Run(() => ValidateAsync(Request(items)), TestContext.Current.CancellationToken);

        Assert.NotNull(failure);
        Assert.Equal(["items.3", $"items.{FormCatalogLimits.MaxItems - 1}"], failure.Errors.Keys.Order(StringComparer.Ordinal));
        Assert.Equal([FormCatalogInputRules.Repeated], failure.Errors["items.3"]);
    }

    [Fact]
    public async Task More_than_ten_thousand_items_are_rejected_whole_without_checking_each_entry()
    {
        var items = Enumerable.Range(0, FormCatalogLimits.MaxItems + 1)
            .Select(index => new FormCatalogItemInput(null, index == 0 ? null : $"n{index}", index == 0 ? "" : $"C{index}", "Texto", null, null, true))
            .ToList();

        var failure = await ValidateAsync(Request(items));

        Assert.NotNull(failure);
        Assert.Equal(["items"], failure.Errors.Keys);
        Assert.Equal([FormCatalogInputRules.TooMany], failure.Errors["items"]);
    }

    [Fact]
    public async Task A_condition_value_over_the_maximum_length_fails_on_its_field()
    {
        var filters = new FormCatalogFiltersInput(1,
            [new FormCatalogConditionInput("name", "contains", [new string('a', FormCatalogLimits.MaxConditionValueLength + 1)])],
            true, null, null);
        var request = new CreateFormCatalogRequest("Vendedores", null, FormCatalogSource.Members, null, null, filters, null, null);

        var failure = await ValidateAsync(request);

        Assert.NotNull(failure);
        Assert.Equal(["filters.conditions.0.values.0"], failure.Errors.Keys);
    }

    /// <summary>
    /// Más de 20 campos en el alta se cortan acá, con el texto de <c>Forms.Catalog.TooManyFields</c>, sin revisarlos uno por uno: el
    /// servicio bloquea la fuente de cada uno, y un pedido así no llega a bloquear ninguna.
    /// </summary>
    [Fact]
    public async Task More_than_twenty_fields_are_rejected_before_the_service_locks_their_sources()
    {
        var fields = Enumerable.Range(0, FormCatalogLimits.MaxFields + 1).Select(index => new FormCatalogFieldInput(null, $"n{index}", null,
            "Campo", index == 0 ? null : FormCatalogFieldType.Catalog, Guid.NewGuid(), false, false, null, null, null)).ToList();

        var failure = await ValidateAsync(Request([]) with { Fields = fields });
        var fits = await ValidateAsync(Request([]) with { Fields = [.. fields.Skip(1)] });

        Assert.NotNull(failure);
        Assert.Equal(["fields"], failure.Errors.Keys);
        Assert.Equal([FormCatalogInputRules.TooManyFields], failure.Errors["fields"]);
        Assert.Null(fits);
    }

    private static CreateFormCatalogRequest Request(IReadOnlyList<FormCatalogItemInput> items) =>
        new("Talles", null, FormCatalogSource.Manual, null, items, null, null, null);

    private static Task<Domain.Results.ValidationError?> ValidateAsync(CreateFormCatalogRequest request) =>
        RequestValidator.ValidateAsync(request, [new CreateFormCatalogRequestValidator()], Ct);
}
