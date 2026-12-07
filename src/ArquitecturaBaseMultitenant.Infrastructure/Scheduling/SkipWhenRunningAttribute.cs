using Hangfire.Common;
using Hangfire.Server;
using Hangfire.Storage;

namespace ArquitecturaBaseMultitenant.Infrastructure.Scheduling;

/// <summary>
/// Toma sin espera el lock distribuido <c>scheduled-job:&lt;id&gt;</c> en Hangfire antes de correr un trabajo recurrente.
/// Si otra ejecución del mismo id sigue en curso en cualquier copia, marca <see cref="PerformingContext.Canceled"/> para
/// saltearla sin fallar ni bloquear el worker (ADR 0076 §5).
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

        try
        {
            var handle = context.Connection.AcquireDistributedLock($"scheduled-job:{jobId}", TimeSpan.Zero);
            context.Items[LockHandleKey] = handle;
        }
        catch (DistributedLockTimeoutException)
        {
            context.Canceled = true;
        }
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
