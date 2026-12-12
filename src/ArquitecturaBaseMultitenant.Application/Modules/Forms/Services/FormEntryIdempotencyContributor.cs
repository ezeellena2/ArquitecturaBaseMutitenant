using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormEntryIdempotencyContributor(FormEntryAccessGuard access, IFormReader forms)
    : IDurableIdempotencyContributor
{
    internal const string ReferenceKind = "forms:entry";
    public string Kind => ReferenceKind;

    public async Task<Result<IdempotentReplayResponse>> ReplayAsync(Guid targetId, CancellationToken ct)
    {
        var member = await access.CheckMemberAsync(ct);
        if (member.IsFailure) return member.Error;

        var record = (await forms.ListRecordsByIdsAsync([targetId], ct)).SingleOrDefault();
        if (record is null || record.RespondentUserId != member.Value || !record.SourceKey.StartsWith("web:", StringComparison.Ordinal))
            return FormRecordErrors.NotFound;

        return Response(record);
    }

    internal static IdempotentReplayResponse<FormEntrySubmittedResponse> Response(FormStoredRecordSnapshotRow record)
    {
        var receipt = new FormEntrySubmittedResponse(record.RecordId, FormRecord.FormatDisplayNumber(record.Prefix, record.Number),
            record.SubmittedAtUtc, FormRecordSubmissionReceiptBuilder.Calculations(record));
        return IdempotentReplayResponse.Json(ReferenceKind, record.RecordId, 201, receipt,
            $"/api/organization/forms/{record.DefinitionId:D}/own-records/{record.RecordId:D}");
    }
}
