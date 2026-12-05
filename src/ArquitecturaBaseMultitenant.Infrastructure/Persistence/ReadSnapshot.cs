using System.Data;
using System.Data.Common;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence;

/// <summary>
/// La foto de <see cref="IReadSnapshot"/> sobre el contexto del pedido: los readers del mismo alcance leen dentro de esta
/// transacción. <c>SET TRANSACTION READ ONLY</c> va antes de la primera lectura, que es la que fija la foto, y la organización
/// se fija como en <see cref="UnitOfWork"/>.
/// </summary>
internal sealed partial class ReadSnapshot(ApplicationDbContext dbContext, ITenantContext tenantContext,
    ILogger<ReadSnapshot> logger) : IReadSnapshot
{
    public async Task<TResult> RunAsync<TResult>(Func<CancellationToken, Task<TResult>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        if (dbContext.Database.CurrentTransaction is not null)
            throw new InvalidOperationException("A read snapshot cannot run inside another transaction.");

        var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        try
        {
            await dbContext.Database.ExecuteSqlAsync($"SET TRANSACTION READ ONLY", cancellationToken);
            var tenantId = tenantContext.TenantId?.ToString("D") ?? string.Empty;
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT set_config('app.tenant_id', {tenantId}, true)", cancellationToken);
            return await work(cancellationToken);
        }
        finally
        {
            try
            {
                // El token del pedido ya puede estar cancelado: la transacción se cierra igual.
                await transaction.RollbackAsync(CancellationToken.None);
            }
            catch (Exception exception) when (exception is DbException or InvalidOperationException)
            {
                LogRollbackFailed(logger, exception.GetType().Name);
            }
            finally
            {
                await transaction.DisposeAsync();
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rolling back a read snapshot failed with {ExceptionType}")]
    private static partial void LogRollbackFailed(ILogger logger, string exceptionType);
}
