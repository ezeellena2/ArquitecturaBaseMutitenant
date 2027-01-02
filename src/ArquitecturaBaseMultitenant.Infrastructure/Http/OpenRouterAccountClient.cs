using System.Net.Http.Headers;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Settings;

namespace ArquitecturaBaseMultitenant.Infrastructure.Http;

/// <summary>Comprueba la clave de inferencia sin generar contenido. El transporte no debe seguir redirecciones ni reintentar.</summary>
internal sealed class OpenRouterAccountClient(HttpClient http, TimeProvider clock) : IOpenRouterAccountClient
{
    public async Task<OpenRouterKeyValidity?> CheckAsync(string apiKey, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!PlatformOpenRouterConnection.IsUsableKey(apiKey)) return null;

        using var request = new HttpRequestMessage(HttpMethod.Get, "https://openrouter.ai/api/v1/key");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        using var response = await OpenRouterJsonReader.SendAsync(http, request, clock, ct);
        return OpenRouterJsonReader.Data(response) is { } data ? InferenceKeyValidity(data) : null;
    }

    private OpenRouterKeyValidity? InferenceKeyValidity(JsonElement data)
    {
        if (!data.TryGetProperty("is_management_key", out var management) || management.ValueKind != JsonValueKind.False
            || !data.TryGetProperty("expires_at", out var expires)) return null;

        if (expires.ValueKind == JsonValueKind.Null) return new(ExpiresAtUtc: null);
        if (expires.ValueKind != JsonValueKind.String || !expires.TryGetDateTimeOffset(out var until)) return null;
        var value = expires.GetString()!;
        var hasZone = value.EndsWith('Z') || value[^3] == ':' && value[^6] is '+' or '-';
        return hasZone && until > clock.GetUtcNow() ? new(until.UtcDateTime) : null;
    }
}
