using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Reserva la exportación para la persona autenticada y vuelve a autorizarla antes de entregar el archivo.</summary>
internal sealed class FormExportAccessGuard(ICurrentUser user, ITenantContext tenant, IFormWorkLease leases, IRequestCacheGenerations generations,
    IAccessStatusCache status, ITenantStatusCache tenants, IFeatureService features, IPermissionService permissions)
{
    internal async Task<Result<IAsyncDisposable>> TryTakeAsync(FormWorkLeaseKind kind, CancellationToken ct)
    {
        if (user is not { Access: Access.Business, UserId: { } userId }) return AccessErrors.Wrong;
        return await leases.TryTakeAsync(userId, kind, ct);
    }

    internal async Task<Result> CheckAsync(string permission, CancellationToken ct)
    {
        if (user is not { Access: Access.Business, UserId: { } userId }
            || tenant is not { TenantKind: TenantKind.Business, TenantId: { } tenantId }) return AccessErrors.Wrong;

        // La autorización de entrada puede haber cambiado mientras se escribía la planilla en este mismo pedido.
        generations.RefreshOnNextRead();
        if (await status.GetUserStatusAsync(userId, ct) != UserStatus.Active
            || await tenants.GetStatusAsync(tenantId, ct) != TenantStatus.Active
            || await status.GetMemberStatusAsync(userId, tenantId, TenantKind.Business, ct) != MemberStatus.Active
            || !await features.IsEnabledAsync("forms", ct)
            || !await permissions.HasPermissionAsync(userId, permission, ct)) return AccessErrors.Wrong;

        return Result.Success();
    }
}
