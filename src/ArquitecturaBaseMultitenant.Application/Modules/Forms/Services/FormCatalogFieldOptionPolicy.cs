using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Si cada valor de un campo «De un catálogo» que se va a guardar sirve (E13), sin escribir: el que ya estaba guardado se conserva
/// aunque su opción esté dada de baja (lección 1), y uno nuevo tiene que ser una opción activa de la fuente de su campo. Solo lee, de
/// a mil opciones por fuente y sin los valores de sus propios campos, así la usa también la acción del asistente (ADR 0068 §5).
/// </summary>
internal sealed class FormCatalogFieldOptionPolicy(IFormCatalogReader catalogs)
{
    /// <summary>Las opciones de una fuente que se leen por consulta.</summary>
    private const int OptionsPerRead = 1_000;

    /// <summary>Si cada valor sirve, en el mismo orden. Las opciones se leen de una vez por fuente.</summary>
    public async Task<IReadOnlyList<bool>> CheckAsync(IReadOnlyList<FormCatalogFieldOptionValue> values, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(values);
        var accepted = new bool[values.Count];
        var pending = new List<int>();
        for (var index = 0; index < values.Count; index++)
        {
            var value = values[index];
            if (value.Field.Type != FormCatalogFieldType.Catalog || value.Field.SourceCatalogId is null)
                throw new InvalidOperationException("The field doesn't take its values from a catalog.");
            if (value.OptionId == value.StoredOptionId) accepted[index] = true;
            else pending.Add(index);
        }

        foreach (var source in pending.GroupBy(index => values[index].Field.SourceCatalogId!.Value))
        {
            var active = new HashSet<Guid>();
            foreach (var ids in source.Select(index => values[index].OptionId).Distinct().Chunk(OptionsPerRead))
                active.UnionWith((await catalogs.ListOptionsByIdsAsync(source.Key, ids, ct)).Where(option => option.IsActive).Select(option => option.Id));
            foreach (var index in source) accepted[index] = active.Contains(values[index].OptionId);
        }

        return accepted;
    }
}

/// <summary>
/// Un valor de «De un catálogo» que se va a guardar: la opción que nombra y la que tenía guardada esa opción en ese campo, si tenía.
/// </summary>
internal sealed record FormCatalogFieldOptionValue(FormCatalogField Field, Guid OptionId, Guid? StoredOptionId);
