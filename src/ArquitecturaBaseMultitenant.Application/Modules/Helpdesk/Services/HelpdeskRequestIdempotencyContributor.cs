using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Para recuperar un recibo no alcanza con poder leer el pedido. Debe seguir siendo propio del período actual.</summary>
internal sealed class HelpdeskRequestIdempotencyContributor(IHelpdeskRequestQueryService queries) : IDurableIdempotencyContributor
{
    internal const string ReferenceKind = "helpdesk:request";
    public string Kind => ReferenceKind;

    public async Task<Result<IdempotentReplayResponse>> ReplayAsync(Guid targetId, CancellationToken ct)
    {
        var receipt = await queries.GetOwnReceiptAsync(targetId, ct);
        return receipt.IsSuccess ? Response(targetId, receipt.Value.Title) : receipt.Error;
    }

    internal static IdempotentReplayResponse<HelpdeskCreatedResponse> Response(Guid id, string title) =>
        IdempotentReplayResponse.Json(ReferenceKind, id, 202, new HelpdeskCreatedResponse(id, title, HelpdeskRequestStatus.Received));
}
