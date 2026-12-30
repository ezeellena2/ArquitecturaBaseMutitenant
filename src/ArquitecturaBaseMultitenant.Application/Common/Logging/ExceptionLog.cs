using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Common.Logging;

/// <summary>Conserva el diagnóstico técnico sin entregar mensajes, Data ni objetos de excepción al proveedor de logs.</summary>
public static partial class ExceptionLog
{
    // ILogger.Log entrega el evento en forma síncrona. La marca no debe fluir a tareas iniciadas por un proveedor.
    [ThreadStatic]
    private static Type? _standaloneType;

    /// <summary>Indica si el 103 en emisión representa por sí solo la falla completa del tipo indicado.</summary>
    public static bool IsStandalone(Type exceptionType) => _standaloneType is { } type && type == exceptionType;

    public static void Write(ILogger logger, string operation, Exception exception) =>
        Write(logger, operation, exception, root: true);

    private static void Write(ILogger logger, string operation, Exception exception, bool root)
    {
        if (!logger.IsEnabled(LogLevel.Error)) return;
        var type = exception.GetType();
        var stack = exception.StackTrace ?? string.Empty;
        var previous = _standaloneType;
        try
        {
            _standaloneType = root && exception is not AggregateException && exception.InnerException is null ? type : null;
            LogFailure(logger, operation, type.Name, stack);
        }
        finally
        {
            _standaloneType = previous;
        }

        if (exception is AggregateException aggregate)
        {
            foreach (var inner in aggregate.InnerExceptions) Write(logger, operation, inner, root: false);
        }
        else if (exception.InnerException is { } inner) Write(logger, operation, inner, root: false);
    }

    [LoggerMessage(EventId = 103, Level = LogLevel.Error, Message = "Failed {Operation}: {ExceptionType}\n{StackTrace}")]
    private static partial void LogFailure(ILogger logger, string operation, string exceptionType, string stackTrace);
}
