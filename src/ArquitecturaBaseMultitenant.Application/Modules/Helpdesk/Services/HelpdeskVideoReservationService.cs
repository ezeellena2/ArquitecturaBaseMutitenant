using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>La cuenta serializa la última plaza y las renovaciones en todas las réplicas. No abre el almacén al reservar.</summary>
internal sealed class HelpdeskVideoReservationService(HelpdeskAccessGuard access, HelpdeskSubmissionGuard submission,
    IHelpdeskVideoRepository videos, IFileUploadGrants destinations, IDurableIdempotencyWriter durable,
    IUnitOfWork unitOfWork, TimeProvider clock, ILogger<HelpdeskVideoReservationService> logger) : IHelpdeskVideoReservationService
{
    public Task<Result<IdempotentReplayResponse<HelpdeskVideoGrantResponse>>> ReserveAsync(long byteLength, string mediaType,
        Guid? previousGrantId, CancellationToken ct) =>
        OperationLog.RunAsync<IdempotentReplayResponse<HelpdeskVideoGrantResponse>>(logger, clock, "HelpdeskVideoReserve", async () =>
        {
            var actor = await access.CheckRequesterAsync(ct);
            if (actor.IsFailure) return actor.Error;
            var member = actor.Value;
            var owner = HelpdeskVideoUploadGuard.Owner(member);
            var saved = await unitOfWork.ExecuteInTransactionAsync<Result<IdempotentReplayResponse<HelpdeskVideoGrantResponse>>>(async token =>
            {
                if (await submission.LockAccountAsync(member.UserId, token) is { } inactive) return inactive;
                if (!await CurrentAsync(member, token)) return HelpdeskAccessGuard.Forbidden;
                var limits = await videos.LimitsAsync(token);
                if (limits is null || !limits.Allows(byteLength, mediaType)) return HelpdeskRequestErrors.FilesUnavailable;

                FileUploadGrant? previous = null;
                if (previousGrantId is { } id)
                {
                    previous = await videos.FindAsync(id, latest: true, token);
                    if (previous is null || previous.Owner != owner || previous.ByteLength != byteLength || previous.MediaType != mediaType)
                        return HelpdeskRequestErrors.NotFound;
                }

                var nowUtc = StoredInstant.Truncate(clock.GetUtcNow().UtcDateTime);
                var reserved = new FileUploadGrant(Guid.CreateVersion7(), owner, byteLength, mediaType,
                    StoredInstant.Truncate(nowUtc.Add(limits.Lifetime)));
                var grant = destinations.Resolve(reserved, previous);
                if (grant is null) return HelpdeskRequestErrors.FilesUnavailable;
                if (grant == reserved)
                {
                    var limited = await videos.FindLimitingGrantAsync(member.UserId, nowUtc.AddHours(-1), limits.GrantsPerHour, token);
                    if (limited is { } atUtc)
                        return HelpdeskRequestErrors.HourlyLimitReached((int)Math.Ceiling((atUtc.AddHours(1) - nowUtc).TotalSeconds));
                }
                else if (grant != previous) return HelpdeskRequestErrors.FilesUnavailable;

                if (!await CurrentAsync(member, token)) return HelpdeskAccessGuard.Forbidden;
                if (grant == reserved) videos.Add(grant, previous?.GrantId, nowUtc);
                durable.Bind(HelpdeskVideoIdempotencyContributor.ReferenceKind, grant.GrantId);
                return HelpdeskVideoIdempotencyContributor.Response(HelpdeskVideoGrantResponse.From(grant));
            }, CommitPolicy.OnSuccess, ct);
            if (saved.IsSuccess && !await CurrentAsync(member, ct)) return HelpdeskAccessGuard.Forbidden;
            return saved;
        });

    public Task<Result<HelpdeskVideoGrantResponse>> GetReceiptAsync(Guid grantId, CancellationToken ct) =>
        OperationLog.RunQuietAsync<HelpdeskVideoGrantResponse>(logger, clock, "HelpdeskVideoReceipt", async () =>
        {
            var actor = await access.CheckRequesterAsync(ct);
            if (actor.IsFailure) return actor.Error;
            var grant = await videos.FindAsync(grantId, latest: false, ct);
            if (grant is null || grant.GrantId != grantId || grant.Owner != HelpdeskVideoUploadGuard.Owner(actor.Value)
                || !await CurrentAsync(actor.Value, ct)) return HelpdeskRequestErrors.NotFound;
            return HelpdeskVideoGrantResponse.From(grant);
        });

    private async Task<bool> CurrentAsync(HelpdeskMemberAccess member, CancellationToken ct)
    {
        var current = await access.CheckRequesterAsync(ct);
        return current.IsSuccess && member.SamePeriod(current.Value);
    }
}
