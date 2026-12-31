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
    private readonly OpenRouterProofCache storage = new(cache, protector, Purpose);

    public async Task<bool> StoreAsync(PendingOpenRouterConnection proof, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var remaining = Remaining(proof);
        if (remaining <= TimeSpan.Zero) return false;

        await storage.WriteAsync(Key(proof.Id), proof.SessionId, proof, remaining, ct);
        // El adaptador resiliente puede completar una escritura perdida. Solo vale lo que otra copia podría recuperar.
        var recovered = await ReadAsync(proof.Id, proof.OperatorId, proof.SessionId, ct);
        return recovered == proof;
    }

    public async Task<PendingOpenRouterConnection?> ReadAsync(Guid testId, Guid operatorId, Guid sessionId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (testId == Guid.Empty || operatorId == Guid.Empty || sessionId == Guid.Empty) return null;
        var proof = await storage.ReadAsync<PendingOpenRouterConnection>(Key(testId), sessionId, ct);
        return proof is not null && proof.Id == testId && proof.OperatorId == operatorId
            && proof.SessionId == sessionId && Remaining(proof) > TimeSpan.Zero ? proof : null;
    }

    private TimeSpan Remaining(PendingOpenRouterConnection proof)
    {
        if (proof.Id == Guid.Empty || proof.OperatorId == Guid.Empty || proof.SessionId == Guid.Empty
            || string.IsNullOrWhiteSpace(proof.ProtectedKey)) return TimeSpan.Zero;
        return OpenRouterProofCache.Remaining(proof.TestedAtUtc, proof.Validity,
            PlatformSession.RecentProofWindow, clock.GetUtcNow().UtcDateTime);
    }

    private string Key(Guid id) => CacheKeys.Platform(Purpose + tokens.Hash(id.ToString("N")));
}
