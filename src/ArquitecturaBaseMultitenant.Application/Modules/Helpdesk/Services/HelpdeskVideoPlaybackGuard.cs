using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Solo el adaptador autenticado aporta la sesión y el plazo. El permiso permanece del lado del servidor.</summary>
internal sealed class HelpdeskVideoPlaybackGuard(HelpdeskAccessGuard access, ICurrentUser user, HelpdeskVideoUseContributor videos,
    IStoredFileReader files, IFileRangeReader ranges, TimeProvider clock)
{
    public async Task<HelpdeskPlaybackGrant?> IssueAsync(StoredFileReadTarget target, Guid sessionId, TimeSpan lifetime, CancellationToken ct)
    {
        if (sessionId == Guid.Empty || lifetime <= TimeSpan.Zero || target.FileId == Guid.Empty || target.ResourceId == Guid.Empty
            || await ViewerAsync(target, ct) is not { } viewer || !await videos.CanReadAsync(target, ct)
            || await files.FindActiveAsync(HelpdeskVideoUseContributor.Use, target.FileId, ct) is not { } file
            || videos.DeliveryFor(file.MediaType) != StoredFileDelivery.InlineWithRanges) return null;

        return new(target, viewer, sessionId, clock.GetUtcNow().UtcDateTime.Add(lifetime));
    }

    public Task<Result<StoredFileResponse>> OpenAsync(StoredFileReadTarget target, Guid sessionId,
        HelpdeskPlaybackGrant grant, CancellationToken ct)
    {
        async Task<bool> StillValidAsync(CancellationToken token) =>
            sessionId != Guid.Empty && sessionId == grant.SessionId && target == grant.Target
            && grant.Viewer == await ViewerAsync(target, token) && clock.GetUtcNow().UtcDateTime < grant.ExpiresAtUtc;

        return ranges.OpenAsync(new(HelpdeskVideoUseContributor.Use, target, StillValidAsync, HelpdeskRequestErrors.NotFound), ct);
    }

    private async Task<HelpdeskPlaybackViewer?> ViewerAsync(StoredFileReadTarget target, CancellationToken ct)
    {
        if (target.ParentId is { } tenantId)
            return user.Access == Access.Platform && user.UserId is { } operatorId && operatorId != Guid.Empty
                ? new(tenantId, operatorId, null) : null;

        var member = await access.CheckMemberAsync(ct);
        return member.IsSuccess ? new(member.Value.TenantId, member.Value.UserId, member.Value.PeriodId) : null;
    }
}
