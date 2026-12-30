using System.Collections;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Common.Logging;

/// <summary>Conserva el diagnóstico técnico sin entregar mensajes, Data ni objetos de excepción al proveedor de logs.</summary>
public static partial class ExceptionLog
{
    /// <summary>Solo el estado del evento original acredita una falla aislada del tipo indicado.</summary>
    public static bool IsStandalone(object? state, Type exceptionType) =>
        state is StandaloneState original && original.Matches(exceptionType);

    public static void Write(ILogger logger, string operation, Exception exception) =>
        Write(logger, operation, exception, root: true);

    private static void Write(ILogger logger, string operation, Exception exception, bool root)
    {
        if (!logger.IsEnabled(LogLevel.Error)) return;
        var type = exception.GetType();
        var stack = exception.StackTrace ?? string.Empty;
        var standalone = root && exception is not AggregateException && exception.InnerException is null;
        LogFailure(standalone ? new StandaloneLogger(logger, type) : logger, operation, type.Name, stack);

        if (exception is AggregateException aggregate)
        {
            foreach (var inner in aggregate.InnerExceptions) Write(logger, operation, inner, root: false);
        }
        else if (exception.InnerException is { } inner) Write(logger, operation, inner, root: false);
    }

    [LoggerMessage(EventId = 103, Level = LogLevel.Error, Message = "Failed {Operation}: {ExceptionType}\n{StackTrace}")]
    private static partial void LogFailure(ILogger logger, string operation, string exceptionType, string stackTrace);

    /// <summary>Decora el estado generado por LoggerMessage para esta llamada y conserva su formateador original.</summary>
    private sealed class StandaloneLogger(ILogger target, Type exceptionType) : ILogger
    {
        public bool IsEnabled(LogLevel logLevel) => target.IsEnabled(logLevel);
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => target.BeginScope(state);

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (state is IReadOnlyList<KeyValuePair<string, object?>> fields)
            {
                var original = new StandaloneState(fields, exceptionType);
                target.Log(logLevel, eventId, original, exception, (_, error) => formatter(state, error));
            }
            else
            {
                target.Log(logLevel, eventId, state, exception, formatter);
            }
        }
    }

    /// <summary>Conserva los campos originales. La referencia al tipo no se enumera ni se imprime.</summary>
    private sealed class StandaloneState(IReadOnlyList<KeyValuePair<string, object?>> fields, Type exceptionType)
        : IReadOnlyList<KeyValuePair<string, object?>>
    {
        internal bool Matches(Type type) => exceptionType == type;
        public int Count => fields.Count;
        public KeyValuePair<string, object?> this[int index] => fields[index];
        public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() => fields.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        public override string ToString() => fields.ToString() ?? string.Empty;
    }
}
