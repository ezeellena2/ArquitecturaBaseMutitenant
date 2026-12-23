using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Retention;

/// <summary>Resultado de una pasada secuencial. Cada fila conserva su propia transacción y su reintento por antigüedad.</summary>
internal sealed partial class AssistantRetentionProgress(ILogger logger, string job)
{
    private int _failures;
    public int Cleared { get; set; }
    public int Skipped { get; set; }
    public bool Completed { get; set; }

    public async Task<TResult?> TryAsync<TResult>(Func<Task<TResult>> work, CancellationToken ct) where TResult : Result
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            var result = await work();
            if (result.IsSuccess) return result;
            _failures++;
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
        _failures++;
        ExceptionLog.Write(logger, job, exception);
    }

    public int Finish()
    {
        if (!Completed || _failures > 0 || Skipped > 0)
            LogPartial(logger, job, Cleared, Skipped, _failures, !Completed);
        return Cleared;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Assistant retention {Job} failed: {Code}")]
    private static partial void LogFailure(ILogger logger, string job, string code);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Assistant retention {Job} partial. Cleared {Cleared}, skipped {Skipped}, failures {Failures}, budget exhausted {Exhausted}")]
    private static partial void LogPartial(ILogger logger, string job, int cleared, int skipped, int failures, bool exhausted);
}
