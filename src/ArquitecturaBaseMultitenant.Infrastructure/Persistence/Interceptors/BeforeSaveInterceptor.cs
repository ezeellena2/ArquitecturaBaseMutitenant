using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Interceptors;

/// <summary>
/// La base de los interceptores que solo corrigen las entradas rastreadas antes de guardar: lo hacen igual en
/// <c>SaveChanges</c> y en <c>SaveChangesAsync</c>, y cada uno escribe solo <see cref="BeforeSave"/>.
/// </summary>
internal abstract class BeforeSaveInterceptor : SaveChangesInterceptor
{
    public sealed override InterceptionResult<int> SavingChanges(DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        Run(eventData);
        return base.SavingChanges(eventData, result);
    }

    public sealed override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Run(eventData);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    /// <summary>Corrige las entradas del contexto que está por guardar.</summary>
    protected abstract void BeforeSave(DbContext context);

    private void Run(DbContextEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        if (eventData.Context is { } context)
        {
            BeforeSave(context);
        }
    }
}
