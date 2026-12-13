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
/// Al revés, <see cref="AddIfRolledBack"/> deja lo que se deshace afuera de la base si la transacción no se confirma, como
/// la marca del turno de una organización que se encoló adentro (KAN-706): un commit lo descarta.
/// </summary>
internal sealed partial class AfterCommitInterceptor(ILogger<AfterCommitInterceptor> logger) : DbTransactionInterceptor, IAfterCommit
{
    private readonly List<Func<CancellationToken, Task>> _pending = [];
    private readonly List<Func<CancellationToken, Task>> _undo = [];
    private bool _inTransaction;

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

    /// <summary>
    /// Deja <paramref name="action"/> para cuando la transacción en curso se deshaga o falle; un commit la descarta. Sin
    /// transacción abierta no queda nada pendiente: lo hecho afuera no lo deshace una transacción ajena que empiece después.
    /// </summary>
    internal void AddIfRolledBack(Func<CancellationToken, Task> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (_inTransaction) _undo.Add(action);
    }

    public override DbTransaction TransactionStarted(DbConnection connection, TransactionEndEventData eventData,
        DbTransaction result)
    {
        Start();
        return result;
    }

    public override ValueTask<DbTransaction> TransactionStartedAsync(DbConnection connection,
        TransactionEndEventData eventData, DbTransaction result, CancellationToken cancellationToken = default)
    {
        Start();
        return ValueTask.FromResult(result);
    }

    public override void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData) =>
        RunAsync(_pending, _undo, CancellationToken.None).GetAwaiter().GetResult();

    public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData,
        CancellationToken cancellationToken = default) => RunAsync(_pending, _undo, cancellationToken);

    // En el camino sincrónico de EF no se bloquea sobre una tarea: lo que se deshace afuera (soltar una marca) se larga sin
    // esperarlo. Las listas se vacían antes del primer await, así que una transacción nueva no ve lo de esta, y cada falla
    // queda en el log adentro de RunAsync.
    public override void TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData) =>
        _ = RunAsync(_undo, _pending, CancellationToken.None);

    // El token del pedido ya puede estar cancelado: lo que se deshace afuera se deshace igual.
    public override Task TransactionRolledBackAsync(DbTransaction transaction, TransactionEndEventData eventData,
        CancellationToken cancellationToken = default) => RunAsync(_undo, _pending, CancellationToken.None);

    public override void TransactionFailed(DbTransaction transaction, TransactionErrorEventData eventData) =>
        _ = RunAsync(_undo, _pending, CancellationToken.None);

    public override Task TransactionFailedAsync(DbTransaction transaction, TransactionErrorEventData eventData,
        CancellationToken cancellationToken = default) => RunAsync(_undo, _pending, CancellationToken.None);

    private void Start()
    {
        _pending.Clear();
        _undo.Clear();
        _inTransaction = true;
    }

    // Corre las acciones de run y descarta las de discard: el final de la transacción decide cuál de las dos listas corre.
    private async Task RunAsync(List<Func<CancellationToken, Task>> run, List<Func<CancellationToken, Task>> discard,
        CancellationToken cancellationToken)
    {
        _inTransaction = false;
        discard.Clear();
        Func<CancellationToken, Task>[] actions = [.. run];
        run.Clear();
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
