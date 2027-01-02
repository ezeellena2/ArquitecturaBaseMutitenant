using System.Net.Http.Headers;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;

namespace ArquitecturaBaseMultitenant.Infrastructure.Http;

/// <summary>Lee el costo definitivo de una generación. El importe es el total en la moneda contractual de la cuenta.</summary>
internal sealed class OpenRouterReceiptClient(HttpClient http, TimeProvider clock) : IOpenRouterReceiptClient
{
    public async Task<decimal?> FindCostAsync(string apiKey, string generationId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var request = new HttpRequestMessage(HttpMethod.Get,
            "https://openrouter.ai/api/v1/generation?id=" + Uri.EscapeDataString(generationId));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        using var response = await OpenRouterJsonReader.SendAsync(http, request, clock, ct);
        return OpenRouterJsonReader.Data(response) is { } data ? Cost(data, generationId) : null;
    }

    private static decimal? Cost(JsonElement data, string generationId)
    {
        if (!data.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String || !id.ValueEquals(generationId)
            || !data.TryGetProperty("total_cost", out var total) || Amount(total) is not { } cost) return null;
        // Con una clave propia del proveedor cargada en la cuenta, el total no incluye lo que cobra ese proveedor.
        var direct = data.TryGetProperty("is_byok", out var own) && own.ValueKind == JsonValueKind.True
            && data.TryGetProperty("upstream_inference_cost", out var upstream) ? Amount(upstream) ?? 0 : 0;
        return cost + direct;
    }

    private static decimal? Amount(JsonElement value) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var amount) && amount is >= 0 and < 1_000_000_000m
            ? amount : null;
}
