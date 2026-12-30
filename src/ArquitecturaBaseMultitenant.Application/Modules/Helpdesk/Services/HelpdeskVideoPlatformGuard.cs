using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Application.Services.Platform;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>La bandeja determina la organización. La auditoría se confirma antes del ámbito privado de cada lectura.</summary>
internal sealed class HelpdeskVideoPlatformGuard(PlatformHelpdeskAccessGuard access, PlatformActionGuard platform,
    IPlatformHelpdeskReader inbox, IHelpdeskRequestReader requests, IRequestCacheGenerations generations)
{
    internal async Task<Result<T>> ReadAsync<T>(Guid operatorId, StoredFileReadTarget target,
        Func<StoredFileReadTarget, Task<Result<T>>> read, CancellationToken ct)
    {
        if (!await AuthorizedAsync(operatorId, ct)) return HelpdeskAccessGuard.Forbidden;
        var ticket = await inbox.FindAsync(target.ResourceId, ct);
        if (ticket is null || ticket.Id != target.ResourceId || ticket.OrganizationId == Guid.Empty
            || target.ParentId is { } expected && expected != ticket.OrganizationId) return HelpdeskRequestErrors.NotFound;

        var evidence = new SecurityEventChanges();
        evidence.AddSubject("helpdeskRequest", ticket.Id);
        evidence.AddSubject("helpdeskVideo", target.FileId);
        evidence.AddBoolean("helpdeskPrivate", null, ticket.IsPrivate);
        var reason = HelpdeskTexts.Get("Platform.HelpdeskRequestReadReason", CultureInfo.CurrentUICulture);
        var entered = await platform.EnterBusinessAsync(ticket.OrganizationId, reason, ct, PlatformPermissions.Helpdesk.Read, evidence);
        if (entered.IsFailure) return entered.Error.Type == ErrorType.NotFound ? HelpdeskRequestErrors.NotFound : entered.Error;
        using var lease = entered.Value;
        if (lease.OperatorId != operatorId) return HelpdeskAccessGuard.Forbidden;

        var link = await requests.FindCaptureScopeAsync(ticket.Id, target.FileId, ct);
        if (link is null || link.Scope.TenantId != ticket.OrganizationId
            || (link.Scope.Visibility == HelpdeskVisibility.Private) != ticket.IsPrivate) return HelpdeskRequestErrors.NotFound;
        var result = await read(target with { ParentId = ticket.OrganizationId });
        if (result.IsFailure) return result.Error;

        var accepted = false;
        try
        {
            generations.RefreshOnNextRead();
            if (ticket != await inbox.FindAsync(ticket.Id, ct)
                || link != await requests.FindCaptureScopeAsync(ticket.Id, target.FileId, ct)
                || !await AuthorizedAsync(operatorId, ct)) return HelpdeskRequestErrors.NotFound;
            accepted = true;
            return result;
        }
        finally
        {
            if (!accepted && result.Value is StoredFileResponse file) await file.Content.DisposeAsync();
        }
    }

    private async Task<bool> AuthorizedAsync(Guid operatorId, CancellationToken ct)
    {
        var actor = await access.CheckAsync(ct);
        return actor.IsSuccess && actor.Value == operatorId;
    }
}
