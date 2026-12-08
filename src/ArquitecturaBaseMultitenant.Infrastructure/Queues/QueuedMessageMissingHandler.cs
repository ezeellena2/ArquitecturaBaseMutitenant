using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Configuration.Background;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Wolverine;
using Wolverine.Runtime;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>
/// Manejador de mensajes desconocidos durante despliegues con dos versiones convivientes (ADR 0060 y 0076 §8): cuando
/// una copia vieja recibe un tipo nuevo que no conoce, lo vuelve a agendar cada <c>UnknownMessageRetrySeconds</c>
/// (5 min por defecto) hasta <c>UnknownMessageMaxAgeSeconds</c> (1 h por defecto) y recién entonces lo envía saneado a
/// la cola de muertos.
/// </summary>
internal sealed partial class QueuedMessageMissingHandler(
    TimeProvider clock,
    IOptions<QueueOptions> options,
    ILogger<QueuedMessageMissingHandler> logger) : IMissingHandler
{
    private const string FirstSeenHeaderKey = "mt-first-unknown-utc";

    public async ValueTask HandleAsync(IEnvelopeLifecycle context, IWolverineRuntime root)
    {
        ArgumentNullException.ThrowIfNull(context);
        _ = root;

        if (context.Envelope is not { } envelope)
        {
            return;
        }

        var messageType = string.IsNullOrWhiteSpace(envelope.MessageType) ? "unknown" : envelope.MessageType;
        var now = clock.GetUtcNow();
        var firstSeen = ResolveFirstSeenUtc(envelope, now);

        var maxAge = TimeSpan.FromSeconds(options.Value.UnknownMessageMaxAgeSeconds);
        var retrySeconds = options.Value.UnknownMessageRetrySeconds;
        var elapsed = now - firstSeen;

        if (elapsed < maxAge)
        {
            LogUnknownMessageRescheduled(logger, messageType, envelope.Id, retrySeconds);
            await context.ReScheduleAsync(now.AddSeconds(retrySeconds));
            return;
        }

        LogUnknownMessageDeadLettered(logger, messageType, envelope.Id);
        await context.MoveToDeadLetterQueueAsync(new QueuedMessageFailedException(messageType, "UnknownMessageType"));
    }

    private static DateTimeOffset ResolveFirstSeenUtc(Envelope envelope, DateTimeOffset now)
    {
        // La cabecera guarda milisegundos Unix con el formateador técnico invariante: es un valor de transporte, no texto para leer.
        if (envelope.TryGetHeader(FirstSeenHeaderKey, out var rawHeader)
            && long.TryParse(rawHeader, NumberStyles.Integer, CultureInfo.InvariantCulture, out var firstSeenUnixMs)
            && firstSeenUnixMs >= 0
            && firstSeenUnixMs <= now.ToUnixTimeMilliseconds())
        {
            return DateTimeOffset.FromUnixTimeMilliseconds(firstSeenUnixMs);
        }

        // Sin cabecera previa, el plazo de convivencia arranca en este primer contacto de la copia vieja con el sobre (y no en
        // SentAt, que en mensajes diferidos con ScheduleDelay ya lleva consumida la espera antes de vencer).
        var firstSeen = now;
        envelope.Headers[FirstSeenHeaderKey] = VersionWireFormatter.Format(firstSeen.ToUnixTimeMilliseconds());
        return firstSeen;
    }

    [LoggerMessage(
        EventId = 7110,
        Level = LogLevel.Warning,
        Message = "Unknown queued message type '{MessageIdentity}' (EnvelopeId={EnvelopeId}) rescheduled for {RetrySeconds}s.")]
    private static partial void LogUnknownMessageRescheduled(
        ILogger logger,
        string messageIdentity,
        Guid envelopeId,
        int retrySeconds);

    [LoggerMessage(
        EventId = 7111,
        Level = LogLevel.Error,
        Message = "Unknown queued message type '{MessageIdentity}' (EnvelopeId={EnvelopeId}) exceeded max age and moved to dead-letter queue.")]
    private static partial void LogUnknownMessageDeadLettered(
        ILogger logger,
        string messageIdentity,
        Guid envelopeId);
}
