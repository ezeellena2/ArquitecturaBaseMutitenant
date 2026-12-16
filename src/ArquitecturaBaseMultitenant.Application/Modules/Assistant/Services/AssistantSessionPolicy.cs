using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantSessionPolicy(ICurrentUser user, ITenantContext tenant, IActiveSessionReader sessions,
    ILegalAcceptanceService legal)
{
    internal Guid? BusinessTenantId => tenant.TenantKind == TenantKind.Business ? tenant.TenantId : null;

    internal async Task<bool> IsActiveAsync(CancellationToken ct)
    {
        if (user.UserId is not { } id || user.Access is not { } current) return false;
        if (!await sessions.IsActiveAsync(id, current, tenant.TenantId, tenant.TenantKind, ct)) return false;
        var pending = await legal.GetPendingAsync(ct);
        return pending.IsSuccess && pending.Value.Count == 0;
    }
}
