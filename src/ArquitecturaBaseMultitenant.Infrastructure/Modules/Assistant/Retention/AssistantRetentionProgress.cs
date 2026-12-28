using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Retention;

/// <summary>Resultado de una pasada, que puede limpiar varios alcances a la vez. Cada fila conserva su propia transacción y su reintento por antigüedad.</summary>
internal sealed partial class AssistantRetentionProgress(ILogger logger, string job)
{
    private int _failures;
    private int _cleared;
    private int _skipped;
    public bool Completed { get; set; }

    public void AddCleared(int count) => Interlocked.Add(ref _cleared, count);

    public void AddSkipped(int count) => Interlocked.Add(ref _skipped, count);

    public async Task<TResult?> TryAsync<TResult>(Func<Task<TResult>> work, CancellationToken ct) where TResult : Result
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            var result = await work();
            if (result.IsSuccess) return result;
            Interlocked.Increment(ref _failures);
            LogFailure(logger, job, result.Error.Code);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Fail(exception);
        }
        return null;
    }

    public void Fail(Exception exception)
    {
        Interlocked.Increment(ref _failures);
        ExceptionLog.Write(logger, job, exception);
    }

    public ScheduledJobResult Finish()
    {
        if (!Completed || _failures > 0 || _skipped > 0)
            LogPartial(logger, job, _cleared, _skipped, _failures, !Completed);
        return CleanupProgress.Result(_failures, !Completed, _cleared, retained: _skipped > 0);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Assistant retention {Job} failed: {Code}")]
    private static partial void LogFailure(ILogger logger, string job, string code);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Assistant retention {Job} partial. Cleared {Cleared}, skipped {Skipped}, failures {Failures}, budget exhausted {Exhausted}")]
    private static partial void LogPartial(ILogger logger, string job, int cleared, int skipped, int failures, bool exhausted);
}
