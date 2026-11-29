using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>
/// «Ordenar por…» (224): el orden es estable, lo vacío va al final en los dos sentidos y los números dentro de un texto se comparan
/// por su valor. Además, <see cref="FormCatalogPositionEditor.PlanMoves"/> calcula la ventana mínima de posiciones vecinas para
/// mover sin leer todo el catálogo.
/// </summary>
public sealed class FormCatalogPositionEditorTests
{
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-AR");

    [Fact]
    public void Sorting_by_text_is_stable_keeps_empty_last_both_ways_and_compares_numbers_by_value()
    {
        (string? Text, int Was)[] rows =
            [("Talle 10030", 0), ("", 1), ("banana", 2), ("Talle 117", 3), ("Banana", 4), (null, 5), ("Ananá", 6)];

        var ascending = FormCatalogPositionEditor.SortByText(rows, row => row.Text, descending: false, Spanish).Select(row => row.Was);
        // «Banana» y «banana» empatan sin distinguir mayúsculas y conservan su orden; «117» va antes que «10030».
        Assert.Equal([6, 2, 4, 3, 0, 1, 5], ascending);

        var descending = FormCatalogPositionEditor.SortByText(rows, row => row.Text, descending: true, Spanish).Select(row => row.Was);
        Assert.Equal([0, 3, 2, 4, 6, 1, 5], descending);
    }

    [Fact]
    public void Planning_moves_requests_only_touched_neighbors_handles_chains_crossings_new_items_and_preserves_error_order()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var missing = Guid.NewGuid();

        var single = FormCatalogPositionEditor.PlanMoves(new Dictionary<Guid, int> { [a] = 5_000 }, 10_000, 0,
            [new FormCatalogMoveInput(a, FormCatalogMoveDirection.Up)]);
        Assert.True(single.IsSuccess);
        Assert.Equal([4_999], single.Value);

        var chained = FormCatalogPositionEditor.PlanMoves(new Dictionary<Guid, int> { [a] = 5_000 }, 10_000, 0,
        [
            new FormCatalogMoveInput(a, FormCatalogMoveDirection.Up),
            new FormCatalogMoveInput(a, FormCatalogMoveDirection.Up),
            new FormCatalogMoveInput(a, FormCatalogMoveDirection.Up),
        ]);
        Assert.True(chained.IsSuccess);
        Assert.Equal([4_997, 4_998, 4_999], chained.Value);

        // A(10) baja y empuja a B(11) a 10; luego B sube a 9: la única vecina sin cargar es 9.
        var crossed = FormCatalogPositionEditor.PlanMoves(new Dictionary<Guid, int> { [a] = 10, [b] = 11 }, 10_000, 0,
        [
            new FormCatalogMoveInput(a, FormCatalogMoveDirection.Down),
            new FormCatalogMoveInput(b, FormCatalogMoveDirection.Up),
        ]);
        Assert.True(crossed.IsSuccess);
        Assert.Equal([9], crossed.Value);

        // Mover la última guardada hacia una opción nueva en el mismo guardado no pide vecinas en la base.
        var intoCreated = FormCatalogPositionEditor.PlanMoves(new Dictionary<Guid, int> { [a] = 2 }, 3, 1,
            [new FormCatalogMoveInput(a, FormCatalogMoveDirection.Down)]);
        Assert.True(intoCreated.IsSuccess);
        Assert.Empty(intoCreated.Value);

        // El orden de los errores coincide con el recorrido completo: fuera de rango antes que ausente posterior, y viceversa.
        var outOfRangeFirst = FormCatalogPositionEditor.PlanMoves(new Dictionary<Guid, int> { [a] = 0 }, 3, 0,
        [
            new FormCatalogMoveInput(a, FormCatalogMoveDirection.Up),
            new FormCatalogMoveInput(missing, FormCatalogMoveDirection.Down),
        ]);
        Assert.Equal(FormCatalogErrors.MoveOutOfRange, outOfRangeFirst.Error);

        var missingSecond = FormCatalogPositionEditor.PlanMoves(new Dictionary<Guid, int> { [a] = 1 }, 3, 0,
        [
            new FormCatalogMoveInput(a, FormCatalogMoveDirection.Up),
            new FormCatalogMoveInput(missing, FormCatalogMoveDirection.Down),
        ]);
        Assert.Equal(FormCatalogErrors.ItemNotFoundCode, missingSecond.Error.Code);
        Assert.Equal(["moves.1"], Assert.IsType<ValidationError>(missingSecond.Error).Errors.Keys);
    }
}
