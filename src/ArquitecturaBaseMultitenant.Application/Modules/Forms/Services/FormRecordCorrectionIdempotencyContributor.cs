using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormRecordCorrectionIdempotencyContributor(FormRecordMutationGuard access, IFormRecordRepository records,
    IFormReader forms) : IDurableIdempotencyContributor
{
    internal const string ReferenceKind = "forms:correction";
    private const string OwnPrefix = "correction:own:";
    private const string OrganizationPrefix = "correction:org:";

    public string Kind => ReferenceKind;

    public async Task<Result<IdempotentReplayResponse>> ReplayAsync(Guid targetId, CancellationToken ct)
    {
        if (await records.FindAsync(targetId, ct) is not { CorrectionOfRecordId: not null } record) return FormRecordErrors.NotFound;
        var own = record.SourceKey.StartsWith(OwnPrefix, StringComparison.Ordinal);
        var actor = await access.AuthorizeAsync(own, lockAccount: false, ct);
        if (actor.IsFailure) return actor.Error;
        if ((own && record.RespondentUserId != actor.Value) || !record.SourceKey.StartsWith(SourcePrefix(own, actor.Value), StringComparison.Ordinal))
            return FormRecordErrors.NotFound;
        var stored = (await forms.ListRecordsByIdsAsync([targetId], ct)).SingleOrDefault();
        return stored is null ? FormRecordErrors.NotFound : Response(stored, record.Version);
    }

    internal static string SourcePrefix(bool own, Guid actor) => $"{(own ? OwnPrefix : OrganizationPrefix)}{actor:N}:";

    internal static IdempotentReplayResponse<FormRecordCorrectedResponse> Response(FormStoredRecordSnapshotRow record, uint version) =>
        IdempotentReplayResponse.Json(ReferenceKind, record.RecordId, 200,
            new FormRecordCorrectedResponse(record.RecordId, FormRecord.FormatDisplayNumber(record.Prefix, record.Number),
                record.SubmittedAtUtc, FormRecordSubmissionReceiptBuilder.Calculations(record), version));
}
