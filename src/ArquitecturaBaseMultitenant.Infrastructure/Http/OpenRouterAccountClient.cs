using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Settings;

namespace ArquitecturaBaseMultitenant.Infrastructure.Http;

/// <summary>Comprueba la clave de inferencia sin generar contenido. El transporte no debe seguir redirecciones ni reintentar.</summary>
internal sealed class OpenRouterAccountClient(HttpClient http, TimeProvider clock) : IOpenRouterAccountClient
{
    private const int MaxResponseBytes = 1024 * 1024;

    public async Task<OpenRouterKeyValidity?> CheckAsync(string apiKey, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!PlatformOpenRouterConnection.IsUsableKey(apiKey)) return null;

        using var request = new HttpRequestMessage(HttpMethod.Get, "https://openrouter.ai/api/v1/key");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        using var timeout = new CancellationTokenSource(http.Timeout, clock);
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, budget.Token);
            if (response.StatusCode != HttpStatusCode.OK || response.Content.Headers.ContentLength > MaxResponseBytes) return null;

            await response.Content.LoadIntoBufferAsync(MaxResponseBytes, budget.Token);
            var body = await response.Content.ReadAsByteArrayAsync(budget.Token);
            using var json = JsonDocument.Parse(body, new JsonDocumentOptions { AllowDuplicateProperties = false });
            return InferenceKeyValidity(json.RootElement);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or OperationCanceledException)
        {
            ct.ThrowIfCancellationRequested();
            return null;
        }
    }

    private OpenRouterKeyValidity? InferenceKeyValidity(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || root.TryGetProperty("error", out _)
            || !root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object
            || !data.TryGetProperty("is_management_key", out var management) || management.ValueKind != JsonValueKind.False
            || !data.TryGetProperty("expires_at", out var expires)) return null;

        if (expires.ValueKind == JsonValueKind.Null) return new(ExpiresAtUtc: null);
        if (expires.ValueKind != JsonValueKind.String || !expires.TryGetDateTimeOffset(out var until)) return null;
        var value = expires.GetString()!;
        var hasZone = value.EndsWith('Z') || value[^3] == ':' && value[^6] is '+' or '-';
        return hasZone && until > clock.GetUtcNow() ? new(until.UtcDateTime) : null;
    }
}
