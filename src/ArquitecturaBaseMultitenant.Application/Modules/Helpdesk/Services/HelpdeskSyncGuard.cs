using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>El alcance técnico no es una autorización. Relee la organización y la vigencia del módulo en la base.</summary>
internal sealed class HelpdeskSyncGuard(ITenantContext tenant, ITenantReader tenants,
    IPlatformTenantFeatureAvailability features, HelpdeskAvailability availability)
{
    internal Guid? TenantId => tenant.TenantId;

    internal async Task<bool> IsEnabledAsync(CancellationToken ct) =>
        availability.IsEnabled && TenantId is { } id
        && await tenants.FindByIdAsync(id, ct) is { Kind: TenantKind.Business, Status: TenantStatus.Active }
        && await features.IsBusinessModuleEnabledAsync(id, HelpdeskFeature.Key, ct);
}
