using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>
/// El alta marca los ids locales repetidos de una pasada: un pedido con más opciones que el tope llega rápido al servicio, que
/// responde <c>TooManyItems</c> (409).
/// </summary>
public sealed class CreateFormCatalogRequestValidatorTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact(Timeout = 30_000)]
    public async Task Many_items_are_checked_in_one_pass_and_only_the_repeated_local_ids_are_marked()
    {
        var items = Enumerable.Range(0, 100_000).Select(index => new FormCatalogItemInput(null, $"n{index}", $"C{index}", "Texto", null, null, true))
            .Append(new FormCatalogItemInput(null, "n3", "R", "Repetida", null, null, true)).ToList();

        var failure = await Task.Run(() => ValidateAsync(Request(items)), TestContext.Current.CancellationToken);

        Assert.NotNull(failure);
        Assert.Equal(["items.100000", "items.3"], failure.Errors.Keys.Order(StringComparer.Ordinal));
        Assert.Equal([FormCatalogInputRules.Repeated], failure.Errors["items.3"]);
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
