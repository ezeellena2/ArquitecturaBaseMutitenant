using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using Microsoft.Extensions.Caching.Distributed;

namespace ArquitecturaBaseMultitenant.Infrastructure.Caching;

/// <summary>Cifra los comprobantes de OpenRouter por sesión y separa los formatos de organización y Plataforma.</summary>
internal sealed class OpenRouterProofCache(IDistributedCache cache, IPayloadProtector protector, string purpose)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        RespectRequiredConstructorParameters = true,
        AllowDuplicateProperties = false,
    };

    internal Task WriteAsync<T>(string key, Guid sessionId, T proof, TimeSpan remaining, CancellationToken ct)
    {
        var payload = purpose + JsonSerializer.Serialize(proof, Json);
        var options = new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = remaining };
        return cache.SetStringAsync(key, protector.Protect(payload, sessionId), options, ct);
    }

    internal async Task<T?> ReadAsync<T>(string key, Guid sessionId, CancellationToken ct) where T : class
    {
        var stored = await cache.GetStringAsync(key, ct);
        ct.ThrowIfCancellationRequested();
        if (string.IsNullOrEmpty(stored)) return null;
        var payload = protector.TryUnprotect(stored, sessionId);
        if (payload is null || !payload.StartsWith(purpose, StringComparison.Ordinal)) return null;

        try
        {
            return JsonSerializer.Deserialize<T>(payload.AsSpan(purpose.Length), Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static TimeSpan Remaining(DateTime testedAtUtc, OpenRouterKeyValidity? validity, TimeSpan lifetime, DateTime nowUtc)
    {
        if (testedAtUtc.Kind != DateTimeKind.Utc || testedAtUtc > nowUtc || validity?.IsValidAt(nowUtc) != true
            || lifetime <= TimeSpan.Zero || lifetime > DateTime.MaxValue - testedAtUtc) return TimeSpan.Zero;

        var remaining = lifetime - (nowUtc - testedAtUtc);
        return validity.ExpiresAtUtc is { } end && end - nowUtc < remaining ? end - nowUtc : remaining;
    }
}
