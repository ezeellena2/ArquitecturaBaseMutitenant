using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using FeatureDefinition = ArquitecturaBaseMultitenant.Domain.Features.FeatureDefinition;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.FeatureManagement;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Features;

/// <summary>Adapta FeatureManagement para el núcleo sin exponer la librería a Application.</summary>
internal sealed class FeatureService(IFeatureManager manager, IFeatureCatalog catalog,
    ITenantContext tenantContext, IConfiguration configuration, TimeProvider timeProvider,
    ILogger<FeatureService> logger, ICurrentUser currentUser, IEnumerable<IFeatureAvailabilityPolicy> policies,
    ITenantFeatureCache grants) : IFeatureService, IPlatformTenantFeatureAvailability
{
    private readonly Dictionary<string, IFeatureAvailabilityPolicy> _policies = policies.ToDictionary(policy => policy.Key, StringComparer.Ordinal);

    public async Task<bool> IsEnabledAsync(string key, CancellationToken cancellationToken)
    {
        var result = await OperationLog.RunQuietAsync<bool>(logger, timeProvider, "IsFeatureEnabled", async () =>
            await IsEnabledCoreAsync(key, cancellationToken));
        return result.Value;
    }

    public async Task<IReadOnlyList<string>> ListEnabledAsync(CancellationToken cancellationToken)
    {
        var result = await OperationLog.RunAsync<IReadOnlyList<string>>(logger, timeProvider, "ListEnabledFeatures", async () =>
        {
            var enabled = new List<string>();
            foreach (var definition in catalog.All)
                if (await IsEnabledCoreAsync(definition.Key, cancellationToken)) enabled.Add(definition.Key);
            return enabled;
        });
        return result.Value;
    }

    public Task<bool> IsBusinessModuleEnabledAsync(Guid tenantId, string key, CancellationToken cancellationToken) =>
        OperationLog.RunQuietValueAsync(logger, timeProvider, "IsBusinessModuleEnabled", async () =>
        {
            var definition = FindActiveDefinition(key);
            if (definition is null || !definition.Supports(TenantKind.Business)) return false;
            var assigned = await grants.ListAsync(tenantId, cancellationToken);
            return TenantFeatureRow.IsModuleEnabled(assigned, key, definition.DefaultEnabled, timeProvider.GetUtcNow().UtcDateTime);
        });

    private FeatureDefinition? FindActiveDefinition(string key)
    {
        var emergencyDisabled = bool.TryParse(configuration[$"FeatureManagement:{key}"], out var enabled) && !enabled;
        return emergencyDisabled ? null : catalog.All.SingleOrDefault(row => row.Key == key);
    }

    private async Task<bool> IsEnabledCoreAsync(string key, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var definition = FindActiveDefinition(key);
        if (definition is null) return false;
        if (currentUser.Access is Access.Consumer or Access.Business
            && (tenantContext.TenantKind is not { } scopedKind || !definition.Supports(scopedKind))) return false;
        if (_policies.TryGetValue(key, out var policy))
        {
            if (currentUser.Access is not { } access) return false;
            if (await policy.IsAvailableAsync(access, cancellationToken) is { } available) return available;
        }
        if (currentUser.Access == Access.Platform) return false;
        return tenantContext.TenantKind is { } kind && definition.Supports(kind)
            && await manager.IsEnabledAsync(key);
    }
}
