using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence;

/// <summary>Recupera la transacción de lectura tras un fallo SQL. Sin transacción cada consulta ya es independiente.</summary>
internal sealed class ReadSavepoint(ApplicationDbContext context) : IReadSavepoint
{
    public async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        var transaction = context.Database.CurrentTransaction;
        if (transaction is null) return await read(cancellationToken);

        const string name = "optional_read";
        await transaction.CreateSavepointAsync(name, cancellationToken);
        T result;
        try
        {
            result = await read(cancellationToken);
        }
        catch
        {
            await transaction.RollbackToSavepointAsync(name, CancellationToken.None);
            await transaction.ReleaseSavepointAsync(name, CancellationToken.None);
            throw;
        }
        await transaction.ReleaseSavepointAsync(name, cancellationToken);
        return result;
    }
}
