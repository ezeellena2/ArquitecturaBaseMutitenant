using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Cambia las opciones de un catálogo a mano dentro de la transacción del servicio y bajo el bloqueo del catálogo (C3 y C4). Toca
/// solo lo que viene en el pedido: las que se borran, las cambiadas y las nuevas; el tope y el código único los protege
/// <see cref="FormCatalogPositionGuard"/>, el orden lo acomoda <see cref="FormCatalogPositionEditor"/> y los valores de sus campos
/// (E13), <see cref="FormCatalogFieldEditor"/>. Un error de cualquier paso revierte todo el guardado.
/// </summary>
internal sealed class FormCatalogItemEditor(IFormCatalogRepository repository, IFormReader forms, IFormPersonDataReader people,
    FormCatalogPositionGuard guard, FormCatalogPositionEditor positions, FormCatalogFieldEditor fields)
{
    /// <summary>Aplica los cambios y devuelve el id del servidor de cada opción nueva, por su id local.</summary>
    public async Task<Result<IReadOnlyList<FormCatalogItemIdentity>>> ApplyAsync(FormCatalog catalog, FormCatalogItemChanges changes,
        IReadOnlySet<Guid> convertedFields, CancellationToken ct, bool addItems = true)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(changes);
        ArgumentNullException.ThrowIfNull(convertedFields);
        var allowed = catalog.EnsureItemsCanChange();
        if (allowed.IsFailure) return allowed.Error;

        var removed = await ReadRemovedAsync(catalog, changes.DeleteItems, ct);
        if (removed.IsFailure) return removed.Error;
        var edited = await EditAsync(catalog, changes.Items, ct);
        if (edited.IsFailure) return edited.Error;
        var created = Create(catalog, changes.Items);
        if (created.IsFailure) return created.Error;
        // Los valores van antes de ordenar, así «Ordenar por…» un campo ve los nuevos; el único, después, con las posiciones.
        var changed = edited.Value.Concat(created.Value.Select(entry => (entry.Index, entry.Item))).OrderBy(entry => entry.Index).ToList();
        var valued = await fields.ApplyValuesAsync(catalog, changed, changes.Items, convertedFields, ct);
        if (valued.IsFailure) return valued.Error;

        var newItems = created.Value.Select(entry => entry.Item).ToList();
        var capacity = await guard.CheckCapacityAsync(catalog, removed.Value.Count, newItems.Count, ct);
        if (capacity.IsFailure) return capacity.Error;
        var arranged = await positions.ArrangeAsync(catalog, removed.Value, newItems, changes.Moves, changes.Sort, ct);
        if (arranged.IsFailure) return arranged.Error;
        var codes = await guard.CheckCodesAsync(catalog, changed, removed.Value, ct);
        if (codes.IsFailure) return codes.Error;
        var unique = await fields.CheckUniqueAsync(catalog, changed, removed.Value, ct);
        if (unique.IsFailure) return unique.Error;

        if (addItems)
        {
            foreach (var item in removed.Value) repository.Remove(item);
            foreach (var item in newItems) repository.Add(item);
        }
        return Result.Success<IReadOnlyList<FormCatalogItemIdentity>>(
            [.. created.Value.Select(entry => new FormCatalogItemIdentity(entry.LocalId, entry.Item.Id))]);
    }

    /// <summary>
    /// Las opciones por borrar (129): cada una tiene que ser de este catálogo, y una que algo usa responde
    /// <see cref="FormCatalogErrors.ItemInUse"/> sin borrar ninguna (<see cref="CheckRemovableAsync"/>).
    /// </summary>
    private async Task<Result<IReadOnlyList<FormCatalogItem>>> ReadRemovedAsync(FormCatalog catalog, IReadOnlyList<Guid> ids,
        CancellationToken ct)
    {
        if (ids.Count == 0) return Result.Success<IReadOnlyList<FormCatalogItem>>([]);
        var found = (await repository.ListItemsAsync(catalog.Id, ids, ct)).ToDictionary(item => item.Id);
        for (var index = 0; index < ids.Count; index++)
        {
            if (!found.ContainsKey(ids[index])) return FormCatalogErrors.ItemNotFound($"deleteItems.{index}");
        }

        var removable = await CheckRemovableAsync(catalog, ids, ct);
        if (removable.IsFailure) return removable.Error;
        return Result.Success<IReadOnlyList<FormCatalogItem>>([.. found.Values]);
    }

    /// <summary>
    /// Lo que usa cada opción por borrar, leído bajo el bloqueo del catálogo; cada etapa que sume un uso lo suma acá, al final de
    /// <c>uses</c>: el valor de un campo activo de otro catálogo (E13), una respuesta que la eligió (E14), un filtro fijo del borrador o
    /// de la versión activa de un formulario y los datos de una persona (E16). No se borra ninguna, y el error nombra la primera en el
    /// orden del pedido. Darla de baja no se frena: lo guardado que la nombra se conserva (lección 1).
    /// </summary>
    private async Task<Result> CheckRemovableAsync(FormCatalog catalog, IReadOnlyList<Guid> ids, CancellationToken ct)
    {
        if (catalog.Source != FormCatalogSource.Manual) return Result.Success();
        var usedByOptions = (await repository.ListItemsUsedByOptionsAsync(catalog.Id, ids, ct)).ToHashSet();
        var usedByRecords = (await forms.ListCatalogItemsUsedByRecordsAsync(catalog.Id, ids, ct)).ToHashSet();
        var usedByForms = (await forms.ListCatalogItemsUsedByFiltersAsync(catalog.Id, ids, ct)).ToHashSet();
        var usedByPeople = (await people.ListCatalogItemsHeldAsync(catalog.Id, ids, ct)).ToHashSet();
        for (var index = 0; index < ids.Count; index++)
        {
            var uses = new List<string>(4);
            if (usedByOptions.Contains(ids[index])) uses.Add(FormCatalogErrors.UsedByOptions);
            if (usedByRecords.Contains(ids[index])) uses.Add(FormCatalogErrors.UsedByRecords);
            if (usedByForms.Contains(ids[index])) uses.Add(FormCatalogErrors.UsedByForms);
            if (usedByPeople.Contains(ids[index])) uses.Add(FormCatalogErrors.UsedByPeople);
            if (uses.Count > 0) return FormCatalogErrors.ItemInUse(index, uses);
        }

        return Result.Success();
    }

    /// <summary>Las cambiadas: se escriben y auditan solo si algún valor cambió.</summary>
    private async Task<Result<IReadOnlyList<(int Index, FormCatalogItem Item)>>> EditAsync(FormCatalog catalog,
        IReadOnlyList<FormCatalogItemInput> items, CancellationToken ct)
    {
        var ids = items.Select(input => input.ItemId).OfType<Guid>().ToList();
        if (ids.Count == 0) return Result.Success<IReadOnlyList<(int, FormCatalogItem)>>([]);
        var found = (await repository.ListItemsAsync(catalog.Id, ids, ct)).ToDictionary(item => item.Id);
        var edited = new List<(int Index, FormCatalogItem Item)>(ids.Count);
        for (var index = 0; index < items.Count; index++)
        {
            var input = items[index];
            if (input.ItemId is not { } itemId) continue;
            if (!found.TryGetValue(itemId, out var item)) return FormCatalogErrors.ItemNotFound($"items.{index}.itemId");
            var result = item.Edit(catalog, index, input.Code!, input.Text!, input.Detail, input.Value);
            if (result.IsFailure) return result.Error;
            if (input.IsActive!.Value) item.Reactivate();
            else item.Deactivate();
            edited.Add((index, item));
        }

        return Result.Success<IReadOnlyList<(int, FormCatalogItem)>>(edited);
    }

    /// <summary>Las nuevas, todavía sin lugar: <see cref="FormCatalogPositionEditor.ArrangeAsync"/> las pone al final.</summary>
    private static Result<IReadOnlyList<(int Index, string LocalId, FormCatalogItem Item)>> Create(FormCatalog catalog,
        IReadOnlyList<FormCatalogItemInput> items)
    {
        var created = new List<(int Index, string LocalId, FormCatalogItem Item)>();
        for (var index = 0; index < items.Count; index++)
        {
            var input = items[index];
            if (input.ItemId is not null) continue;
            var item = FormCatalogItem.Create(catalog, index, input.Code!, input.Text!, input.Detail, input.Value, input.IsActive!.Value,
                position: 0);
            if (item.IsFailure) return item.Error;
            created.Add((index, input.LocalId!, item.Value));
        }

        return Result.Success<IReadOnlyList<(int, string, FormCatalogItem)>>(created);
    }
}
