using System.Net;
using System.Net.Http.Headers;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;

/// <summary>
/// ADR 0064 §7 (B13): los 10 s para conectarse con el proveedor vencen sin que salga nada. El handler de sockets los avisa como una
/// cancelación con un <see cref="TimeoutException"/> adentro, la misma forma que la espera del SDK después de mandar; acá abajo se
/// distinguen porque la espera del SDK cancela el pedido y la de la conexión no. Se avisan como una conexión fallida, que
/// <see cref="AssistantProviderFailureClassifier"/> lee como no disponible. Además captura el encabezado <c>Retry-After</c> de
/// un 429 (KAN-120) porque el SDK no lo expone en <c>AnthropicApiException</c>.
/// </summary>
internal sealed class AssistantProviderConnectHandler : DelegatingHandler
{
    internal static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(10);
    private static readonly AsyncLocal<RetryAfterCapture?> CurrentCapture = new();

    internal static IDisposable BeginRetryAfterCapture(out RetryAfterCapture capture)
    {
        var previous = CurrentCapture.Value;
        capture = new RetryAfterCapture();
        CurrentCapture.Value = capture;
        return new CaptureScope(previous);
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        try
        {
            var response = await base.SendAsync(request, cancellationToken);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                CurrentCapture.Value?.Record(response.Headers.RetryAfter);
            return response;
        }
        catch (OperationCanceledException error) when (error.InnerException is TimeoutException && !cancellationToken.IsCancellationRequested)
        {
            throw new HttpRequestException(HttpRequestError.ConnectionError, "The provider connection timed out.");
        }
    }

    internal sealed class RetryAfterCapture
    {
        public RetryConditionHeaderValue? Header { get; private set; }
        internal void Record(RetryConditionHeaderValue? header) => Header = header;
    }

    private sealed class CaptureScope(RetryAfterCapture? previous) : IDisposable
    {
        public void Dispose() => CurrentCapture.Value = previous;
    }
}
