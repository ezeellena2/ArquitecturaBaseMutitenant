using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Infrastructure.Http;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.StructuredData;

/// <summary>Salida única del clasificador de Plataforma. El servidor aporta la ruta permitida y el máximo de la tarifa.</summary>
internal sealed partial class OpenRouterClassificationTransport(HttpClient http, IOpenRouterConnectionRepository connections,
    IPayloadProtector protector, TimeProvider clock, string model, string provider, int maxTokens,
    ILogger<OpenRouterClassificationTransport> logger,
    OpenRouterClassificationTariff? tariff = null, IPlatformClassificationOfferService? offers = null) : IPlatformClassificationTransport
{
    private static readonly TimeSpan RecordTimeout = TimeSpan.FromSeconds(10);
    private static readonly JsonSerializerOptions Json = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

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
                provider = new
                {
                    only = new[] { provider },
                    allow_fallbacks = false,
                    data_collection = "deny",
                    max_price = tariff is null ? null : new { prompt = tariff.PromptPerMillion, completion = tariff.CompletionPerMillion },
                },
                reasoning = new { enabled = false },
                max_tokens = maxTokens,
                stream = false,
            }, Json), Encoding.UTF8, "application/json");
            return true;
        }

        if (!await permit.TryAuthorizeTransportAsync(model, PrepareAsync, ct)) return null;
        HttpStatusCode? refusal = null;
        using var json = await OpenRouterJsonReader.SendAsync(http, request, clock, ct, status => refusal = status);
        if (refusal is { } status) await ReleaseAsync(permit, status);
        if (json is null) return null;
        await RecordAsync(permit, json.RootElement);
        ct.ThrowIfCancellationRequested();
        return CompleteAnswer(json.RootElement);
    }

    // La respuesta ya se cobró, aunque no sirva o quien la pidió haya dejado de esperar. Sin la referencia, la reserva
    // queda retenida por el máximo: el pedido sigue y el presupuesto nunca se pasa.
    private async Task RecordAsync(RequestClassificationPermit permit, JsonElement root)
    {
        if (offers is null || root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String) return;
        await SaveAsync(token => offers.RecordGenerationAsync(permit, id.GetString()!, token));
    }

    // Clave inválida, cuenta sin saldo, ningún proveedor para la ruta o demasiados pedidos: se rechaza antes de generar y
    // no se cobra. Cualquier otro estado deja la duda y conserva el máximo.
    private async Task ReleaseAsync(RequestClassificationPermit permit, HttpStatusCode status)
    {
        if (status is not (HttpStatusCode.Unauthorized or HttpStatusCode.PaymentRequired or HttpStatusCode.NotFound
            or HttpStatusCode.TooManyRequests)) return;
        // Los tres primeros no se arreglan solos: como error quedan también en Incidentes, donde los ve Plataforma.
        if (status == HttpStatusCode.TooManyRequests) LogThrottled(logger);
        else LogRefused(logger, (int)status);
        await SaveAsync(permit.ReleaseRefusedAsync);
    }

    private async Task SaveAsync(Func<CancellationToken, Task> save)
    {
        using var timeout = new CancellationTokenSource(RecordTimeout, clock);
        try
        {
            await save(timeout.Token);
        }
        catch (Exception ex) when (DatabaseFailure.IsTransient(ex) || ex is TimeoutException or OperationCanceledException
            or ConcurrencyConflictException)
        {
            // El servicio ya registró la falla sin datos del pedido.
        }
    }

    [LoggerMessage(Level = LogLevel.Error,
        Message = "OpenRouter refused the classification with status {Status}. Check the platform key, its credit and the configured route")]
    private static partial void LogRefused(ILogger logger, int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "OpenRouter throttled the classification")]
    private static partial void LogThrottled(ILogger logger);

    private string? CompleteAnswer(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || root.TryGetProperty("error", out _)
            || !root.TryGetProperty("model", out var used) || used.ValueKind != JsonValueKind.String || !SameModel(used.GetString()!)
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

    // OpenRouter puede responder con el nombre canónico del mismo modelo: otro orden y la fecha de la versión al final.
    private bool SameModel(string used)
    {
        static string[] Parts(string name)
        {
            var parts = name.Split('/', '-', '.');
            if (parts[^1] is { Length: 8 } date && date.All(char.IsAsciiDigit)) parts = parts[..^1];
            Array.Sort(parts, StringComparer.Ordinal);
            return parts;
        }

        return used == model || Parts(used).SequenceEqual(Parts(model), StringComparer.Ordinal);
    }
}
