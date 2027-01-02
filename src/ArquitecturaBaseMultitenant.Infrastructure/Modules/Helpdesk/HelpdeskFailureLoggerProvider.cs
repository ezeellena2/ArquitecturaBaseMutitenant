using System.Data.Common;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>Solo metadatos del servidor. Organización nula significa Plataforma explícita. Sin ámbito se omite el origen.</summary>
internal sealed record HelpdeskFailureOrigin(Guid? OrganizationId, string? RouteTemplate);

/// <summary>Captura únicamente metadatos de fuentes conocidas de API y procesos de fondo.</summary>
internal sealed class HelpdeskFailureLoggerProvider(HelpdeskFailureQueue queue, TimeProvider time,
    IEnumerable<Type> sources, Func<HelpdeskFailureOrigin?> origin, IEnumerable<Type>? exceptionTypes = null) : ILoggerProvider
{
    // Solo categorías de tipos registrados. Una categoría construida con datos del pedido no es un lugar confiable.
    private readonly HashSet<string> categories = sources.Select(t => t.FullName).OfType<string>()
        .Where(name => !Excluded(name)).ToHashSet(StringComparer.Ordinal);

    // ExceptionLog escribe el nombre corto en el evento 103. Una coincidencia ambigua no acredita el tipo.
    private readonly Dictionary<string, Type> known = (exceptionTypes ?? []).Distinct()
        .Where(t => typeof(Exception).IsAssignableFrom(t))
        .GroupBy(t => t.Name, StringComparer.Ordinal).Where(group => group.Count() == 1)
        .ToDictionary(group => group.Key, group => group.Single(), StringComparer.Ordinal);

    public ILogger CreateLogger(string categoryName) => categories.Contains(categoryName)
        ? new Capture(categoryName, queue, time, origin, known)
        : NullLogger.Instance;

    public void Dispose() { }

    private static bool Excluded(string name) =>
        name.Contains(".Modules.Helpdesk.", StringComparison.Ordinal)
        || name.Contains(".Infrastructure.Messaging.", StringComparison.Ordinal)
        || name.Contains(".Infrastructure.Queues.", StringComparison.Ordinal)
        || name.Contains(".Infrastructure.BackgroundJobs.", StringComparison.Ordinal)
        || name.StartsWith("Microsoft.EntityFrameworkCore.", StringComparison.Ordinal)
        || name.StartsWith("Npgsql", StringComparison.Ordinal)
        || name.StartsWith("RabbitMQ.", StringComparison.Ordinal)
        || name.StartsWith("Hangfire.", StringComparison.Ordinal);

    private static bool Excluded(Type type) =>
        typeof(DbException).IsAssignableFrom(type) || typeof(OperationCanceledException).IsAssignableFrom(type)
        || typeof(AggregateException).IsAssignableFrom(type) || Excluded(type.FullName ?? string.Empty);

    private static bool Excluded(Exception? error)
    {
        // No recorrer sin límite una cadena de errores ni conservar una excepción agregada de origen incierto.
        for (var depth = 0; error is not null; depth++, error = error.InnerException)
        {
            if (depth >= 8 || Excluded(error.GetType())) return true;
        }
        return false;
    }

    /// <summary>Ignora el estado, el nombre del evento y el formateador, incluso si el origen es confiable.</summary>
    private sealed class Capture(string category, HelpdeskFailureQueue queue, TimeProvider time,
        Func<HelpdeskFailureOrigin?> origin, Dictionary<string, Type> known) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => !queue.Suppressed && logLevel is LogLevel.Error or LogLevel.Critical;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            try
            {
                using var suppression = queue.Suppress();
                if (Excluded(exception) || origin() is not { } source || source.OrganizationId == Guid.Empty) return;
                var type = exception?.GetType().FullName;
                if (exception is null && eventId.Id == 103 && eventId.Name == "LogFailure")
                {
                    // Un fragmento o una copia del mismo registro no acredita el origen de la falla.
                    if (state is not IReadOnlyList<KeyValuePair<string, object?>> fields
                        || fields.FirstOrDefault(pair => pair.Key == "ExceptionType").Value is not string name
                        || !known.TryGetValue(name, out var registered)
                        || !ExceptionLog.IsStandalone(state, registered) || Excluded(registered)) return;
                    type = registered.FullName;
                }
                var text = FormattableString.Invariant($"{category}|{eventId.Id}|{type}|{source.RouteTemplate}");
                var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
                queue.Write(new HelpdeskFailure(new(source.OrganizationId, fingerprint), time.GetUtcNow().UtcDateTime,
                    category, eventId.Id, type, Activity.Current?.TraceId.ToHexString()));
            }
            catch (Exception)
            {
                // La captura nunca puede interrumpir el pedido ni volver a entrar al registro de errores.
                queue.RecordDrop();
            }
        }
    }
}
