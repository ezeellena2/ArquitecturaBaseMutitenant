using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.Extensions.Caching.Distributed;

namespace ArquitecturaBaseMultitenant.Infrastructure.Caching;

/// <summary>La referencia sola no permite guardar ni conocer la clave. Una prueba perdida o vencida exige volver a probar.</summary>
internal sealed class JiraConnectionProofStore(IDistributedCache cache, IPayloadProtector protector) : IJiraConnectionProofStore
{
    public async Task<bool> StoreAsync(PendingJiraConnection candidate, CancellationToken ct)
    {
        var stored = new Envelope(candidate.Id, candidate.OperatorId, candidate.SessionId, candidate.Version, candidate.Site,
            candidate.Email.Value, candidate.AccountId, candidate.ProtectedKey, candidate.TestedAtUtc);
        var sealedProof = protector.Protect(JsonSerializer.Serialize(stored), candidate.SessionId);
        var options = new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = PlatformSession.RecentProofWindow };
        await cache.SetStringAsync(Key(candidate.Id), sealedProof, options, ct);
        return await ReadAsync(candidate.Id, candidate.OperatorId, candidate.SessionId, ct) == candidate;
    }

    public async Task<PendingJiraConnection?> ReadAsync(Guid id, Guid userId, Guid sessionId, CancellationToken ct)
    {
        var payload = await cache.GetStringAsync(Key(id), ct);
        if (payload is null || protector.TryUnprotect(payload, sessionId) is not { } json) return null;
        var proof = JsonSerializer.Deserialize<Envelope>(json);
        if (proof is null || proof.Id != id || proof.OperatorId != userId || proof.SessionId != sessionId) return null;
        var email = Email.Create(proof.Address);
        return email.IsSuccess ? new PendingJiraConnection(id, userId, sessionId, proof.Version, proof.Site, email.Value,
            proof.AccountId, proof.ProtectedKey, proof.TestedAtUtc) : null;
    }

    private sealed record Envelope(Guid Id, Guid OperatorId, Guid SessionId, uint Version, string Site,
        string Address, string AccountId, string ProtectedKey, DateTime TestedAtUtc)
    {
        public override string ToString() => nameof(Envelope);
    }

    private static string Key(Guid id) => $"platform:jira:proof:{id:N}";
}
