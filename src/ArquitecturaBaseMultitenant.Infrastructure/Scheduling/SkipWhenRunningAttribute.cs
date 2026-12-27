using Hangfire.Common;
using Hangfire.Server;
using Hangfire.States;
using Hangfire.Storage;

namespace ArquitecturaBaseMultitenant.Infrastructure.Scheduling;

/// <summary>
/// Toma sin espera el lock <c>scheduled-job:&lt;id&gt;</c> de <see cref="ScheduledJobLocks"/> antes de correr un trabajo
/// recurrente y sanea cualquier falla al abrir la conexión del lock. Si otra ejecución del mismo id sigue en curso en
/// cualquier copia, marca <see cref="PerformingContext.Canceled"/> para saltearla sin fallar ni bloquear el worker
/// (ADR 0076 §5). Además fija vencimiento a las corridas que terminan en <see cref="FailedState"/> para que las tablas de
/// Hangfire no crezcan sin límite con el tablero en modo de solo lectura (ADR 0076 §7).
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class SkipWhenRunningAttribute : JobFilterAttribute, IServerFilter, IElectStateFilter, IApplyStateFilter
{
    private const string LockHandleKey = "ArquitecturaBaseMultitenant.ScheduledJobLock";
    private static readonly TimeSpan DefaultFailedRetention = TimeSpan.FromDays(14);

    public SkipWhenRunningAttribute()
    {
        // Corre después de AutomaticRetryAttribute (Order = 20) para envolver el FailedState definitivo como estado final con vencimiento.
        Order = 100;
    }

    public void OnPerforming(PerformingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

#pragma warning disable RS0030 // PerformingContext.BackgroundJob es la instancia entregada al filtro de servidor, no la API estática.
        var args = context.BackgroundJob?.Job?.Args;
#pragma warning restore RS0030
        if (args is not { Count: > 0 } || args[0] is not string jobId || string.IsNullOrWhiteSpace(jobId))
        {
            throw new InvalidOperationException("SkipWhenRunningAttribute requires the scheduled job id as the first argument.");
        }

        if (context.Storage is not ScheduledJobStorage storage)
        {
            throw new InvalidOperationException("SkipWhenRunningAttribute requires the ScheduledJobStorage of SchedulingRegistration.");
        }

        IDisposable? handle;
        try
        {
            handle = storage.Locks.TryAcquire(jobId, recordOverlap: true);
        }
        catch (Exception exception) when (exception is not ScheduledJobFailedException)
        {
            throw new ScheduledJobFailedException(jobId, exception.GetType().Name);
        }

        if (handle is not null)
        {
            context.Items[LockHandleKey] = handle;
            return;
        }

        context.Canceled = true;
    }

    public void OnPerformed(PerformedContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Items.TryGetValue(LockHandleKey, out var item) && item is IDisposable handle)
        {
            context.Items.Remove(LockHandleKey);
            handle.Dispose();
        }
    }

    public void OnStateElection(ElectStateContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // En Hangfire, FailedState.IsFinal es false, así que StateMachine llama PersistJob (expireat = NULL) después de
        // OnStateApplied. Conservar el nombre "Failed" y sus datos con IsFinal = true mantiene la corrida en la pestaña
        // Failed de /ops/hangfire y deja que StateMachine aplique JobExpirationTimeout.
        if (context.CandidateState is FailedState failed)
        {
            context.CandidateState = new ExpiringFailedState(failed);
        }
    }

    public void OnStateApplied(ApplyStateContext context, IWriteOnlyTransaction transaction)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(transaction);

        if (!string.Equals(context.NewState.Name, FailedState.StateName, StringComparison.Ordinal))
        {
            return;
        }

        var retention = context.Storage is ScheduledJobStorage storage && storage.FailedRetention > TimeSpan.Zero
            ? storage.FailedRetention
            : DefaultFailedRetention;

        context.JobExpirationTimeout = retention;
        if (transaction is JobStorageTransaction storageTransaction)
        {
            storageTransaction.ExpireSet("failed", retention);
        }
    }

    public void OnStateUnapplied(ApplyStateContext context, IWriteOnlyTransaction transaction)
    {
    }

    private sealed class ExpiringFailedState(FailedState inner) : IState
    {
        public string Name => FailedState.StateName;

        public string? Reason => inner.Reason;

        public bool IsFinal => true;

        public bool IgnoreJobLoadException => inner.IgnoreJobLoadException;

        public Dictionary<string, string> SerializeData() => inner.SerializeData();
    }
}
