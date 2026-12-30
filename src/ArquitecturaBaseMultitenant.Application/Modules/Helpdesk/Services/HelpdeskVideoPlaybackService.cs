using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Una sesión vigente y D1 son necesarios al pedir un permiso y al entregar cada rango de ese mismo archivo.</summary>
internal sealed class HelpdeskVideoPlaybackService(IHelpdeskVideoSessionReader sessions, IRequestCacheGenerations generations,
    HelpdeskVideoPlaybackGuard playback, HelpdeskVideoProofGuard proofs, HelpdeskVideoPlatformGuard platform,
    HelpdeskVideoDeliveryGuard delivery, TimeProvider clock, ILogger<HelpdeskVideoPlaybackService> logger) : IHelpdeskVideoPlaybackService
{
    public Task<Result<HelpdeskVideoReceipt>> IssueAsync(Guid requestId, Guid fileId, TimeSpan lifetime, CancellationToken ct) =>
        OperationLog.RunQuietAsync<HelpdeskVideoReceipt>(logger, clock, "HelpdeskPlaybackIssue", async () =>
        {
            var session = await CurrentAsync(ct);
            if (session is null || lifetime <= TimeSpan.Zero || fileId == Guid.Empty || requestId == Guid.Empty)
                return HelpdeskRequestErrors.NotFound;
            var remaining = session.ExpiresAtUtc - clock.GetUtcNow().UtcDateTime;
            var ttl = lifetime < remaining ? lifetime : remaining;
            var issued = await ReadAsync<HelpdeskPlaybackGrant>(session, new(fileId, requestId), null, async target =>
            {
                var grant = await playback.IssueAsync(target, session.SessionId, ttl, ct);
                if (grant is null) return HelpdeskRequestErrors.NotFound;
                if (grant.ExpiresAtUtc > session.ExpiresAtUtc) grant = grant with { ExpiresAtUtc = session.ExpiresAtUtc };
                return grant;
            }, ct);
            return issued.IsSuccess ? proofs.Issue(issued.Value) : issued.Error;
        });

    public Task<Result<StoredFileResponse>> OpenAsync(Guid requestId, Guid fileId, string proof, CancellationToken ct) =>
        OperationLog.RunQuietAsync<StoredFileResponse>(logger, clock, "HelpdeskPlaybackOpen", async () =>
        {
            var session = await CurrentAsync(ct);
            if (session is null || fileId == Guid.Empty || requestId == Guid.Empty
                || proofs.Read(proof, session) is not { } grant || grant.Target.FileId != fileId
                || grant.Target.ResourceId != requestId || grant.ExpiresAtUtc <= clock.GetUtcNow().UtcDateTime)
                return HelpdeskRequestErrors.NotFound;
            return await ReadAsync(session, grant.Target, grant, target => playback.OpenAsync(target, session.SessionId, grant, ct), ct);
        });

    private async Task<Result<T>> ReadAsync<T>(HelpdeskVideoSession session, StoredFileReadTarget target,
        HelpdeskPlaybackGrant? proof, Func<StoredFileReadTarget, Task<Result<T>>> read, CancellationToken ct)
    {
        var result = session.Access == Access.Platform
            ? await platform.ReadAsync(session.UserId, target, read, ct)
            : await read(target);
        if (result.IsFailure) return result.Error;
        var transferred = false;
        try
        {
            var grant = proof ?? result.Value as HelpdeskPlaybackGrant;
            if (grant is null || await CurrentAsync(ct) != session || !HelpdeskVideoProofGuard.Matches(grant, session)
                || !await delivery.CanDeliverAsync(grant, ct) || grant.ExpiresAtUtc <= clock.GetUtcNow().UtcDateTime)
                return HelpdeskRequestErrors.NotFound;
            ct.ThrowIfCancellationRequested();
            transferred = true;
            return result;
        }
        finally
        {
            if (!transferred && result.Value is StoredFileResponse file) await file.Content.DisposeAsync();
        }
    }

    private async Task<HelpdeskVideoSession?> CurrentAsync(CancellationToken ct)
    {
        generations.RefreshOnNextRead();
        var session = await sessions.CurrentAsync(ct);
        if (session is null || session.SessionId == Guid.Empty || session.UserId == Guid.Empty
            || session.ExpiresAtUtc.Kind != DateTimeKind.Utc || session.ExpiresAtUtc <= clock.GetUtcNow().UtcDateTime)
            return null;
        return session.Access switch
        {
            Access.Business when session.TenantId is { } id && id != Guid.Empty => session,
            Access.Platform when session.TenantId is null => session,
            _ => null,
        };
    }
}
