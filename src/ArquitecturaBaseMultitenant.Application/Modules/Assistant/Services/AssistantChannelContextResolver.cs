using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantChannelContextResolver(ITenantContext tenant, ITenantReader tenants, ITenantSettingsReader preferences,
    ITenantFeatureCache features, IFeatureCatalog catalog, TimeProvider clock)
{
    internal async Task<AssistantRequestPlace?> ReadAsync(CancellationToken ct)
    {
        if (tenant.TenantId is not { } tenantId || tenant.TenantKind == TenantKind.Personal
            || await tenants.FindByIdAsync(tenantId, ct) is not { Kind: TenantKind.Business, Status: TenantStatus.Active })
            return null;
        var definition = catalog.All.SingleOrDefault(item => item.Key == AssistantFeature.Key);
        if (definition is null || !TenantFeatureRow.IsModuleEnabled(await features.ListAsync(tenantId, ct),
            definition.Key, definition.DefaultEnabled, clock.GetUtcNow().UtcDateTime))
            return null;
        var settings = await preferences.FindCurrentAsync(ct);
        return settings is null ? null : new AssistantRequestPlace(settings.DefaultCulture, settings.DefaultTimeZoneId);
    }
}
