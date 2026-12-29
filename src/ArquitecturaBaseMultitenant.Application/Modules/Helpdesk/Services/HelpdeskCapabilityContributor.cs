using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Profile;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>En Plataforma la disponibilidad de Soporte es de la instalación, sin depender de una organización activa.</summary>
internal sealed class HelpdeskCapabilityContributor(ICurrentUser user, IPlatformPermissionService permissions)
    : IModuleCapabilityContributor
{
    public async Task<IReadOnlyList<ModuleCapabilityResponse>> ListAsync(CancellationToken cancellationToken)
    {
        if (user.Access != Access.Platform || user.UserId is not { } userId) return [];
        var manage = await permissions.HasPermissionAsync(userId, PlatformPermissions.Settings.Manage, cancellationToken);
        return [new ModuleCapabilityResponse(HelpdeskFeature.Key, Available: true, CanConfigure: manage, CanReadUsage: false)];
    }
}
