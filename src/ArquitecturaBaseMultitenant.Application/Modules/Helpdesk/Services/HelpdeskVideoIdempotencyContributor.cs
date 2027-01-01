using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Relee el permiso original sin renovar su plazo ni descontar otra unidad de la cuota.</summary>
internal sealed class HelpdeskVideoIdempotencyContributor(HelpdeskAccessGuard access,
    IHelpdeskVideoRepository videos) : IDurableIdempotencyContributor
{
    internal const string ReferenceKind = "helpdesk:video-grant";
    public string Kind => ReferenceKind;

    public async Task<Result<IdempotentReplayResponse>> ReplayAsync(Guid targetId, CancellationToken ct)
    {
        var actor = await access.CheckRequesterAsync(ct);
        if (actor.IsFailure) return actor.Error;
        var grant = await videos.FindAsync(targetId, latest: false, ct);
        if (grant is null || grant.GrantId != targetId || grant.Owner != HelpdeskVideoUploadGuard.Owner(actor.Value))
            return HelpdeskRequestErrors.NotFound;
        var current = await access.CheckRequesterAsync(ct);
        if (current.IsFailure || !actor.Value.SamePeriod(current.Value)) return HelpdeskRequestErrors.NotFound;
        return Response(HelpdeskVideoGrantResponse.From(grant));
    }

    internal static IdempotentReplayResponse<HelpdeskVideoGrantResponse> Response(HelpdeskVideoGrantResponse receipt) =>
        IdempotentReplayResponse.Json(ReferenceKind, receipt.GrantId, 200, receipt);
}
