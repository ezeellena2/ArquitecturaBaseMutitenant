using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Cambia los campos de un catálogo a mano, su presentación y los valores de sus opciones (E13), dentro de la transacción del servicio
/// y bajo el bloqueo del catálogo y de sus fuentes, que el servicio toma de una vez
/// (<see cref="IFormCatalogRepository.LockWithSourcesAsync"/>). Toca solo lo que viene en el pedido: la lista de campos y la
/// presentación si vinieron, y el delta de valores de cada opción nueva o cambiada, por la identidad del campo (ausente conserva y
/// <c>null</c> limpia). La regla de cada valor es <see cref="FormCatalogField.Check"/>, con el mensaje de
/// <see cref="FormCatalogFieldValuePolicy"/>; una fuente nueva tiene que ser un catálogo a mano activo de la organización, y un valor
/// único se compara con las opciones activas que quedan. Cambiar el tipo, la fuente o una regla de un campo guardado lo decide contra
/// todas las opciones <see cref="FormCatalogFieldChangePolicy"/>, y este editor escribe lo convertido. Quitar un campo con valores pide
/// su confirmación, y protege
/// lo que usan otros catálogos: una opción que es valor de un campo activo de otro no se borra, y un catálogo que es fuente de campos
/// activos no se da de baja. Un error de cualquier paso revierte todo el guardado.
/// </summary>
internal sealed class FormCatalogFieldEditor(IFormCatalogRepository repository, IFormCatalogReader reader, IFormReader formReader,
    FormCatalogFieldValuePolicy values, FormCatalogFieldOptionPolicy options, FormCatalogFieldChangePolicy changes,
    IPermissionService permissions, ICurrentUser user)
{
    /// <summary>Las opciones que se cargan juntas para escribir lo convertido.</summary>
    internal const int ItemsPerWrite = 500;

    private static readonly IReadOnlyDictionary<Guid, JsonElement?> NoDelta = new Dictionary<Guid, JsonElement?>();

    /// <summary>Los catálogos que nombra el pedido como fuente de un campo: se bloquean junto con el catálogo.</summary>
    public static IReadOnlyList<Guid> SourcesOf(IReadOnlyList<FormCatalogFieldInput>? fields) =>
        [.. (fields ?? []).Select(field => field?.SourceCatalogId).OfType<Guid>().Where(id => id != Guid.Empty).Distinct()];

    /// <summary>
    /// Deja los campos de <paramref name="fields"/> (la lista entera de los activos, en su orden) y la presentación, si vinieron, y
    /// devuelve la identidad de cada campo nuevo por su id local. Una fuente que no cambia no se vuelve a leer, y los valores guardados
    /// de un campo que cambió se comprueban teniendo en cuenta <paramref name="items"/>, los cambios de las opciones del mismo guardado.
    /// Un campo guardado que no vino queda quitado con sus valores; si tiene alguno, tiene que estar en <paramref name="confirmedRemovals"/>.
    /// </summary>
    public async Task<Result<FormCatalogFieldChangesResult>> ChangeAsync(FormCatalog catalog,
        IReadOnlyList<FormCatalogFieldInput>? fields, FormCatalogPresentationInput? presentation, FormCatalogItemChanges items,
        IReadOnlyCollection<Guid> confirmedRemovals, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(confirmedRemovals);
        var result = FormCatalogFieldChangesResult.None;
        if (fields is not null)
        {
            var changed = await ChangeFieldsAsync(catalog, fields, items, confirmedRemovals, ct);
            if (changed.IsFailure) return changed.Error;
            result = changed.Value;
        }

        if (presentation is not null)
        {
            var placed = catalog.ChangePresentation(new FormCatalogPresentation(presentation.Title!, presentation.Description!));
            if (placed.IsFailure) return placed.Error;
        }

        return Result.Success(result);
    }

    /// <summary>
    /// Aplica el delta de valores de cada opción nueva o cambiada, en el orden del pedido: un campo que no está activo, un valor que
    /// no es de su tipo o no cumple su límite, y uno nuevo de «De un catálogo» que no es una opción activa de su fuente son
    /// <see cref="FormCatalogErrors.FieldValueInvalid"/>; el guardado que apunta a una opción dada de baja se conserva (lección 1),
    /// salvo cuando este mismo guardado cambió el tipo o la fuente del campo (<paramref name="convertedFields"/>). Una opción activa
    /// necesita un valor en cada campo obligatorio, también sin delta.
    /// </summary>
    /// <param name="catalog">El catálogo, ya bloqueado y con los campos de este guardado.</param>
    /// <param name="changed">Las opciones nuevas o cambiadas, con su índice en el pedido.</param>
    /// <param name="inputs">Las opciones del pedido, por ese índice.</param>
    /// <param name="convertedFields">Los campos guardados que cambiaron su tipo o su fuente en este guardado.</param>
    /// <param name="ct">El token del pedido.</param>
    public async Task<Result> ApplyValuesAsync(FormCatalog catalog, IReadOnlyList<(int Index, FormCatalogItem Item)> changed,
        IReadOnlyList<FormCatalogItemInput> inputs, IReadOnlySet<Guid> convertedFields, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(changed);
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(convertedFields);
        var active = catalog.ReadFields().Where(field => field.IsActive).ToDictionary(field => field.Id);
        if (active.Count == 0 && changed.All(entry => inputs[entry.Index].Fields is not { Count: > 0 })) return Result.Success();

        DisplayFormatContext? culture = null;
        var optionValues = new List<FormCatalogFieldOptionValue>();
        var owners = new List<(int Index, FormCatalogField Field)>();
        foreach (var (index, item) in changed)
        {
            var delta = inputs[index].Fields ?? NoDelta;
            var before = item.ReadFieldValues();
            foreach (var (fieldId, value) in delta)
            {
                if (!active.TryGetValue(fieldId, out var field))
                    return FormCatalogErrors.FieldValueInvalid(index, fieldId, FormCatalogErrors.FieldValueInvalidCode);
                var checkedValue = field.Check(value ?? default);
                if (checkedValue.Issue is { } issue) return values.ErrorOf(index, field, issue, culture ??= await values.CultureAsync(ct));
                if (field.Type != FormCatalogFieldType.Catalog || checkedValue.Canonical is not { } canonical) continue;
                var storedOptionId = convertedFields.Contains(field.Id) ? null : FormCatalogFieldValues.StoredOptionId(before, field.Key);
                optionValues.Add(new FormCatalogFieldOptionValue(field, Guid.Parse(canonical.GetString()!), storedOptionId));
                owners.Add((index, field));
            }

            var set = item.SetFieldValues(catalog, index, delta);
            if (set.IsFailure) return set.Error;
        }

        if (optionValues.Count == 0) return Result.Success();
        var accepted = await options.CheckAsync(optionValues, ct);
        for (var position = 0; position < accepted.Count; position++)
        {
            if (accepted[position]) continue;
            var (index, field) = owners[position];
            return values.ErrorOf(index, field, FormCatalogFieldValueIssue.Invalid, culture ??= await values.CultureAsync(ct));
        }

        return Result.Success();
    }

    /// <summary>
    /// Un valor único no puede estar en otra opción activa: ni en otra del pedido ni en una guardada que queda. Las que se borran o
    /// cambian en este guardado se miran con lo nuevo; el texto se compara sin mayúsculas ni espacios en los extremos, como el código.
    /// Va con las posiciones ya acomodadas, así el error dice el número de la otra.
    /// </summary>
    public async Task<Result> CheckUniqueAsync(FormCatalog catalog, IReadOnlyList<(int Index, FormCatalogItem Item)> changed,
        IReadOnlyCollection<FormCatalogItem> removed, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(changed);
        ArgumentNullException.ThrowIfNull(removed);
        var unique = catalog.ReadFields().Where(field => field.IsActive && field.Unique).ToList();
        if (unique.Count == 0 || changed.Count == 0) return Result.Success();

        var released = changed.Select(entry => entry.Item.Id).Concat(removed.Select(item => item.Id)).ToHashSet();
        DisplayFormatContext? culture = null;
        foreach (var field in unique)
        {
            var candidates = new List<(int Index, FormCatalogItem Item, string Value)>();
            foreach (var (index, item) in changed)
                if (item.IsActive && item.ReadFieldValues().TryGetValue(field.Key, out var value) && FormCatalogFieldValues.UniqueKeyOf(value) is { } key)
                    candidates.Add((index, item, key));
            if (candidates.Count == 0) continue;

            var taken = new Dictionary<string, FormCatalogItem>(StringComparer.Ordinal);
            var holders = await repository.ListActiveItemsByFieldValuesAsync(catalog.Id, field.Key,
                [.. candidates.Select(candidate => candidate.Value).Distinct(StringComparer.Ordinal)], ct);
            foreach (var holder in holders.Where(holder => !released.Contains(holder.Id)).OrderBy(holder => holder.Position))
                if (holder.ReadFieldValues().TryGetValue(field.Key, out var held) && FormCatalogFieldValues.UniqueKeyOf(held) is { } heldKey)
                    taken.TryAdd(heldKey, holder);

            foreach (var (index, item, value) in candidates)
            {
                if (taken.TryGetValue(value, out var other))
                    return values.DuplicateErrorOf(index, field, other.Position + 1, culture ??= await values.CultureAsync(ct));
                taken[value] = item;
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// Los campos del pedido: una fuente nueva o cambiada tiene que ser otro catálogo a mano activo de la organización (una ajena
    /// se rechaza como una que no existe); lo demás lo decide <see cref="FormCatalog.ChangeFields"/>, y si los valores guardados admiten
    /// el tipo o la regla nueva, <see cref="FormCatalogFieldChangePolicy"/>.
    /// </summary>
    private async Task<Result<FormCatalogFieldChangesResult>> ChangeFieldsAsync(FormCatalog catalog,
        IReadOnlyList<FormCatalogFieldInput> fields, FormCatalogItemChanges items, IReadOnlyCollection<Guid> confirmedRemovals,
        CancellationToken ct)
    {
        var before = catalog.ReadFields();
        var stored = before.ToDictionary(field => field.Id);
        var drafts = new List<FormCatalogFieldDraft>(fields.Count);
        var sources = new List<(int Index, Guid SourceId)>();
        for (var index = 0; index < fields.Count; index++)
        {
            var input = fields[index];
            drafts.Add(new FormCatalogFieldDraft(input.Id, input.Key, input.Name!, input.Type!.Value, input.SourceCatalogId,
                input.Required!.Value, input.Unique!.Value, input.MaxLength, input.Min, input.Max));
            var kept = input.Id is { } id && stored.TryGetValue(id, out var saved) && saved.SourceCatalogId == input.SourceCatalogId;
            if (input.SourceCatalogId is { } sourceId && !kept) sources.Add((index, sourceId));
        }

        if (sources.Count > 0)
        {
            var found = (await reader.ListFieldSourcesAsync([.. sources.Select(entry => entry.SourceId).Distinct()], ct))
                .ToDictionary(source => source.Id);
            foreach (var (index, sourceId) in sources)
            {
                if (sourceId == catalog.Id || !found.TryGetValue(sourceId, out var source) || source.Source != FormCatalogSource.Manual
                    || !source.IsActive)
                    return FormCatalogErrors.FieldInvalid(index);
            }
        }

        var culture = await values.CultureAsync(ct);
        var active = catalog.ChangeFields(drafts, name => FormCatalogFieldValuePolicy.KeyTakenBy(name, culture));
        if (active.IsFailure) return active.Error;
        var inUse = await CheckFieldsNotInUseByFormsAsync(catalog.Id, before, fields, ct);
        if (inUse.IsFailure) return inUse.Error;
        var removals = await CheckRemovalsAsync(catalog.Id, before, fields, confirmedRemovals, culture, ct);
        if (removals.IsFailure) return removals.Error;
        var converted = await changes.DecideAsync(catalog, before, items, ct);
        if (converted.IsFailure) return converted.Error;
        await WriteConversionsAsync(catalog.Id, converted.Value, ct);
        var identities = new List<FormCatalogFieldIdentity>();
        for (var index = 0; index < fields.Count; index++)
            if (fields[index].Id is null) identities.Add(new FormCatalogFieldIdentity(fields[index].LocalId!, active.Value[index].Id));
        var convertedFields = FormCatalogFieldChangePolicy.ChangesOf(before, active.Value)
            .Where(change => change.Converts)
            .Select(change => change.Next.Id)
            .ToHashSet();
        return new FormCatalogFieldChangesResult(identities, convertedFields);
    }

    /// <summary>Deja los valores convertidos en las opciones que cambian, cargándolas en lotes; las demás no se tocan ni se auditan.</summary>
    private async Task WriteConversionsAsync(Guid catalogId, FormCatalogFieldConversions conversions, CancellationToken ct)
    {
        foreach (var ids in conversions.ByItem.Keys.Chunk(ItemsPerWrite))
            foreach (var item in await repository.ListItemsAsync(catalogId, ids, ct))
                item.ReplaceFieldValues(conversions.ByItem[item.Id]);
    }

    /// <summary>
    /// Un campo activo guardado que no vino en la lista queda quitado y conserva sus valores (E13); si alguna opción, activa o dada de
    /// baja, tiene uno, quitarlo se confirma nombrándolo en <paramref name="confirmed"/>, o es
    /// <see cref="FormCatalogErrors.FieldRemovalNotConfirmed"/> con cuántos son. Como un campo quitado no está en el pedido, el índice
    /// del error es el lugar que tenía entre los activos: el de <c>fields[i]</c> en el detalle que se leyó.
    /// </summary>
    private async Task<Result> CheckRemovalsAsync(Guid catalogId, IReadOnlyList<FormCatalogField> before,
        IReadOnlyList<FormCatalogFieldInput> fields, IReadOnlyCollection<Guid> confirmed, DisplayFormatContext culture, CancellationToken ct)
    {
        var kept = fields.Select(field => field.Id).OfType<Guid>().ToHashSet();
        var unconfirmed = before.Where(field => field.IsActive && !kept.Contains(field.Id) && !confirmed.Contains(field.Id)).ToList();
        if (unconfirmed.Count == 0) return Result.Success();
        var counts = (await reader.FindFieldsAsync(catalogId, ct))?.ValuesCount;
        if (counts is null) return Result.Success();
        foreach (var field in unconfirmed)
            if (counts.TryGetValue(field.Key, out var count) && count > 0) return values.RemovalErrorOf(field.Position, count, culture);
        return Result.Success();
    }

    private async Task<Result> CheckFieldsNotInUseByFormsAsync(Guid catalogId, IReadOnlyList<FormCatalogField> before,
        IReadOnlyList<FormCatalogFieldInput> fields, CancellationToken ct)
    {
        var kept = fields.Select(field => field.Id).OfType<Guid>().ToHashSet();
        var removed = before.Where(field => field.IsActive && !kept.Contains(field.Id)).OrderBy(field => field.Position).ToList();
        if (removed.Count == 0) return Result.Success();

        var removedIds = removed.Select(field => field.Id).ToArray();
        var usages = await formReader.ListCatalogFieldUsagesAsync(catalogId, removedIds, FormCatalogLimits.MaxFieldUsages, ct);
        if (usages.Count == 0) return Result.Success();

        var byField = usages.GroupBy(row => row.CatalogFieldId)
            .ToDictionary(group => group.Key, group => group.Select(row => row.Usage).ToArray());

        foreach (var field in removed)
        {
            if (!byField.TryGetValue(field.Id, out var fieldUsages) || fieldUsages.Length == 0) continue;
            var canReadForms = user.UserId is { } me && await permissions.HasPermissionAsync(me, Permissions.Forms.Read, ct);
            IReadOnlyList<FormCatalogFieldUsage>? exposedForms = canReadForms
                ? [.. fieldUsages.Take(FormCatalogLimits.MaxFieldUsages)]
                : null;
            return FormCatalogErrors.FieldInUse(field.Position, [FormCatalogErrors.FieldUsedByPresentation], exposedForms);
        }

        return Result.Success();
    }

    /// <summary>
    /// Las opciones por borrar que una opción de otro catálogo tiene como valor de un campo activo (129, E13) o que eligió una
    /// respuesta de un formulario (E14): no se borra ninguna, y el error nombra la primera en el orden del pedido, con
    /// <see cref="FormCatalogErrors.UsedByOptions"/> y <see cref="FormCatalogErrors.UsedByRecords"/>. Darla de baja no se frena: lo
    /// guardado que la nombra se conserva (lección 1).
    /// </summary>
    /// <param name="catalog">El catálogo, ya bloqueado.</param>
    /// <param name="ids">Las opciones por borrar, en el orden del pedido (<c>deleteItems.{i}</c>), todas de este catálogo.</param>
    /// <param name="ct">El token del pedido.</param>
    public async Task<Result> CheckRemovableAsync(FormCatalog catalog, IReadOnlyList<Guid> ids, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0 || catalog.Source != FormCatalogSource.Manual) return Result.Success();
        var usedByOptions = (await repository.ListItemsUsedByOptionsAsync(catalog.Id, ids, ct)).ToHashSet();
        var usedByRecords = (await formReader.ListCatalogItemsUsedByRecordsAsync(catalog.Id, ids, ct)).ToHashSet();
        for (var index = 0; index < ids.Count; index++)
        {
            var uses = new List<string>(2);
            if (usedByOptions.Contains(ids[index])) uses.Add(FormCatalogErrors.UsedByOptions);
            if (usedByRecords.Contains(ids[index])) uses.Add(FormCatalogErrors.UsedByRecords);
            if (uses.Count > 0) return FormCatalogErrors.ItemInUse(index, uses);
        }

        return Result.Success();
    }

    /// <summary>
    /// Dar de baja un catálogo que es la fuente de campos activos de otros catálogos o, desde la E16, de datos activos de las
    /// personas es <see cref="FormCatalogErrors.SourceInUse"/>: se corrige quitando esos campos o dando de baja esos datos, y no pone
    /// el editor en conflicto (lección 2). Uno que ya estaba dado de baja no se mira, así se puede seguir guardando.
    /// </summary>
    /// <param name="catalog">El catálogo, ya bloqueado, con el estado que tenía guardado.</param>
    /// <param name="ct">El token del pedido.</param>
    public async Task<Result> CheckDeactivationAsync(FormCatalog catalog, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        if (!catalog.IsActive || catalog.Source != FormCatalogSource.Manual) return Result.Success();
        return await repository.IsFieldSourceAsync(catalog.Id, ct) || await repository.IsPersonDataSourceAsync(catalog.Id, ct)
            ? FormCatalogErrors.SourceInUse
            : Result.Success();
    }
}

/// <summary>
/// Lo que deja cambiar los campos de un catálogo en un guardado: las identidades de los campos nuevos y los campos guardados que
/// cambiaron su tipo o su fuente (<see cref="FormCatalogFieldChange.Converts"/>), cuyos valores anteriores no valen como opción
/// guardada.
/// </summary>
internal sealed record FormCatalogFieldChangesResult(IReadOnlyList<FormCatalogFieldIdentity> Identities,
    IReadOnlySet<Guid> ConvertedFields)
{
    public static FormCatalogFieldChangesResult None { get; } = new([], new HashSet<Guid>());

    public override string ToString() => nameof(FormCatalogFieldChangesResult);
}
