using System.Net;
using System.Net.Http.Headers;
using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;

/// <summary>
/// ADR 0064 §7 (B13): traduce lo que entrega <see cref="AssistantChatClient"/> (un pedido fallido con su estado HTTP o la falla de
/// su transporte) al código de la falla. Nunca por el cuerpo del proveedor, que no se lee ni se registra, y decide el reintento
/// corto acotado ante 429 antes de emitir texto (KAN-120).
/// </summary>
internal static class AssistantProviderFailureClassifier
{
    private const string RetryAfterDataKey = "Assistant.Provider.RetryAfter";
    internal const int MaxRateLimitRetries = 1;
    internal static readonly TimeSpan DefaultRateLimitRetryDelay = TimeSpan.FromMilliseconds(500);
    internal static readonly TimeSpan MaxRateLimitRetryAfter = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Con estado, por el estado. Sin estado, lo que no salió (el nombre sin resolver, la conexión rechazada, el TLS o los 10 s de
    /// conexión) no se mandó: no disponible. Lo demás (la espera vencida, la respuesta cortada o ilegible) pudo empezar a generar:
    /// incierto.
    /// </summary>
    public static string Classify(HttpRequestException failure) => failure switch
    {
        { StatusCode: { } status } => FromStatus(status),
        { HttpRequestError: HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError or HttpRequestError.SecureConnectionError }
            => AssistantErrors.ProviderUnavailableCode,
        _ => AssistantErrors.ProviderUncertainCode,
    };

    /// <summary>
    /// La clave (401, 403), el cupo o el límite de la cuenta del proveedor (402, 429) y el modelo, el archivo o el pedido (400, 404)
    /// tienen su código; el resto de los 4xx (y una redirección que no se sigue) es un rechazo, y un 5xx es incierto porque la
    /// generación pudo empezar.
    /// </summary>
    public static string FromStatus(HttpStatusCode status) => (int)status switch
    {
        401 or 403 => AssistantErrors.ProviderCredentialRejectedCode,
        402 or 429 => AssistantErrors.ProviderLimitedCode,
        400 or 404 => AssistantErrors.ProviderModelRejectedCode,
        >= 500 => AssistantErrors.ProviderUncertainCode,
        _ => AssistantErrors.ProviderRejectedCode,
    };

    internal static TimeSpan? ReadRetryAfter(RetryConditionHeaderValue? header, DateTimeOffset now)
    {
        if (header is null) return null;
        if (header.Delta is { } delta) return delta < TimeSpan.Zero ? TimeSpan.Zero : delta;
        if (header.Date is { } date)
        {
            var remaining = date - now;
            return remaining < TimeSpan.Zero ? TimeSpan.Zero : remaining;
        }
        return null;
    }

    internal static void SetRetryAfter(HttpRequestException failure, TimeSpan delay) =>
        failure.Data[RetryAfterDataKey] = delay < TimeSpan.Zero ? TimeSpan.Zero : delay;

    internal static TimeSpan? GetRetryAfter(HttpRequestException failure) =>
        failure.Data.Contains(RetryAfterDataKey) && failure.Data[RetryAfterDataKey] is TimeSpan delay ? delay : null;

    internal static bool TryGetRetryDelay(HttpRequestException failure, int retriesSoFar, bool emittedText,
        TimeSpan? remainingDeadline, out TimeSpan delay)
    {
        delay = TimeSpan.Zero;
        if (emittedText || retriesSoFar >= MaxRateLimitRetries || failure.StatusCode != HttpStatusCode.TooManyRequests)
            return false;

        if (GetRetryAfter(failure) is { } requested)
        {
            if (requested > MaxRateLimitRetryAfter) return false;
            delay = requested < TimeSpan.Zero ? TimeSpan.Zero : requested;
        }
        else
        {
            delay = DefaultRateLimitRetryDelay;
        }

        if (remainingDeadline is { } remaining && delay >= remaining)
            return false;

        return true;
    }
}
