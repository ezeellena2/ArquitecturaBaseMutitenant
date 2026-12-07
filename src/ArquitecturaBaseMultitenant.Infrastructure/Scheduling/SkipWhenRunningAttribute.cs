using Hangfire.Common;
using Hangfire.Server;

namespace ArquitecturaBaseMultitenant.Infrastructure.Scheduling;

/// <summary>
/// Toma sin espera el lock <c>scheduled-job:&lt;id&gt;</c> de <see cref="ScheduledJobLocks"/> antes de correr un trabajo
/// recurrente. Si otra ejecución del mismo id sigue en curso en cualquier copia, marca <see cref="PerformingContext.Canceled"/>
/// para saltearla sin fallar ni bloquear el worker (ADR 0076 §5). No usa el lock distribuido de Hangfire, que vence a los
/// 10 minutos sin renovarse y ocupa una conexión de su pool mientras dura el trabajo.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class SkipWhenRunningAttribute : JobFilterAttribute, IServerFilter
{
    private const string LockHandleKey = "ArquitecturaBaseMultitenant.ScheduledJobLock";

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

        if (storage.Locks.TryAcquire(jobId) is { } handle)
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
}
