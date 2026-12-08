using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Common.Logging;

/// <summary>Envuelve cada caso de uso con logs de inicio, resultado y duración; registra códigos y tipos de excepción sin volcar datos de la petición.</summary>
public static partial class OperationLog
{
    public static Task<Result<T>> RunAsync<T>(ILogger logger, TimeProvider timeProvider,
        string operation, Func<Task<Result<T>>> work) => RunCoreAsync(logger, timeProvider, operation, work, logInformation: true);

    public static Task<Result> RunAsync(ILogger logger, TimeProvider timeProvider,
        string operation, Func<Task<Result>> work) => RunCoreAsync(logger, timeProvider, operation, work, logInformation: true);

    /// <summary>
    /// Variante liviana para caminos calientes por pedido o trama (<c>ADR 0077 §1</c>, <c>KAN-455</c> y <c>KAN-470</c>):
    /// omite los logs <see cref="LogLevel.Information"/> de inicio y éxito, conservando fallas de negocio y excepciones saneadas.
    /// </summary>
    public static Task<Result<T>> RunQuietAsync<T>(ILogger logger, TimeProvider timeProvider,
        string operation, Func<Task<Result<T>>> work) => RunCoreAsync(logger, timeProvider, operation, work, logInformation: false);

    public static Task<Result> RunQuietAsync(ILogger logger, TimeProvider timeProvider,
        string operation, Func<Task<Result>> work) => RunCoreAsync(logger, timeProvider, operation, work, logInformation: false);

    /// <summary>
    /// Lo mismo para un contrato que devuelve un valor sin <see cref="Result"/>, como un chequeo de permisos: registra
    /// inicio, duración y el tipo de excepción, sin volcar el valor.
    /// </summary>
    public static Task<T> RunValueAsync<T>(ILogger logger, TimeProvider timeProvider,
        string operation, Func<Task<T>> work) => RunValueCoreAsync(logger, timeProvider, operation, work, logInformation: true);

    /// <summary>Variante liviana de <see cref="RunValueAsync{T}"/> sin logs <see cref="LogLevel.Information"/> en caminos calientes.</summary>
    public static Task<T> RunQuietValueAsync<T>(ILogger logger, TimeProvider timeProvider,
        string operation, Func<Task<T>> work) => RunValueCoreAsync(logger, timeProvider, operation, work, logInformation: false);

    private static async Task<T> RunValueCoreAsync<T>(ILogger logger, TimeProvider timeProvider,
        string operation, Func<Task<T>> work, bool logInformation)
    {
        ArgumentNullException.ThrowIfNull(work);
        T? value = default;
        await RunCoreAsync(logger, timeProvider, operation, async () =>
        {
            value = await work();
            return Result.Success();
        }, logInformation);
        return value!;
    }

    private static async Task<TResult> RunCoreAsync<TResult>(ILogger logger, TimeProvider timeProvider,
        string operation, Func<Task<TResult>> work, bool logInformation) where TResult : Result
    {
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        ArgumentNullException.ThrowIfNull(work);

        long startedAt = 0;
        if (logInformation)
        {
            startedAt = timeProvider.GetTimestamp();
            LogHandling(logger, operation);
        }

        try
        {
            var result = await work();
            if (result.IsFailure)
            {
                LogFailed(logger, operation, result.Error.Code);
            }
            else if (logInformation && logger.IsEnabled(LogLevel.Information))
            {
                var elapsedMilliseconds = timeProvider.GetElapsedTime(startedAt).TotalMilliseconds;
                LogHandled(logger, operation, elapsedMilliseconds);
            }

            return result;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            ExceptionLog.Write(logger, operation, exception);

            throw;
        }
    }

    [LoggerMessage(EventId = 100, Level = LogLevel.Information, Message = "Handling {Operation}")]
    private static partial void LogHandling(ILogger logger, string operation);

    [LoggerMessage(EventId = 101, Level = LogLevel.Information,
        Message = "Handled {Operation} in {ElapsedMilliseconds} ms")]
    private static partial void LogHandled(ILogger logger, string operation, double elapsedMilliseconds);

    [LoggerMessage(EventId = 102, Level = LogLevel.Warning, Message = "Failed {Operation}: {ErrorCode}")]
    private static partial void LogFailed(ILogger logger, string operation, string errorCode);
}
