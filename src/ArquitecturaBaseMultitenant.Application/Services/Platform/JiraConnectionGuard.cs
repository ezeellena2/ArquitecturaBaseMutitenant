using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>Comprueba al operador antes y después de consultar la cuenta externa y al confirmar el guardado.</summary>
internal sealed class JiraConnectionGuard(ICurrentUser actor, IPlatformPermissionService permissions, IPlatformSessionService sessions)
{
    private static readonly Error Denied = Error.Forbidden("Http.Forbidden", "Platform settings permission required.");

    internal async Task<Result<Operator>> CheckAsync(bool writing, CancellationToken ct)
    {
        if (actor.Access != Access.Platform || actor.UserId is not { } userId || actor.PlatformSessionId is not { } sessionId
            || actor.IntegrationCredentialId is not null
            || !await permissions.HasPermissionAsync(userId, PlatformPermissions.Settings.Manage, ct))
            return Denied;
        var valid = writing ? await sessions.RequireRecentProofAsync(ct) : await sessions.CheckSessionAsync(userId, sessionId, ct);
        return valid.IsSuccess ? new Operator(userId, sessionId) : valid.Error;
    }

    internal async Task<Result> RecheckAsync(Operator expected, CancellationToken ct)
    {
        var current = await CheckAsync(true, ct);
        if (current.IsFailure) return current.Error;
        return current.Value == expected ? Result.Success() : RequestErrors.ConcurrencyConflict;
    }

    internal sealed record Operator(Guid UserId, Guid SessionId);
}
