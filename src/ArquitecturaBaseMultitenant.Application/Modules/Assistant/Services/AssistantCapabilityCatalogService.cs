using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Descubre el catálogo para la sesión vigente. La vista de Plataforma no abre un ámbito de organización.</summary>
internal sealed class AssistantCapabilityCatalogService(ICurrentUser user, AssistantSessionPolicy session, AssistantAccessPolicy policy,
    IPermissionService permissions, IPlatformPermissionService platform, IFeatureService features,
    AssistantCapabilityCatalogBuilder builder, TimeProvider clock, ILogger<AssistantCapabilityCatalogService> logger)
    : IAssistantCapabilityCatalogService
{
    public Task<Result<AssistantCapabilitiesResponse>> ListAsync(bool all, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<AssistantCapabilitiesResponse>(logger, clock, "AssistantCapabilities", async () =>
        {
            if (user.Access is not { } access || user.UserId is not { } owner || user.IntegrationCredentialId is not null
                || !await session.IsActiveAsync(cancellationToken) || !await features.IsEnabledAsync("assistant", cancellationToken))
                return AccessErrors.Wrong;

            BusinessPermissions? business = null;
            IReadOnlyList<string> held = [];
            switch (access)
            {
                case Access.Business:
                    business = await permissions.GetBusinessPermissionsAsync(owner, cancellationToken);
                    if (business.TenantId is null || business.TenantId != session.BusinessTenantId
                        || !business.Organization.Contains(Permissions.Assistant.Use, StringComparer.Ordinal)
                        || (all && !business.Organization.Contains(Permissions.Assistant.Configure, StringComparer.Ordinal)))
                        return AccessErrors.Wrong;
                    held = business.Organization;
                    break;
                case Access.Platform:
                    held = await platform.GetPermissionsAsync(owner, cancellationToken);
                    if (!held.Contains(PlatformPermissions.Assistant.Use, StringComparer.Ordinal)
                        || (all && !held.Contains(PlatformPermissions.Assistant.Read, StringComparer.Ordinal))) return AccessErrors.Wrong;
                    break;
                case Access.Consumer when !all:
                    break;
                default:
                    return AccessErrors.Wrong;
            }

            var response = await builder.BuildAsync([access], all, false, held, business, cancellationToken);
            if (owner != user.UserId || access != user.Access || !await session.IsActiveAsync(cancellationToken)
                || !await features.IsEnabledAsync("assistant", cancellationToken)
                || !await policy.StillMeetsAsync(response.Requirements, cancellationToken)) return AccessErrors.Wrong;
            return response;
        });

    public Task<Result<AssistantCapabilitiesResponse>> ListPlatformAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync<AssistantCapabilitiesResponse>(logger, clock, "AssistantPlatformCatalog", async () =>
        {
            if (user.UserId is not { } owner || user.Access != Access.Platform || !await session.IsActiveAsync(cancellationToken)
                || !await platform.HasPermissionAsync(owner, PlatformPermissions.Assistant.Read, cancellationToken))
                return AccessErrors.Wrong;
            var response = await builder.BuildAsync([Access.Consumer, Access.Business, Access.Platform], true, true, [], null, cancellationToken);
            if (owner != user.UserId || user.Access != Access.Platform || !await session.IsActiveAsync(cancellationToken)
                || !await platform.HasPermissionAsync(owner, PlatformPermissions.Assistant.Read, cancellationToken))
                return AccessErrors.Wrong;
            return response;
        });
}
