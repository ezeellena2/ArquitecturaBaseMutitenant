using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed record PreparedFormAutoLoad(FormDocument Document, FormVersion Version,
    StructuredDocumentOrigin Origin, StructuredRecordCapture Capture, string? Signature)
{
    internal int MaxFileBytes { get; init; }
    internal string? AccountCulture { get; init; }

    public override string ToString() => nameof(PreparedFormAutoLoad);
}

internal sealed class FormAutoLoadGuard(IFormDocumentRepository documents, IFormDocumentRecordReader records, IFormRecordRepository forms,
    FormDocumentConfirmationPolicy confirmation, FormDocumentReadingPolicy reading, IFormAutoLoadHistoryReader history,
    IStructuredRecordActionChannel channel, FormSettingsResolver settings)
{
    internal async Task<PreparedFormAutoLoad?> FindAsync(AutoLoadFormDocument job, CancellationToken ct)
    {
        if (!reading.Owns(job.TenantId) || await documents.FindSnapshotAsync(job.DocumentId, ct) is not { } document
            || !SameProposal(document, job) || document.DefinitionId is not { } definitionId || document.VersionId is not { } versionId
            || await forms.GetDefinitionAsync(definitionId, ct) is not { AutoLoad: true }) return null;

        return await PrepareAsync(job, document, versionId, ct);
    }

    internal async Task<PreparedFormAutoLoad?> LockAndVerifyAsync(AutoLoadFormDocument job, PreparedFormAutoLoad prepared,
        DateTime nowUtc, CancellationToken ct)
    {
        // La captura del Flow toma el chat antes de tocar un documento. Respetamos ese orden también para emitir el aviso.
        var reach = await channel.LockDocumentOriginAsync(prepared.Origin, ct);
        if (!reach.HasChat || reach.WindowOpenUntilUtc is not { } until || until <= nowUtc
            || await channel.HasDocumentOfferAsync(prepared.Origin.ConversationId, job.DocumentId, ct)
            || await confirmation.LockAsync(prepared.Document, prepared.Signature, ct) is not { } current
            || current.Version != prepared.Document.Version || !SameProposal(current, job)) return null;

        var limits = await settings.EffectiveDocumentLimitsAsync(ct);
        if (current.ProposalExpiryUtc(limits.ProposedExpiryDays) is not { } expires
            || expires <= nowUtc || !await reading.CanReadOriginAsync(prepared.Origin, ct)) return null;

        // Guardar el interruptor, publicar y corregir una respuesta toman esta misma fila de estado.
        var definitionId = prepared.Version.DefinitionId;
        if (await forms.LockStateAsync(definitionId, ct) is not { } state || !FormAvailabilityPolicy.IsAvailable(state)
            || state.ActiveVersionId != prepared.Version.Id || await forms.GetDefinitionAsync(definitionId, ct) is not { AutoLoad: true }) return null;

        if (await records.FindDuplicateAsync(current, prepared.Signature, ct) is not null) return null;
        var checkedFields = prepared.Capture.Values.Select(value => value.FieldId).ToArray();
        var latest = await history.LatestManualCorrectionsAsync(definitionId, prepared.Version.Id, checkedFields,
            FormAutoLoadPolicy.RequiredCleanConfirmations, ct);
        return FormAutoLoadPolicy.HasCleanHistory(latest)
            ? prepared with { Document = current, MaxFileBytes = await ResolveFileLimitAsync(prepared.Version, ct), AccountCulture = reach.AccountCulture }
            : null;
    }

    private async Task<PreparedFormAutoLoad?> PrepareAsync(AutoLoadFormDocument job, FormDocument document, Guid versionId, CancellationToken ct)
    {
        if (await forms.GetVersionAsync(versionId, ct) is not { AppOnly: false, PublishedWithoutNumber: false } version
            || version.DefinitionId != document.DefinitionId || version.ReadReading() is not { } rules
            || Sender(document) is not { } sender)
            return null;

        var questions = version.ReadQuestions();
        if (!FormAutoLoadPolicy.CanEnable(rules, questions) || !FormAutoLoadPolicy.HasValidProposal(document, rules, questions)) return null;
        var parsed = FormDocumentRecordValuePolicy.Parse(document, version, sender, answers: null);
        if (parsed.IsFailure) return null;

        var capture = parsed.Value with
        {
            SourceKey = StructuredRecordCapture.DocumentSourceKey(document.Id),
            SubmittedAtUtc = document.ReceivedAtUtc,
            SourceDocumentId = document.Id,
            SourceConversationId = document.ConversationId,
            SourceAttachmentFieldId = rules.AttachmentFieldId,
        };
        var signature = confirmation.Sign(version, rules, capture, FormRecord.WebChannel);
        return signature.IsFailure ? null : new PreparedFormAutoLoad(document, version,
            new StructuredDocumentOrigin(job.ChannelId, document.ConversationId, document.SourceMessageId, document.FileId, document.CompanyId, sender),
            capture, signature.Value);
    }

    private async Task<int> ResolveFileLimitAsync(FormVersion version, CancellationToken ct) =>
        Math.Min(version.ReadMaxFileBytes(), await settings.EffectiveMaxFileMiBAsync(ct) * FormFileLimits.BytesPerMiB);

    private static bool SameProposal(FormDocument document, AutoLoadFormDocument job) =>
        document.State == FormDocumentState.Proposed && document.RecordId is null && document.DuplicateOfId is null
        && !document.IsSpreadsheetContainer && document.ReviewedValues is null && document.ExtractionOperationId is null
        && document.CandidateDefinitionIds is [var match] && document.DefinitionId == match
        && StoredInstant.Truncate(document.LastChangedAtUtc) == StoredInstant.Truncate(job.ProposedAtUtc);

    private static StructuredRecipient? Sender(FormDocument document) => (document.Inbox, document.SenderUserId, document.SenderContactId) switch
    {
        (FormDocumentInbox.Internal, { } user, null) => StructuredRecipient.Member(user),
        (FormDocumentInbox.Customers, null, { } contact) => StructuredRecipient.Contact(contact),
        _ => null,
    };
}
