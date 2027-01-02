using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Settings;

namespace ArquitecturaBaseMultitenant.Infrastructure.StructuredData;

/// <summary>Salida única del clasificador de Plataforma. El servidor aporta la ruta permitida y el máximo de la tarifa.</summary>
internal sealed class OpenRouterClassificationTransport(HttpClient http, IOpenRouterConnectionRepository connections,
    IPayloadProtector protector, TimeProvider clock, string model, string provider, int maxTokens) : IPlatformClassificationTransport
{
    private const int MaxResponseBytes = 1024 * 1024;

    public async Task<string?> SendOnceAsync(RequestClassificationPermit permit, string instructions, string inputJson,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://openrouter.ai/api/v1/chat/completions");
        async Task<bool> PrepareAsync(uint expectedVersion, CancellationToken token)
        {
            if (string.IsNullOrWhiteSpace(provider) || maxTokens <= 0) return false;
            var (version, row) = await connections.ReadAsync(token);
            token.ThrowIfCancellationRequested();
            if (version != expectedVersion || row is null) return false;
            var key = protector.TryUnprotect(row.ProtectedKey, PlatformOpenRouterConnection.ProtectionScope);
            if (key is null || !PlatformOpenRouterConnection.IsUsableKey(key)) return false;
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            request.Content = new StringContent(JsonSerializer.Serialize(new
            {
                model,
                messages = new[] { new { role = "system", content = instructions }, new { role = "user", content = inputJson } },
                provider = new { only = new[] { provider }, allow_fallbacks = false, data_collection = "deny" },
                max_tokens = maxTokens,
                stream = false,
            }), Encoding.UTF8, "application/json");
            return true;
        }

        using var timeout = new CancellationTokenSource(http.Timeout, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
        try
        {
            if (!await permit.TryAuthorizeTransportAsync(model, PrepareAsync, linked.Token)) return null;
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, linked.Token);
            if (response.StatusCode != HttpStatusCode.OK || response.Content.Headers.ContentLength > MaxResponseBytes)
                return null;

            await response.Content.LoadIntoBufferAsync(MaxResponseBytes, linked.Token);
            using var json = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(linked.Token),
                new JsonDocumentOptions { AllowDuplicateProperties = false });
            return CompleteAnswer(json.RootElement);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or OperationCanceledException)
        {
            ct.ThrowIfCancellationRequested();
            return null;
        }
    }

    private string? CompleteAnswer(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || root.TryGetProperty("error", out _)
            || !root.TryGetProperty("model", out var used) || used.ValueKind != JsonValueKind.String || !used.ValueEquals(model)
            || !root.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array
            || choices.GetArrayLength() != 1) return null;

        var choice = choices[0];
        if (choice.ValueKind != JsonValueKind.Object || choice.TryGetProperty("error", out _)
            || !choice.TryGetProperty("finish_reason", out var end) || end.ValueKind != JsonValueKind.String || !end.ValueEquals("stop")
            || !choice.TryGetProperty("message", out var message) || message.ValueKind != JsonValueKind.Object
            || !message.TryGetProperty("role", out var role) || role.ValueKind != JsonValueKind.String || !role.ValueEquals("assistant")
            || message.TryGetProperty("refusal", out var refusal) && refusal.ValueKind != JsonValueKind.Null
            || message.TryGetProperty("tool_calls", out var calls) && calls.ValueKind != JsonValueKind.Null
            || !message.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.String)
            return null;
        return content.GetString();
    }
}
