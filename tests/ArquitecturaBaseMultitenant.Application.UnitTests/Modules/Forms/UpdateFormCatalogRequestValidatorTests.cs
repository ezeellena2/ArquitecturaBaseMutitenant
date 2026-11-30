using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>
/// Las reglas del guardado que no necesitan la base: el orden no se combina con movimientos ni con borrados, una opción por borrar
/// va una sola vez, cada opción lleva lo suyo y los ids no se repiten.
/// </summary>
public sealed class UpdateFormCatalogRequestValidatorTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("Text")]
    [InlineData("Code")]
    [InlineData("code")]
    [InlineData("8d0f5a52-3c1e-4a8e-9a55-0d6f2b7e1c11")]
    public async Task Sort_column_accepts_text_code_or_the_id_of_a_field(string column)
    {
        Assert.Null(await ValidateAsync(Request() with { Sort = new FormCatalogItemSortInput(column, false) }));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Detail")]
    [InlineData("0")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task Sort_column_rejects_anything_else_in_sort_column(string column)
    {
        var invalid = await ValidateAsync(Request() with { Sort = new FormCatalogItemSortInput(column, false) });

        Assert.NotNull(invalid);
        Assert.Equal(["sort.column"], invalid.Errors.Keys);
    }

    [Fact]
    public async Task Sort_with_moves_or_deletions_is_rejected_in_sort()
    {
        var id = Guid.NewGuid();
        var sort = new FormCatalogItemSortInput(FormCatalogItemSortColumn.Text, Descending: false);

        var withMoves = await ValidateAsync(Request() with { Sort = sort, Moves = [new FormCatalogMoveInput(id, FormCatalogMoveDirection.Up)] });
        Assert.NotNull(withMoves);
        Assert.Equal(["sort"], withMoves.Errors.Keys);
        var withDeletions = await ValidateAsync(Request() with { Sort = sort, DeleteItems = [id] });
        Assert.NotNull(withDeletions);
        Assert.Equal(["sort"], withDeletions.Errors.Keys);
        Assert.Null(await ValidateAsync(Request() with { Sort = sort }));
    }

    [Fact]
    public async Task A_deletion_goes_once_and_never_also_in_items_or_moves_and_is_active_is_required()
    {
        var edited = Guid.NewGuid();
        var moved = Guid.NewGuid();
        var deleted = Guid.NewGuid();
        var failure = await ValidateAsync(Request() with
        {
            IsActive = null,
            Items = [new FormCatalogItemInput(edited, null, "A", "Uno", null, null, true)],
            Moves = [new FormCatalogMoveInput(moved, FormCatalogMoveDirection.Down)],
            DeleteItems = [deleted, deleted, edited, moved],
        });

        Assert.NotNull(failure);
        Assert.Equal(["deleteItems.0", "deleteItems.1", "deleteItems.2", "deleteItems.3", "isActive"], failure.Errors.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Items_need_code_text_state_and_a_local_id_when_new_and_the_code_fits_its_limit()
    {
        var failure = await ValidateAsync(Request() with
        {
            Items =
            [
                new FormCatalogItemInput(null, null, new string('c', 41), "", null, null, null),
                new FormCatalogItemInput(null, "n1", "B", "Dos", null, null, true),
                new FormCatalogItemInput(null, "n1", "C", "Tres", null, null, true),
            ],
        });

        Assert.NotNull(failure);
        Assert.Equal(["items.0.code", "items.0.isActive", "items.0.localId", "items.0.text", "items.1", "items.2"],
            failure.Errors.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task An_item_id_or_a_new_local_id_goes_once_and_empty_local_ids_are_not_repeated()
    {
        var saved = Guid.NewGuid();
        var failure = await ValidateAsync(Request() with
        {
            Items =
            [
                new FormCatalogItemInput(saved, null, "A", "Uno", null, null, true),
                new FormCatalogItemInput(saved, "n1", "B", "Dos", null, null, true),
                // Su id local es el de una guardada, que no cuenta: es la única nueva con «n1».
                new FormCatalogItemInput(null, "n1", "C", "Tres", null, null, true),
                new FormCatalogItemInput(Guid.NewGuid(), "n2", "D", "Cuatro", null, null, true),
                new FormCatalogItemInput(null, "n2", "E", "Cinco", null, null, true),
                // Sin id local falta el dato, pero no se repite.
                new FormCatalogItemInput(null, "", "F", "Seis", null, null, true),
                new FormCatalogItemInput(null, null, "G", "Siete", null, null, true),
            ],
        });

        Assert.NotNull(failure);
        Assert.Equal(["items.0", "items.1", "items.5.localId", "items.6.localId"], failure.Errors.Keys.Order(StringComparer.Ordinal));
        Assert.Equal([FormCatalogInputRules.Repeated], failure.Errors["items.0"]);
        Assert.Equal([FormCatalogInputRules.Repeated], failure.Errors["items.1"]);
    }

    [Fact]
    public async Task Moves_and_deletions_over_their_limit_are_rejected_whole_without_checking_each_entry()
    {
        var deleted = Guid.NewGuid();

        var failure = await ValidateAsync(Request() with
        {
            Moves = [.. Enumerable.Repeat(new FormCatalogMoveInput(null, null), FormCatalogLimits.MaxMoves + 1)],
            DeleteItems = [.. Enumerable.Repeat(deleted, FormCatalogLimits.MaxDeleteItems + 1)],
        });

        Assert.NotNull(failure);
        Assert.Equal(["deleteItems", "moves"], failure.Errors.Keys.Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// Un pedido con muchas opciones se valida de una pasada: comparar cada una con todas serían 10^10 vueltas con 100.000 y dejaría
    /// la copia ocupada antes del tope del servicio.
    /// </summary>
    [Fact(Timeout = 30_000)]
    public async Task Many_items_and_deletions_are_checked_in_one_pass_and_only_the_repeated_ones_are_marked()
    {
        var saved = Guid.NewGuid();
        var items = Enumerable.Range(0, FormCatalogLimits.MaxItems - 2).Select(index => new FormCatalogItemInput(null, $"n{index}", $"C{index}", "Texto", null, null, true))
            .Append(new FormCatalogItemInput(null, "n7", "R", "Repetida", null, null, true))
            .Append(new FormCatalogItemInput(saved, null, "S", "Guardada", null, null, true)).ToList();

        var failure = await Task.Run(() => ValidateAsync(Request() with
        {
            Items = items,
            DeleteItems = [.. Enumerable.Range(0, FormCatalogLimits.MaxDeleteItems - 1).Select(_ => Guid.NewGuid()), saved],
        }), TestContext.Current.CancellationToken);

        Assert.NotNull(failure);
        Assert.Equal(["deleteItems.499", "items.7", $"items.{FormCatalogLimits.MaxItems - 2}"], failure.Errors.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task More_than_ten_thousand_items_are_rejected_whole_without_checking_each_entry()
    {
        var items = Enumerable.Range(0, FormCatalogLimits.MaxItems + 1)
            .Select(index => new FormCatalogItemInput(null, index == 0 ? null : $"n{index}", index == 0 ? "" : $"C{index}", "Texto", null, null, true))
            .ToList();

        var failure = await ValidateAsync(Request() with { Items = items });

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

        var failure = await ValidateAsync(Request() with { Filters = filters });

        Assert.NotNull(failure);
        Assert.Equal(["filters.conditions.0.values.0"], failure.Errors.Keys);
    }

    [Fact]
    public async Task Fields_presentation_and_removals_with_their_shape_pass()
    {
        var saved = Guid.NewGuid();
        Assert.Null(await ValidateAsync(Request() with
        {
            Fields =
            [
                Field(saved, null) with { Key = "cuit", MaxLength = 11 },
                Field(null, "nuevo") with { Type = FormCatalogFieldType.Catalog, SourceCatalogId = Guid.NewGuid() },
            ],
            Presentation = new FormCatalogPresentationInput(["text", "field:" + saved], ["detail"]),
            ConfirmedFieldRemovals = [Guid.NewGuid()],
        }));
    }

    /// <summary>Cada campo lleva lo suyo, con su forma; el tipo, las reglas y la fuente que no corresponden los decide el dominio.</summary>
    [Fact]
    public async Task Each_field_needs_its_name_type_rules_and_identity_with_their_shape()
    {
        var saved = Guid.NewGuid();
        var invalid = await ValidateAsync(Request() with
        {
            Fields =
            [
                Field(null, null) with { Name = null, Type = null, Required = null, Unique = null },
                Field(null, "largo") with { Name = new string('n', 36), Key = "Con mayúsculas", MaxLength = 301 },
                Field(Guid.Empty, null) with { SourceCatalogId = Guid.Empty, MaxLength = 0 },
                Field(saved, null),
                Field(saved, null),
            ],
        });

        Assert.NotNull(invalid);
        Assert.Equal(
        [
            "fields.0.localId", "fields.0.name", "fields.0.required", "fields.0.type", "fields.0.unique",
            "fields.1.key", "fields.1.maxLength", "fields.1.name",
            "fields.2.id", "fields.2.maxLength", "fields.2.sourceCatalogId",
            "fields.3", "fields.4",
        ], invalid.Errors.Keys.Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// Más de 20 campos se cortan acá, sin revisarlos uno por uno, con el texto de <c>Forms.Catalog.TooManyFields</c>: el servicio
    /// bloquea la fuente de cada campo antes de leer el catálogo, y un pedido con miles no llega a bloquear ninguna. Uno nulo o sin
    /// tipo entre ellos tampoco llega al servicio (antes, un 500).
    /// </summary>
    [Fact]
    public async Task More_than_twenty_fields_are_rejected_before_the_service_and_too_many_removals_too()
    {
        Assert.Null(await ValidateAsync(Request() with
        {
            Fields = [.. Enumerable.Range(0, FormCatalogLimits.MaxFields).Select(index => Field(null, $"n{index}"))],
        }));
        var tooMany = await ValidateAsync(Request() with
        {
            Fields = [.. Enumerable.Range(0, 10_000).Select(index => Field(null, $"n{index}") with { Type = index == 0 ? null : FormCatalogFieldType.Catalog,
                SourceCatalogId = Guid.NewGuid() })],
        });
        Assert.NotNull(tooMany);
        Assert.Equal(["fields"], tooMany.Errors.Keys);
        Assert.Equal([FormCatalogInputRules.TooManyFields], tooMany.Errors["fields"]);

        var invalid = await ValidateAsync(Request() with
        {
            ConfirmedFieldRemovals = [.. Enumerable.Range(0, FormCatalogLimits.MaxFields + 1).Select(_ => Guid.NewGuid())],
        });
        Assert.NotNull(invalid);
        Assert.Equal(["confirmedFieldRemovals"], invalid.Errors.Keys);
        var empty = await ValidateAsync(Request() with { ConfirmedFieldRemovals = [Guid.Empty] });
        Assert.Equal(["confirmedFieldRemovals.0"], empty!.Errors.Keys);
    }

    [Fact]
    public async Task The_presentation_needs_both_lists_with_up_to_24_places_and_none_empty()
    {
        var missing = await ValidateAsync(Request() with { Presentation = new FormCatalogPresentationInput(null, null) });
        Assert.Equal(["presentation.description", "presentation.title"], missing!.Errors.Keys.Order(StringComparer.Ordinal));

        var tooMany = await ValidateAsync(Request() with
        {
            Presentation = new FormCatalogPresentationInput([.. Enumerable.Repeat("text", FormCatalogLimits.MaxPresentationPlaces + 1)], [""]),
        });
        Assert.Equal(["presentation.description.0", "presentation.title"], tooMany!.Errors.Keys.Order(StringComparer.Ordinal));
    }

    private static FormCatalogFieldInput Field(Guid? id, string? localId) =>
        new(id, localId, null, "Campo", FormCatalogFieldType.Text, null, false, false, null, null, null);

    private static UpdateFormCatalogRequest Request() =>
        new(Guid.NewGuid(), "Talles", null, true, 7, null, null, null, null, null, null, null);

    private static Task<Domain.Results.ValidationError?> ValidateAsync(UpdateFormCatalogRequest request) =>
        RequestValidator.ValidateAsync(request, [new UpdateFormCatalogRequestValidator()], Ct);
}
