using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

// Incluye los contextos secundarios que abre SharedCache al leer las generaciones y cargar los datos.
internal sealed class CacheReads : DbCommandInterceptor
{
    private int _count;
    private int _generations;
    internal int Count => Volatile.Read(ref _count);
    internal int Generations => Volatile.Read(ref _generations);

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _count);
        if (command.CommandText.Contains("CacheTagVersions", StringComparison.Ordinal))
            Interlocked.Increment(ref _generations);
        return ValueTask.FromResult(result);
    }
}
