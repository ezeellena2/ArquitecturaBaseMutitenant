using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Reglas puras compartidas sobre el conjunto de opciones de un catálogo a mano: el tope de 10.000 opciones y el código único
/// sin distinguir mayúsculas. La comparten el guardado desde pantalla (<see cref="FormCatalogPositionGuard"/>), la acción del
/// asistente (<see cref="FormCatalogActionSource"/>) y la importación (<see cref="FormCatalogImportService"/>); cada llamador
/// lee las opciones existentes con su propio repositorio o lector.
/// </summary>
internal static class FormCatalogItemsPolicy
{
    /// <summary>El tope de opciones de un catálogo, activas y dadas de baja, descontando las borradas y sumando las nuevas.</summary>
    public static Result CheckCapacity(int currentTotal, int removed, int created) =>
        (long)currentTotal - removed + created > FormCatalogLimits.MaxItems
            ? FormCatalogErrors.TooManyItems
            : Result.Success();

    /// <summary>
    /// Comprueba que ningún código propuesto choque con otra opción que sigue guardada ni con otra fila del mismo pedido.
    /// Las opciones borradas y las opciones que se editan en el mismo pedido liberan su código previo, permitiendo intercambios.
    /// </summary>
    public static FormCatalogCodeConflict? FindDuplicateCode(
        IReadOnlyList<FormCatalogCodeProposal> proposed,
        IReadOnlyCollection<Guid> removedIds,
        IReadOnlyCollection<FormCatalogExistingCode> existing)
    {
        ArgumentNullException.ThrowIfNull(proposed);
        ArgumentNullException.ThrowIfNull(removedIds);
        ArgumentNullException.ThrowIfNull(existing);
        if (proposed.Count == 0) return null;

        var released = new HashSet<Guid>(removedIds);
        foreach (var entry in proposed)
            if (entry.ItemId is { } id) released.Add(id);

        var taken = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var holder in existing)
            if (!released.Contains(holder.Id))
                taken.TryAdd(holder.CodeNormalized, holder.Position);

        foreach (var entry in proposed)
        {
            if (taken.TryGetValue(entry.CodeNormalized, out var existingPosition))
                return new FormCatalogCodeConflict(entry.Index, existingPosition);
            taken[entry.CodeNormalized] = entry.Position;
        }

        return null;
    }
}

internal readonly record struct FormCatalogCodeProposal(int Index, Guid? ItemId, string CodeNormalized, int Position);

internal readonly record struct FormCatalogExistingCode(Guid Id, string CodeNormalized, int Position);

internal readonly record struct FormCatalogCodeConflict(int Index, int ExistingPosition);
