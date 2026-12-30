using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using Microsoft.Extensions.Caching.Distributed;

namespace ArquitecturaBaseMultitenant.Infrastructure.Caching;

/// <summary>Comprobantes de Plataforma sellados por sesión. Si se pierde la prueba, hay que volver a probar la clave.</summary>
internal sealed class OpenRouterConnectionProofStore(IDistributedCache cache, IPayloadProtector protector,
    ISecureTokenGenerator tokens, TimeProvider clock) : IOpenRouterConnectionProofStore
{
    private const string Purpose = "platform:openrouter:proof:v1:";
    private static readonly JsonSerializerOptions Json = new()
    {
        RespectRequiredConstructorParameters = true,
        AllowDuplicateProperties = false,
    };

    public async Task<bool> StoreAsync(PendingOpenRouterConnection proof, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var remaining = Remaining(proof);
        if (remaining <= TimeSpan.Zero) return false;

        var payload = Purpose + JsonSerializer.Serialize(proof, Json);
        var options = new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = remaining };
        await cache.SetStringAsync(Key(proof.Id), protector.Protect(payload, proof.SessionId), options, ct);
        // El adaptador resiliente puede completar una escritura perdida. Solo vale lo que otra copia podría recuperar.
        var recovered = await ReadAsync(proof.Id, proof.OperatorId, proof.SessionId, ct);
        return recovered == proof;
    }

    public async Task<PendingOpenRouterConnection?> ReadAsync(Guid testId, Guid operatorId, Guid sessionId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (testId == Guid.Empty || operatorId == Guid.Empty || sessionId == Guid.Empty) return null;
        var stored = await cache.GetStringAsync(Key(testId), ct);
        ct.ThrowIfCancellationRequested();
        if (string.IsNullOrEmpty(stored)) return null;
        var payload = protector.TryUnprotect(stored, sessionId);
        if (payload is null || !payload.StartsWith(Purpose, StringComparison.Ordinal)) return null;

        try
        {
            var proof = JsonSerializer.Deserialize<PendingOpenRouterConnection>(payload.AsSpan(Purpose.Length), Json);
            return proof is not null && proof.Id == testId && proof.OperatorId == operatorId
                && proof.SessionId == sessionId && Remaining(proof) > TimeSpan.Zero ? proof : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private TimeSpan Remaining(PendingOpenRouterConnection proof)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (proof.Id == Guid.Empty || proof.OperatorId == Guid.Empty || proof.SessionId == Guid.Empty
            || string.IsNullOrWhiteSpace(proof.ProtectedKey) || proof.TestedAtUtc.Kind != DateTimeKind.Utc
            || proof.TestedAtUtc > nowUtc || proof.Validity?.IsValidAt(nowUtc) != true)
            return TimeSpan.Zero;

        var remaining = PlatformSession.RecentProofWindow - (nowUtc - proof.TestedAtUtc);
        if (proof.Validity.ExpiresAtUtc is { } end && end - nowUtc < remaining) return end - nowUtc;
        return remaining;
    }

    private string Key(Guid id) => CacheKeys.Platform(Purpose + tokens.Hash(id.ToString("N")));
}
