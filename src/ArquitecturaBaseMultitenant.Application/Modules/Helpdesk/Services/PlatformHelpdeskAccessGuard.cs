using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Comprueba al operador y su permiso individual en cada consulta de la bandeja de Soporte.</summary>
internal sealed class PlatformHelpdeskAccessGuard(ICurrentUser currentUser, IPlatformPermissionService permissions,
    HelpdeskAvailability installed)
{
    internal async Task<Result<Guid>> CheckAsync(CancellationToken ct)
    {
        if (!installed.IsEnabled) return HelpdeskRequestErrors.NotFound;
        if (currentUser is not { Access: Access.Platform, UserId: { } actor, IntegrationCredentialId: null }
            || actor == Guid.Empty || !await permissions.HasPermissionAsync(actor, PlatformPermissions.Helpdesk.Read, ct))
            return HelpdeskAccessGuard.Forbidden;
        return actor;
    }
}
