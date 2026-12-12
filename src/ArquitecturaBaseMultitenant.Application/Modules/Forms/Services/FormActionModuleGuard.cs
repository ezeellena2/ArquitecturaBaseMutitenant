using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>El scope técnico de la cola no trae el tipo de sesión. Lee la organización antes de habilitar sus efectos.</summary>
internal sealed class FormActionModuleGuard(ITenantContext tenant, ITenantReader tenants, IPlatformTenantFeatureAvailability features)
{
    internal async Task<bool> IsEnabledAsync(CancellationToken ct) =>
        tenant.TenantId is { } tenantId
        && await tenants.FindByIdAsync(tenantId, ct) is { Kind: TenantKind.Business, Status: TenantStatus.Active }
        && await features.IsBusinessModuleEnabledAsync(tenantId, "forms", ct);
}
