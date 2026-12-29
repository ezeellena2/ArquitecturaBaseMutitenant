using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Reconstruye solo el comprobante de la misma integración. No consulta el contenido ni el estado del pedido.</summary>
internal sealed class HelpdeskIntegrationIdempotencyContributor(HelpdeskAccessGuard access, IHelpdeskRequestRepository requests)
    : IDurableIdempotencyContributor
{
    internal const string ReferenceKind = "helpdesk:integration";
    public string Kind => ReferenceKind;

    public async Task<Result<IdempotentReplayResponse>> ReplayAsync(Guid targetId, CancellationToken ct)
    {
        var actor = await access.CheckIntegrationAsync(ct);
        if (actor.IsFailure) return actor.Error;
        if (!await requests.HasReceiptAsync(targetId, actor.Value, ct)) return HelpdeskRequestErrors.NotFound;
        var recipient = await access.CheckIntegrationAsync(ct);
        if (recipient.IsFailure) return recipient.Error;
        return recipient.Value == actor.Value ? Receipt(targetId) : HelpdeskAccessGuard.Forbidden;
    }

    internal static IdempotentReplayResponse Receipt(Guid id) =>
        IdempotentReplayResponse.Json(ReferenceKind, id, 202, new
        {
            Id = id,
            Path = ReturnUrls.Request(id),
            Message = HelpdeskTexts.Get("Helpdesk.Integration.Receipt", CultureInfo.CurrentUICulture),
        });
}
