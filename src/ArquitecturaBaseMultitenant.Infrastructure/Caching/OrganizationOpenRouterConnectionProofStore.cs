using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Caching.Distributed;

namespace ArquitecturaBaseMultitenant.Infrastructure.Caching;

/// <summary>Prueba temporal de la conexión propia de una organización.</summary>
internal sealed class OrganizationOpenRouterConnectionProofStore(IDistributedCache cache, IPayloadProtector protector,
    ISecureTokenGenerator tokens, ITenantContext tenant, TimeProvider clock, TimeSpan lifetime) : IOrganizationOpenRouterProofCache
{
    private const string Purpose = "organization:openrouter:proof:v1:";
    private readonly OpenRouterProofCache storage = new(cache, protector, Purpose);

    public TimeSpan Lifetime { get; } = lifetime;

    public async Task<bool> StoreAsync(PendingOrganizationOpenRouterConnection proof, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!Matches(proof.Id, proof.Scope)) return false;
        var entry = new Entry(proof, Lifetime);
        var remaining = Remaining(entry);
        if (remaining <= TimeSpan.Zero) return false;

        await storage.WriteAsync(Key(proof.Id, proof.Scope), proof.Scope.SessionId, entry, remaining, ct);
        // Una escritura perdida puede dejar otro comprobante con la misma clave. Verificar también el plazo original.
        return await RecoverAsync(proof.Id, proof.Scope, ct) == entry;
    }

    public async Task<PendingOrganizationOpenRouterConnection?> ReadAsync(Guid id, OrganizationOpenRouterProofScope scope,
        CancellationToken ct) => (await RecoverAsync(id, scope, ct))?.Proof;

    private async Task<Entry?> RecoverAsync(Guid id, OrganizationOpenRouterProofScope scope, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!Matches(id, scope)) return null;
        var entry = await storage.ReadAsync<Entry>(Key(id, scope), scope.SessionId, ct);
        return entry?.Proof is { } proof && proof.Id == id && proof.Scope == scope
            && Matches(id, scope) && Remaining(entry) > TimeSpan.Zero ? entry : null;
    }

    private bool Matches(Guid id, OrganizationOpenRouterProofScope scope) =>
        id != Guid.Empty && scope is not null && scope.UserId != Guid.Empty && scope.PeriodId != Guid.Empty
        && scope.SessionId != Guid.Empty && scope.OrganizationId != Guid.Empty
        && tenant.TenantKind == TenantKind.Business && tenant.TenantId == scope.OrganizationId;

    private TimeSpan Remaining(Entry entry)
    {
        if (string.IsNullOrWhiteSpace(entry.Proof.ProtectedKey)) return TimeSpan.Zero;
        // Una réplica con un plazo mayor no puede prolongar la prueba emitida por otra.
        var limit = entry.OriginalLifetime < Lifetime ? entry.OriginalLifetime : Lifetime;
        return OpenRouterProofCache.Remaining(entry.Proof.TestedAtUtc, entry.Proof.Validity, limit, clock.GetUtcNow().UtcDateTime);
    }

    private string Key(Guid id, OrganizationOpenRouterProofScope scope) => CacheKeys.Tenant(scope.OrganizationId,
        Purpose + tokens.Hash($"{id:N}:{scope.UserId:N}:{scope.PeriodId:N}:{scope.SessionId:N}"));

    private sealed record Entry(PendingOrganizationOpenRouterConnection Proof, TimeSpan OriginalLifetime);
}
