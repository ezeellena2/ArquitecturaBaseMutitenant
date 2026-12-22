using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormCatalogDeletionAccessGuard(ICurrentUser user, ITenantContext tenant,
    IRequestCacheGenerations generations, IAccessStatusCache status, ITenantStatusCache tenants,
    IPermissionService permissions, IFeatureService features)
{
    private static readonly Error Forbidden = Error.Forbidden("Http.Forbidden", "Catalog management permission required.");

    public async Task<Result> CheckAsync(bool refresh, CancellationToken ct)
    {
        if (user is not { Access: Access.Business, UserId: { } actor, IntegrationCredentialId: null }
            || tenant is not { TenantKind: TenantKind.Business, TenantId: { } tenantId })
            return Forbidden;

        if (refresh)
        {
            // Tras esperar un bloqueo o leer la vista previa puede haber una revocación en otra réplica.
            generations.RefreshOnNextRead();
            if (await status.GetUserStatusAsync(actor, ct) != UserStatus.Active
                || await tenants.GetStatusAsync(tenantId, ct) != TenantStatus.Active
                || await status.GetMemberStatusAsync(actor, tenantId, TenantKind.Business, ct) != MemberStatus.Active)
                return Forbidden;
            if (!await features.IsEnabledAsync("forms", ct)) return FormCatalogErrors.NotFound;
        }
        if (!await permissions.HasPermissionAsync(actor, Permissions.Forms.CatalogsManage, ct)) return Forbidden;
        return Result.Success();
    }
}
