using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormDocumentOfferSource(IFormDocumentRepository documents, IFormDocumentRecordReader records, IFormRecordRepository forms,
    IStoredFileReader files, FormDocumentReadingPolicy reading, FormDocumentConfirmationPolicy confirmation,
    TimeProvider clock) : IStructuredDocumentOfferSource
{
    public async Task<StructuredDocumentOffer?> LockDocumentOfferAsync(StructuredDocumentOfferReference source, Guid channelId,
        Guid conversationId, CancellationToken ct)
    {
        if (await documents.FindSnapshotAsync(source.DocumentId, ct) is not { } candidate || !Matches(candidate, source, conversationId)
            || await confirmation.LockAsync(candidate, candidate.DuplicateSignature, ct) is not { } current
            || current.Version != candidate.Version || !Matches(current, source, conversationId)) return null;

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var limits = await reading.EffectiveLimitsAsync(ct);
        if (current.ProposalExpiryUtc(limits.ProposedExpiryDays) is not { } expires || expires <= nowUtc
            || await reading.FindReclassificationOriginAsync(current, ct) is not { } origin || origin.ChannelId != channelId
            || !await reading.CanInvokeProviderAsync(origin, ct)
            || current.VersionId is not { } versionId || current.DefinitionId is not { } definitionId
            || await forms.LockStateAsync(definitionId, ct) is not { } state || !FormAvailabilityPolicy.IsAvailable(state)
            || state.ActiveVersionId != versionId
            || await forms.GetVersionAsync(versionId, ct) is not { AppOnly: false, PublishedWithoutNumber: false } version
            || version.ReadReading() is not { } rules || await reading.FindCandidateAsync(definitionId, origin.Sender, ct) is not { } form
            || form.Model.VersionId != versionId || await records.FindDuplicateAsync(current, current.DuplicateSignature, ct) is not null
            || await files.FindRetainedAsync(FormDocument.FileUse, new(current.FileId, current.Id), ct) is not { } original) return null;

        var parsed = FormDocumentRecordValuePolicy.Parse(current, version, origin.Sender, answers: null);
        if (parsed.IsFailure) return null;
        var labels = version.ReadQuestions().ToDictionary(question => question.FieldId, question => question.Label);
        var prefill = parsed.Value.Values.Where(value => labels.ContainsKey(value.FieldId)).ToArray();
        var attachment = rules.AttachmentFieldId is { } field
            ? new StructuredDocumentAttachment(current.Id, field, original.FileName) : null;
        return new(source, origin, definitionId, versionId, version.Number, form.Model.Name, prefill,
            prefill.ToDictionary(item => item.FieldId, item => labels[item.FieldId]), attachment)
        {
            Summary = FormDocumentDetailBuilder.Summary(current.Proposed),
            Explanation = ExplanationOf(current.Read, versionId, origin.ChannelId, source.ProposedAtUtc),
        };
    }

    public async Task<StructuredDocumentAttachment?> LockDocumentResendAttachmentAsync(StructuredDocumentResendSource source, CancellationToken ct)
    {
        if (await documents.FindSnapshotAsync(source.DocumentId, ct) is not { } candidate || candidate.ConversationId != source.ConversationId
            || await confirmation.LockAsync(candidate, candidate.DuplicateSignature, ct) is not { } current
            || current.Version != candidate.Version || current.VersionId != source.VersionId || current.State != FormDocumentState.Proposed
            || current.RecordId is not null || current.DuplicateOfId is not null || current.ExtractionOperationId is not null)
            return null;

        var limits = await reading.EffectiveLimitsAsync(ct);
        if (current.ProposalExpiryUtc(limits.ProposedExpiryDays) is not { } expires || expires <= clock.GetUtcNow().UtcDateTime
            || await reading.FindReclassificationOriginAsync(current, ct) is not { } origin || origin.ChannelId != source.ChannelId
            || origin.Sender != source.Recipient || await forms.GetVersionAsync(source.VersionId, ct) is not { } version
            || version.ReadReading()?.AttachmentFieldId != source.AttachmentFieldId
            || await files.FindRetainedAsync(FormDocument.FileUse, new(current.FileId, current.Id), ct) is not { } original)
            return null;

        return new StructuredDocumentAttachment(current.Id, source.AttachmentFieldId, original.FileName);
    }

    internal static string? ExplanationOf(string? read, Guid versionId, Guid channelId, DateTime proposedAtUtc) =>
        FormDocumentReadingWriter.ReadClassification(read)?.OfferExplanation is { } sealedExplanation
            && sealedExplanation.VersionId == versionId && sealedExplanation.ChannelId == channelId
            && StoredInstant.Truncate(sealedExplanation.ProposedAtUtc) == StoredInstant.Truncate(proposedAtUtc)
            ? DocumentExplanationPolicy.Clean(sealedExplanation.Text) : null;

    private static bool Matches(FormDocument document, StructuredDocumentOfferReference source, Guid conversationId) =>
        document.ConversationId == conversationId && document.State == FormDocumentState.Proposed
        && document.RecordId is null && document.DuplicateOfId is null && document.ReviewedValues is null
        && document.ExtractionOperationId is null && !document.IsSpreadsheetContainer
        && StoredInstant.Truncate(document.LastChangedAtUtc) == StoredInstant.Truncate(source.ProposedAtUtc);
}
