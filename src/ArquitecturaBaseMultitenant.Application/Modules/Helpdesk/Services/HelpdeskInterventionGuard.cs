using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Application.Services.Platform;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Fija operador, sesión y organización antes de consultar Jira. La espera del proveedor o del bloqueo no da permisos.</summary>
internal sealed class HelpdeskInterventionGuard(ICurrentUser current, IPlatformPermissionService permissions,
    IPlatformSessionService sessions, IRequestCacheGenerations generations, PlatformActionGuard platform,
    IPlatformHelpdeskReader inbox, HelpdeskSyncGuard enabled, HelpdeskAvailability installed)
{
    internal sealed record AccessScope(Guid Actor, Guid Session, PlatformHelpdeskRequestResponse Ticket, bool Writing);

    internal async Task<Result<T>> RunAsync<T>(Guid id, bool writing, Func<AccessScope, Task<Result<T>>> run, CancellationToken ct)
    {
        if (!installed.IsEnabled) return HelpdeskRequestErrors.NotFound;
        if (current.UserId is not { } actor || current.PlatformSessionId is not { } session)
            return HelpdeskAccessGuard.Forbidden;
        var access = await CheckAsync(actor, session, writing, ct);
        if (access.IsFailure) return access.Error;
        if (id == Guid.Empty || await inbox.FindAsync(id, ct) is not { } ticket || ticket.Id != id)
            return HelpdeskRequestErrors.NotFound;

        var evidence = new SecurityEventChanges();
        evidence.AddSubject("helpdeskRequest", id);
        evidence.AddBoolean("helpdeskPrivate", null, ticket.IsPrivate);
        var reason = HelpdeskTexts.Get("Platform.HelpdeskRequestReadReason", CultureInfo.CurrentUICulture);
        var entered = await platform.EnterBusinessAsync(ticket.OrganizationId, reason, ct, PlatformPermissions.Helpdesk.Manage, evidence);
        if (entered.IsFailure) return entered.Error.Type == ErrorType.NotFound ? HelpdeskRequestErrors.NotFound : entered.Error;
        using var lease = entered.Value;
        if (lease.OperatorId != actor) return HelpdeskAccessGuard.Forbidden;
        return await run(new(actor, session, ticket, writing));
    }

    internal async Task<Result> RecheckAsync(AccessScope scope, CancellationToken ct)
    {
        generations.RefreshOnNextRead();
        if (enabled.TenantId != scope.Ticket.OrganizationId || !await enabled.IsEnabledAsync(ct)
            || await inbox.FindAsync(scope.Ticket.Id, ct) != scope.Ticket) return HelpdeskRequestErrors.NotFound;
        return await CheckAsync(scope.Actor, scope.Session, scope.Writing, ct);
    }

    private async Task<Result> CheckAsync(Guid actor, Guid session, bool writing, CancellationToken ct)
    {
        generations.RefreshOnNextRead();
        if (current.Access != Access.Platform || current.UserId != actor || current.PlatformSessionId != session
            || current.IntegrationCredentialId is not null || actor == Guid.Empty || session == Guid.Empty)
            return HelpdeskAccessGuard.Forbidden;
        var effective = await permissions.GetPermissionsAsync(actor, ct);
        if (!effective.Contains(PlatformPermissions.Helpdesk.Read) || !effective.Contains(PlatformPermissions.Helpdesk.Manage))
            return HelpdeskAccessGuard.Forbidden;
        return writing ? await sessions.RequireRecentProofAsync(ct) : await sessions.CheckSessionAsync(actor, session, ct);
    }
}
