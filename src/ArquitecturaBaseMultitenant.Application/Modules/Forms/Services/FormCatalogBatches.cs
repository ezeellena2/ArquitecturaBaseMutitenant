using System.Runtime.CompilerServices;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Recorrido por cursor posicional (<c>afterPosition</c>) sobre lotes de opciones de un catálogo de Forms. Evita repetir el
/// bucle <c>after = batch[^1].Position</c> en importación, cambios de campos y presentación.
/// </summary>
internal static class FormCatalogBatches
{
    public static async IAsyncEnumerable<IReadOnlyList<T>> StreamAsync<T>(
        int batchSize,
        Func<int?, int, CancellationToken, Task<IReadOnlyList<T>>> readBatch,
        Func<T, int> positionOf,
        [EnumeratorCancellation] CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(batchSize, 1);
        ArgumentNullException.ThrowIfNull(readBatch);
        ArgumentNullException.ThrowIfNull(positionOf);

        int? after = null;
        while (true)
        {
            var batch = await readBatch(after, batchSize, ct);
            if (batch.Count > 0) yield return batch;
            if (batch.Count < batchSize) yield break;
            after = positionOf(batch[^1]);
        }
    }

    public static async Task<List<T>> ReadAllAsync<T>(
        int batchSize,
        Func<int?, int, CancellationToken, Task<IReadOnlyList<T>>> readBatch,
        Func<T, int> positionOf,
        CancellationToken ct)
    {
        var all = new List<T>();
        await foreach (var batch in StreamAsync(batchSize, readBatch, positionOf, ct))
            all.AddRange(batch);
        return all;
    }
}
