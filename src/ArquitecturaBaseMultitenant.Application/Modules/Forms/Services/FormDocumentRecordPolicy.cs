using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed record FormDocumentRecordPreparation(FormDocument Document, FormVersion Version, FormReading Reading,
    StructuredRecordCapture Capture, Guid Reviewer, string? Signature, int MaxFileBytes)
{
    public override string ToString() => nameof(FormDocumentRecordPreparation);
}

internal sealed class FormDocumentRecordPolicy(IFormDocumentRepository documents, FormDocumentConfirmationPolicy confirmation,
    IFormRecordRepository records, IStructuredInboxAccess access, ICurrentUser user, IPermissionService permissions,
    FormSettingsResolver settings, IRequestCacheGenerations generations, TimeProvider clock)
{
    internal async Task<Result<FormDocumentRecordPreparation>> PrepareAsync(Guid documentId, FormDocumentRecordRequest request,
        CancellationToken ct)
    {
        var document = await documents.FindSnapshotAsync(documentId, ct);
        return document is null ? FormDocumentErrors.NotFound : await CheckAsync(document, request, ct);
    }

    internal async Task<Result<FormDocumentRecordPreparation>> LockAsync(FormDocumentRecordPreparation prepared, FormDocumentRecordRequest request,
        IReadOnlyList<StructuredCapturedFile> uploaded, CancellationToken ct)
    {
        var signing = confirmation.Sign(prepared.Version, prepared.Reading, prepared.Capture with { Files = uploaded }, FormRecord.WebChannel);
        if (signing.IsFailure) return signing.Error;
        var document = await confirmation.LockAsync(prepared.Document, signing.Value, ct);
        if (document is null) return FormDocumentErrors.NotFound;
        if (document.Version != prepared.Document.Version || document.Sha256 != prepared.Document.Sha256)
            return RequestErrors.ConcurrencyConflict;
        var checkedAgain = await CheckAsync(document, request, ct);
        if (checkedAgain.IsFailure) return checkedAgain.Error;
        var current = checkedAgain.Value;
        return current with { Signature = signing.Value };
    }

    internal Task<bool> CanAttendAsync(FormDocumentInbox inbox, CancellationToken ct) =>
        access.CanAttendAsync(inbox == FormDocumentInbox.Internal ? StructuredConversationInbox.Internal : StructuredConversationInbox.Customers, ct);

    internal async Task<Result<Guid>> AuthorizeAsync(FormDocumentInbox inbox, CancellationToken ct)
    {
        // La autorización de entrada puede preceder a una espera por el documento.
        generations.RefreshOnNextRead();
        if (user is not { Access: Access.Business, UserId: { } reviewer }
            || !await permissions.HasPermissionAsync(reviewer, Permissions.Forms.RecordsRead, ct)
            || !await CanAttendAsync(inbox, ct))
            return FormDocumentErrors.InboxForbidden;
        return reviewer;
    }

    private async Task<Result<FormDocumentRecordPreparation>> CheckAsync(FormDocument document, FormDocumentRecordRequest request,
        CancellationToken ct)
    {
        var reviewer = await AuthorizeAsync(document.Inbox, ct);
        if (reviewer.IsFailure) return reviewer.Error;
        if (document.Version != request.Version) return RequestErrors.ConcurrencyConflict;
        var limits = await settings.EffectiveDocumentLimitsAsync(ct);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (!CanPass(document, limits, nowUtc)) return FormDocumentErrors.AlreadyResolved;
        if (document.VersionId is not { } versionId || await records.GetVersionAsync(versionId, ct) is not { } version
            || version.DefinitionId != document.DefinitionId || version.ReadReading() is not { } reading || Sender(document) is not { } sender)
            return FormDocumentErrors.NotFound;
        var answers = FormDocumentRecordValuePolicy.Parse(document, version, sender, request.Answers);
        if (answers.IsFailure) return answers.Error;
        var capture = answers.Value with
        {
            SubmittedAtUtc = StoredInstant.Truncate(nowUtc),
            SourceKey = StructuredRecordCapture.DocumentSourceKey(document.Id),
            SourceDocumentId = document.Id,
            SourceConversationId = document.ConversationId,
            SourceAttachmentFieldId = reading.AttachmentFieldId,
        };
        var maxBytes = Math.Min(version.ReadMaxFileBytes(), await settings.EffectiveMaxFileMiBAsync(ct) * FormFileLimits.BytesPerMiB);
        return new FormDocumentRecordPreparation(document, version, reading, capture, reviewer.Value, null, maxBytes);
    }

    private static bool CanPass(FormDocument document, FormDocumentLimits limits, DateTime nowUtc) =>
        document.RecordId is null && !document.IsSpreadsheetContainer && (document.State switch
        {
            FormDocumentState.Proposed => document.ProposalExpiryUtc(limits.ProposedExpiryDays) > nowUtc,
            FormDocumentState.Unclassified => document.UnclassifiedDeletionUtc(limits.DiscardedRetentionDays) > nowUtc,
            _ => false,
        });

    private static StructuredRecipient? Sender(FormDocument document) => (document.Inbox, document.SenderUserId, document.SenderContactId) switch
    {
        (FormDocumentInbox.Internal, { } member, null) => StructuredRecipient.Member(member),
        (FormDocumentInbox.Customers, null, { } contact) => StructuredRecipient.Contact(contact),
        _ => null,
    };
}
