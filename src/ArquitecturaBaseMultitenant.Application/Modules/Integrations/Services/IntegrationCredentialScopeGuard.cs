using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Resources;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Application.Services.Platform;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;

internal sealed class IntegrationCredentialScopeGuard(PlatformActionGuard platform, ICurrentUser currentUser,
    IPermissionService permissions, IFeatureService features, IPlatformTenantFeatureAvailability platformFeatures)
{
    internal Task<Result<PlatformActionGuard.Lease?>> EnterForReadAsync(Guid? tenantId, bool manages,
        CancellationToken cancellationToken) => EnterAsync(tenantId, IntegrationsTexts.Get("Platform.IntegrationReadReason", CultureInfo.CurrentUICulture),
            manages ? PlatformPermissions.Integrations.Manage : PlatformPermissions.Integrations.Read, cancellationToken);

    internal Task<Result<PlatformActionGuard.Lease?>> EnterForWriteAsync(Guid? tenantId, string? reason,
        CancellationToken cancellationToken)
    {
        if (tenantId is not null && string.IsNullOrWhiteSpace(reason))
            return Task.FromResult(Result.Failure<PlatformActionGuard.Lease?>(FieldErrors.Validation("reason", ValidationTexts.Required)));
        return EnterAsync(tenantId, reason ?? string.Empty, PlatformPermissions.Integrations.Manage, cancellationToken);
    }

    private async Task<Result<PlatformActionGuard.Lease?>> EnterAsync(Guid? tenantId, string reason,
        string platformPermission, CancellationToken cancellationToken)
    {
        if (tenantId is null)
        {
            if (currentUser.Access != Access.Business || currentUser.UserId is not { } memberId
                || !await permissions.HasPermissionAsync(memberId, Permissions.Integrations.Manage, cancellationToken))
                return AccessErrors.Wrong;
            if (!await features.IsEnabledAsync(IntegrationsFeature.Key, cancellationToken))
                return IntegrationCredentialErrors.NotFound;
            return Result.Success<PlatformActionGuard.Lease?>(null);
        }

        var entered = await platform.EnterBusinessAsync(tenantId.Value, reason, cancellationToken, platformPermission);
        if (entered.IsFailure) return entered.Error;
        var lease = entered.Value;
        try
        {
            if (await platformFeatures.IsBusinessModuleEnabledAsync(tenantId.Value, IntegrationsFeature.Key, cancellationToken))
                return Result.Success<PlatformActionGuard.Lease?>(lease);
        }
        catch
        {
            lease.Dispose();
            throw;
        }

        lease.Dispose();
        return IntegrationCredentialErrors.ModuleDisabled;
    }
}
