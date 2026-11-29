using System.Data.Common;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Interceptors;

/// <summary>
/// Corre lo que dejó <see cref="IAfterCommit"/> recién cuando se confirma la transacción del scope, como
/// <c>CacheGenerationInterceptor</c> con la caché: un rollback o una falla lo descartan, y una transacción nueva empieza sin
/// pendientes de otra que no terminó. Lo confirmado no se deshace: una acción que falla queda en el log y las demás siguen,
/// porque una excepción acá saldría del commit y la unidad de trabajo intentaría deshacer una transacción ya confirmada.
/// </summary>
internal sealed partial class AfterCommitInterceptor(ILogger<AfterCommitInterceptor> logger) : DbTransactionInterceptor, IAfterCommit
{
    private readonly List<Func<CancellationToken, Task>> _pending = [];

    public void Add(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        _pending.Add(_ =>
        {
            action();
            return Task.CompletedTask;
        });
    }

    public void Add(Func<CancellationToken, Task> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        _pending.Add(action);
    }

    public override DbTransaction TransactionStarted(DbConnection connection, TransactionEndEventData eventData,
        DbTransaction result)
    {
        _pending.Clear();
        return result;
    }

    public override ValueTask<DbTransaction> TransactionStartedAsync(DbConnection connection,
        TransactionEndEventData eventData, DbTransaction result, CancellationToken cancellationToken = default)
    {
        _pending.Clear();
        return ValueTask.FromResult(result);
    }

    public override void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData) =>
        RunAsync(CancellationToken.None).GetAwaiter().GetResult();

    public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData,
        CancellationToken cancellationToken = default) => RunAsync(cancellationToken);

    public override void TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData) =>
        _pending.Clear();

    public override Task TransactionRolledBackAsync(DbTransaction transaction, TransactionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        _pending.Clear();
        return Task.CompletedTask;
    }

    public override void TransactionFailed(DbTransaction transaction, TransactionErrorEventData eventData) =>
        _pending.Clear();

    public override Task TransactionFailedAsync(DbTransaction transaction, TransactionErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        _pending.Clear();
        return Task.CompletedTask;
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        Func<CancellationToken, Task>[] actions = [.. _pending];
        _pending.Clear();
        foreach (var action in actions)
        {
            try
            {
                await action(cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // El pedido se cortó después del commit: lo que quedaba se saltea sin error, y lo guardado queda.
            }
            catch (Exception exception)
            {
                LogActionFailed(logger);
                ExceptionLog.Write(logger, nameof(AfterCommitInterceptor), exception);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "An after-commit action failed; the transaction stays committed")]
    private static partial void LogActionFailed(ILogger logger);
}
