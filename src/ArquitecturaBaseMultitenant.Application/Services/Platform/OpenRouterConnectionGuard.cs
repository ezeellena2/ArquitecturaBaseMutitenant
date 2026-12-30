using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>Vincula la operación al mismo operador y sesión, incluso al volver de una espera externa.</summary>
internal sealed class OpenRouterConnectionGuard(ICurrentUser user, IPlatformPermissionService permissions, IPlatformSessionService sessions)
{
    internal sealed record Actor(Guid OperatorId, Guid SessionId);

    private static readonly Error Denied = Error.Forbidden("Http.Forbidden", "Platform settings permission required.");

    internal async Task<Result<Actor>> AuthorizeAsync(bool recent, CancellationToken ct, Actor? expected = null)
    {
        if (user is not { Access: Access.Platform, UserId: { } id, PlatformSessionId: { } session, IntegrationCredentialId: null }
            || id == Guid.Empty || session == Guid.Empty)
            return Denied;

        var actor = new Actor(id, session);
        if (expected is not null && actor != expected) return Denied;
        if (!await permissions.HasPermissionAsync(id, PlatformPermissions.Settings.Manage, ct)) return Denied;
        var valid = recent
            ? await sessions.RequireRecentProofAsync(ct)
            : await sessions.CheckSessionAsync(id, session, ct);
        if (valid.IsFailure) return valid.Error;
        return user.Access == Access.Platform && user.UserId == id && user.PlatformSessionId == session
            && user.IntegrationCredentialId is null ? actor : Denied;
    }
}
