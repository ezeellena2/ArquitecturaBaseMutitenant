using System.Net;
using System.Text.Json;

namespace ArquitecturaBaseMultitenant.Infrastructure.Http;

/// <summary>Una llamada acotada a OpenRouter. Cualquier falla del proveedor da null, sin conservar ni registrar el cuerpo.</summary>
internal static class OpenRouterJsonReader
{
    private const int MaxResponseBytes = 1024 * 1024;

    /// <summary>El plazo cubre también la lectura del cuerpo. Un rechazo informa solo su estado en <paramref name="refused"/>. La cancelación de quien llama sí se propaga.</summary>
    internal static async Task<JsonDocument?> SendAsync(HttpClient http, HttpRequestMessage request, TimeProvider clock, CancellationToken ct,
        Action<HttpStatusCode>? refused = null)
    {
        using var timeout = new CancellationTokenSource(http.Timeout, clock);
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, budget.Token);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                refused?.Invoke(response.StatusCode);
                return null;
            }

            if (response.Content.Headers.ContentLength > MaxResponseBytes) return null;
            await response.Content.LoadIntoBufferAsync(MaxResponseBytes, budget.Token);
            return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(budget.Token),
                new JsonDocumentOptions { AllowDuplicateProperties = false });
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or OperationCanceledException)
        {
            ct.ThrowIfCancellationRequested();
            return null;
        }
    }

    /// <summary>El objeto «data» de una respuesta administrativa sin error, o null.</summary>
    internal static JsonElement? Data(JsonDocument? response) =>
        response?.RootElement is { ValueKind: JsonValueKind.Object } root && !root.TryGetProperty("error", out _)
        && root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object ? data : null;
}
