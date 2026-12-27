using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Management authorization is independent of chat use, notice, configuration and provider availability.</summary>
internal sealed class AssistantUsagePolicy(ICurrentUser user, AssistantSessionPolicy session,
    IFeatureService features, IPermissionService organization, IPlatformPermissionService platform)
{
    internal async Task<Result> CheckAsync(Access expected, CancellationToken cancellationToken)
    {
        // Una credencial de MCP no es una persona ni tiene sesión: en su organización decide lo que le dan sus roles.
        if (expected == Access.Business && user is { Access: Access.Business, IntegrationCredentialId: { } credentialId })
        {
            var granted = await organization.GetIntegrationPermissionsAsync(credentialId, cancellationToken);
            return granted.Assigned.Contains(Permissions.Assistant.Configure, StringComparer.Ordinal)
                ? await CheckModuleAsync(cancellationToken) : AccessErrors.Wrong;
        }

        if (user.UserId is not { } owner || user.Access != expected || !await session.IsActiveAsync(cancellationToken))
            return AccessErrors.Wrong;
        if (expected == Access.Business)
        {
            return await organization.HasPermissionAsync(owner, Permissions.Assistant.Configure, cancellationToken)
                ? await CheckModuleAsync(cancellationToken) : AccessErrors.Wrong;
        }

        return await platform.HasPermissionAsync(owner, PlatformPermissions.Assistant.Read, cancellationToken) ? Result.Success() : AccessErrors.Wrong;
    }

    private async Task<Result> CheckModuleAsync(CancellationToken cancellationToken) =>
        await features.IsEnabledAsync(AssistantFeature.Key, cancellationToken) ? Result.Success() : TenantFeatureErrors.NotFound;
}
