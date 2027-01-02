using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Entrega el comprobante de la reapertura solo a quien todavía atiende esa bandeja y puede ver sus documentos.</summary>
internal sealed class FormDocumentReopenReplayContributor(IIdempotentRequestContext context, IFormDocumentRepository documents,
    FormDocumentRecordPolicy policy) : IDurableIdempotencyContributor
{
    public string Kind => FormDocumentReopenReceipts.ReferenceKind;

    public async Task<Result<IdempotentReplayResponse>> ReplayAsync(Guid targetId, CancellationToken ct)
    {
        if (context.ActionCaller is null || await documents.FindSnapshotAsync(targetId, ct) is not { } document)
            return CapabilityErrors.NotAvailable;
        var allowed = await policy.AuthorizeAsync(document.Inbox, ct);
        return allowed.IsFailure ? allowed.Error : FormDocumentReopenReceipts.Saved(targetId);
    }
}
