using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

public sealed class FormCatalogItemsPolicyTests
{
    [Fact]
    public void Capacity_allows_exactly_ten_thousand_items_and_rejects_one_more()
    {
        Assert.True(FormCatalogItemsPolicy.CheckCapacity(FormCatalogLimits.MaxItems - 1, removed: 0, created: 1).IsSuccess);
        Assert.True(FormCatalogItemsPolicy.CheckCapacity(FormCatalogLimits.MaxItems, removed: 2, created: 2).IsSuccess);

        var exceeded = FormCatalogItemsPolicy.CheckCapacity(FormCatalogLimits.MaxItems, removed: 0, created: 1);
        Assert.True(exceeded.IsFailure);
        Assert.Equal(FormCatalogErrors.TooManyItemsCode, exceeded.Error.Code);

        var exceededAfterDelete = FormCatalogItemsPolicy.CheckCapacity(FormCatalogLimits.MaxItems, removed: 1, created: 2);
        Assert.True(exceededAfterDelete.IsFailure);
        Assert.Equal(FormCatalogErrors.TooManyItemsCode, exceededAfterDelete.Error.Code);
    }

    [Fact]
    public void Duplicate_code_rejects_existing_or_intra_request_collisions_and_allows_released_or_swapped_codes()
    {
        var firstId = Guid.CreateVersion7();
        var secondId = Guid.CreateVersion7();
        FormCatalogExistingCode[] existing =
        [
            new(firstId, FormCatalogItem.NormalizeCode("ABC"), Position: 0),
            new(secondId, FormCatalogItem.NormalizeCode("DEF"), Position: 4),
        ];

        // Choca contra una opción existente que no se borra ni cambia de código.
        var clashExisting = FormCatalogItemsPolicy.FindDuplicateCode(
            [new(Index: 2, ItemId: null, FormCatalogItem.NormalizeCode("abc"), Position: 5)],
            removedIds: [],
            existing);
        Assert.Equal(new FormCatalogCodeConflict(Index: 2, ExistingPosition: 0), clashExisting);

        // Choca dentro del mismo pedido (el segundo repite el código del primero).
        var clashBatch = FormCatalogItemsPolicy.FindDuplicateCode(
            [
                new(Index: 0, ItemId: null, FormCatalogItem.NormalizeCode("NEW"), Position: 6),
                new(Index: 1, ItemId: null, FormCatalogItem.NormalizeCode("new"), Position: 7),
            ],
            removedIds: [],
            existing);
        Assert.Equal(new FormCatalogCodeConflict(Index: 1, ExistingPosition: 6), clashBatch);

        // Un código liberado por una opción borrada en el mismo pedido puede reutilizarse.
        var reusedAfterDelete = FormCatalogItemsPolicy.FindDuplicateCode(
            [new(Index: 0, ItemId: null, FormCatalogItem.NormalizeCode("abc"), Position: 5)],
            removedIds: [firstId],
            existing);
        Assert.Null(reusedAfterDelete);

        // Dos opciones editadas en el mismo pedido pueden intercambiar sus códigos.
        var swapped = FormCatalogItemsPolicy.FindDuplicateCode(
            [
                new(Index: 0, ItemId: firstId, FormCatalogItem.NormalizeCode("def"), Position: 0),
                new(Index: 1, ItemId: secondId, FormCatalogItem.NormalizeCode("abc"), Position: 4),
            ],
            removedIds: [],
            existing);
        Assert.Null(swapped);
    }
}
