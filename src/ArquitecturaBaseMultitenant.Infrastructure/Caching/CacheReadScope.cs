namespace ArquitecturaBaseMultitenant.Infrastructure.Caching;

/// <summary>
/// Marca los scopes hijos que abre <see cref="SharedCache"/> para consultar las generaciones vigentes o cargar un miss
/// desde PostgreSQL: <c>ApplicationDbContext</c> toma ahí el pool propio de lecturas de caché
/// (<see cref="Persistence.DatabaseConnections.Cache"/>) en lugar de <see cref="Persistence.DatabaseConnections.App"/>,
/// cortando la espera circular cuando las conexiones de la app están ocupadas por transacciones de <c>UnitOfWork</c> (ADR 0076 §6).
/// </summary>
internal static class CacheReadScope
{
    private static readonly AsyncLocal<int> Depth = new();

    internal static bool IsActive => Depth.Value > 0;

    internal static IDisposable Enter()
    {
        var previous = Depth.Value;
        Depth.Value = previous + 1;
        return new Lease(previous);
    }

    private sealed class Lease(int previous) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                Depth.Value = previous;
            }
        }
    }
}
