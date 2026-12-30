using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Relee el permiso original sin renovar su plazo ni descontar otra unidad de la cuota.</summary>
internal sealed class HelpdeskVideoIdempotencyContributor(IHelpdeskVideoReservationService service) : IDurableIdempotencyContributor
{
    internal const string ReferenceKind = "helpdesk:video-grant";
    public string Kind => ReferenceKind;

    public async Task<Result<IdempotentReplayResponse>> ReplayAsync(Guid targetId, CancellationToken ct)
    {
        var receipt = await service.GetReceiptAsync(targetId, ct);
        return receipt.IsSuccess ? Response(receipt.Value) : receipt.Error;
    }

    internal static IdempotentReplayResponse<HelpdeskVideoGrantResponse> Response(HelpdeskVideoGrantResponse receipt) =>
        IdempotentReplayResponse.Json(ReferenceKind, receipt.GrantId, 200, receipt);
}
