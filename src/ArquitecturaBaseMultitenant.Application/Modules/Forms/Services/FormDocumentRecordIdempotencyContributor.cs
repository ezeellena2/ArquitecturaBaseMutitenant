using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormDocumentRecordIdempotencyContributor(IFormDocumentRecordReader documents,
    FormDocumentRecordPolicy policy) : IDurableIdempotencyContributor
{
    internal const string ReferenceKind = "forms:document";
    public string Kind => ReferenceKind;

    public async Task<Result<IdempotentReplayResponse>> ReplayAsync(Guid targetId, CancellationToken ct)
    {
        var document = await documents.FindReplayAsync(targetId, ct);
        if (document is null) return FormDocumentErrors.NotFound;
        var viewer = await policy.AuthorizeAsync(document.Inbox, ct);
        if (viewer.IsFailure) return viewer.Error;
        return viewer.Value == document.ReviewerId
            ? Response(targetId, FormRecord.FormatDisplayNumber(document.Prefix, document.Number), document.Version)
            : FormDocumentErrors.NotFound;
    }

    internal static IdempotentReplayResponse<FormDocumentRecordedResponse> Response(Guid recordId, string displayNumber, uint version) =>
        IdempotentReplayResponse.Json(ReferenceKind, recordId, 200, new FormDocumentRecordedResponse(recordId, displayNumber, version));
}
