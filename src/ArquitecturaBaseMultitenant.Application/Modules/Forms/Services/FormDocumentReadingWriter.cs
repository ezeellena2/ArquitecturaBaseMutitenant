using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Quotas;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Registra el resultado de la lectura y coordina la extracción o la elección del formulario por la persona.</summary>
internal sealed class FormDocumentReadingWriter(IFormDocumentRepository documents, FormDocumentQuotaGuard quotas,
    IMessageQueue queue, StoredFileWriter files, ITenantContext tenant, IPrivacyKeyHasher hashes, TimeProvider clock,
    FormDocumentSignaturePolicy signatures, FormDocumentNoticeIssuer liveNotices)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal async Task<Result<bool>> BeginAsync(Guid documentId, StructuredRecipient sender, string timeZoneId, CancellationToken ct,
        IStructuredDocumentReply? reply = null)
    {
        var document = await documents.GetForUpdateAsync(documentId, ct);
        if (document is not { State: FormDocumentState.Received, Read: null }) return false;
        if (document.ReadStartedAtUtc is not null) return true;

        var keys = await quotas.TryReserveAsync(sender, timeZoneId, ct);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (keys is not null) return document.BeginRead(JsonSerializer.Serialize(keys, Json), nowUtc);
        document.FinishUnread(FormDocumentUnreadReason.DailyLimit, nowUtc);
        liveNotices.Add();
        if (reply is not null) await reply.SendAsync(new(documentId, StructuredDocumentMessageKind.DailyLimit), ct);
        return false;
    }

    internal async Task<Result<bool>> MarkProviderAttemptAsync(Guid documentId, CancellationToken ct)
    {
        var document = await documents.GetForUpdateAsync(documentId, ct);
        return document?.MarkReadProviderAttempt(clock.GetUtcNow().UtcDateTime) == true;
    }

    internal async Task<Result> StopAsync(Guid documentId, FormDocumentUnreadReason? reason, bool onlyBeforeClassification, int? pageCount,
        Guid? operationId, bool pdfReadLimitExceeded, CancellationToken ct, IStructuredDocumentReply? reply = null,
        StructuredDocumentMessageKind? message = null)
    {
        var document = await documents.GetForUpdateAsync(documentId, ct);
        if (document is not { State: FormDocumentState.Received } || onlyBeforeClassification && document.Read is not null ||
            operationId is not null && document.ExtractionOperationId != operationId)
            return Result.Success();
        if (!pdfReadLimitExceeded && document is { ReadProviderAttemptedAtUtc: null, ReadQuotaKeysJson: { } keys })
            await quotas.ReleaseAsync(JsonSerializer.Deserialize<WindowQuotaKey[]>(keys, Json)
                ?? throw new InvalidOperationException("The admitted document must retain its quota keys."), ct);
        document.FinishUnread(reason, clock.GetUtcNow().UtcDateTime, pageCount);
        liveNotices.Add();
        if (reply is not null && message is { } kind) await reply.SendAsync(new(documentId, kind, Count: pageCount), ct);
        return Result.Success();
    }

    internal async Task<Result<bool>> SaveClassificationAsync(ReadFormDocument job, string hash, StructuredDocumentClassification classification,
        IReadOnlyList<FormDocumentCandidate> candidates, CancellationToken ct, IStructuredDocumentReply? reply = null)
    {
        await documents.LockHashAsync(hash, ct);
        var document = await documents.GetForUpdateAsync(job.DocumentId, ct);
        if (document is not { State: FormDocumentState.Received, Read: null }) return false;
        var duplicate = await documents.FindDuplicateAsync(document.Id, document.CompanyId, hash, ct);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var chosen = classification.DefinitionIds is [var only] ? candidates.SingleOrDefault(item => item.Model.DefinitionId == only) : null;
        var searchText = FormDocumentSearchTextBuilder.FromClassification(chosen?.Model.Name, classification);
        var similarityKey = classification.DefinitionIds.Count == 0 && duplicate is null ? SimilarityKey(classification.Topic) : null;
        var options = reply is not null && duplicate is null && chosen is null
            ? ReadingOptions(classification, candidates) : [];
        var sealedRead = options.Length == 0 ? classification : classification with
        {
            ChoiceVersions = options.ToDictionary(option => option.Model.DefinitionId, option => option.Model.VersionId),
        };
        if (!document.FinishClassified(hash, JsonSerializer.Serialize(sealedRead, Json), classification.DefinitionIds, duplicate, nowUtc,
            searchText, similarityKey, options.Length == 0 ? null : [.. options.Select(option => option.Model.DefinitionId)]))
            return false;
        liveNotices.Add();
        if (duplicate is null && chosen is not null &&
            document.ChooseReadCandidate(chosen.Model.DefinitionId, chosen.Model.VersionId, nowUtc) is { } operationId)
            await queue.SendAsync(new ExtractFormDocument(job.TenantId, job.DocumentId, job.ChannelId, operationId), ct);
        if (options.Length != 0 && reply is not null)
        {
            var kind = classification.DefinitionIds.Count == 0 ? StructuredDocumentMessageKind.ChooseUnknown : StructuredDocumentMessageKind.ChooseRecognition;
            await reply.SendAsync(new(document.Id, kind, [.. options.Select(option => option.Model.Name)])
            {
                ChoiceIcons = options.Any(option => option.Icon is not null) ? [.. options.Select(option => option.Icon)] : null,
            }, ct);
        }
        if (duplicate is { } previous && reply is not null) await SendDuplicateAsync(document, previous, reply, ct);
        return duplicate is null && classification.DefinitionIds.Count == 0 && options.Length == 0;
    }

    private async Task SendDuplicateAsync(FormDocument document, Guid previousId, IStructuredDocumentReply reply, CancellationToken ct)
    {
        var previous = await documents.FindOwnDuplicateNoticeAsync(previousId, document.SenderUserId, document.SenderContactId, ct);
        if (previous is { Number: { } number, Prefix: { } prefix, SubmittedAtUtc: { } submitted })
            await reply.SendAsync(new(document.Id, StructuredDocumentMessageKind.DuplicateConfirmed,
                Label: FormRecord.FormatDisplayNumber(prefix, number), DateUtc: submitted), ct);
        else if (previous?.State == FormDocumentState.Proposed)
            await reply.SendAsync(new(document.Id, StructuredDocumentMessageKind.DuplicateProposed, DateUtc: previous.ReceivedAtUtc,
                RelatedDocumentId: previousId), ct);
    }

    private static FormDocumentCandidate[] ReadingOptions(StructuredDocumentClassification classification,
        IReadOnlyList<FormDocumentCandidate> candidates) => string.IsNullOrWhiteSpace(classification.ReadText) ? []
        : [.. candidates.Where(candidate => !candidate.AppOnly && !candidate.PublishedWithoutNumber &&
            (classification.DefinitionIds.Count == 0 || classification.DefinitionIds.Contains(candidate.Model.DefinitionId)))
            .Take(StructuredDocumentMessage.MaxChoices)];

    internal async Task<Result> SaveExtractionAsync(ExtractFormDocument job, FormDocumentCandidate candidate,
        IReadOnlyList<FormDocumentCheckedValue> values, FormDocumentLimits limits, CancellationToken ct,
        IStructuredDocumentReply? reply = null, string? explanation = null)
    {
        var signature = Signature(candidate, values);
        if (signature is not null) await documents.LockSignaturesAsync([signature], ct);
        var document = await documents.GetForUpdateAsync(job.DocumentId, ct);
        if (document is null || document.ExtractionOperationId != job.OperationId) return Result.Success();
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var duplicate = signature is null ? (Guid?)null : await FindPreviousAsync(document, candidate.Model.DefinitionId, signature, ct);
        var reclassifying = job.TargetDefinitionId is not null;
        var previousSearch = document.SearchText;
        if (reclassifying)
            previousSearch = ReadClassification(document.Read) is { } read
                ? FormDocumentSearchTextBuilder.FromClassification(candidate.Model.Name, read) : candidate.Model.Name;
        var searchText = FormDocumentSearchTextBuilder.FromExtraction(previousSearch, candidate.Reading, values);
        var proposed = JsonSerializer.Serialize(values, Json);
        if (reclassifying)
        {
            document.CompleteReclassification(job.OperationId, candidate.Model.DefinitionId, candidate.Model.VersionId,
                proposed, nowUtc, limits, signature, duplicate, searchText);
            liveNotices.Add();
        }
        else if (document.FinishExtracted(job.OperationId, proposed, nowUtc, signature, duplicate, searchText,
            SealExplanation(document.Read, candidate.Model.VersionId, job.ChannelId, nowUtc, explanation)))
        {
            liveNotices.Add();
            if (duplicate is { } prior && reply is not null) await SendDuplicateAsync(document, prior, reply, ct);
            if (document.State == FormDocumentState.Proposed && !candidate.AppOnly)
                await queue.SendAsync(new AutoLoadFormDocument(job.TenantId, document.Id, job.ChannelId, nowUtc), ct);
        }
        return Result.Success();
    }

    internal async Task<Result> CancelReclassificationAsync(Guid documentId, Guid operationId, CancellationToken ct)
    {
        if (await documents.GetForUpdateAsync(documentId, ct) is { } document && document.ExtractionOperationId == operationId)
        {
            document.CancelReclassification(operationId);
            liveNotices.Add();
        }
        return Result.Success();
    }

    internal async Task<Result> SaveSpreadsheetAsync(ReadFormDocument job, string hash, FormDocumentCandidate candidate,
        IReadOnlyList<FormDocumentSheetValueRow> rows, int maximumAutomaticRows, CancellationToken ct, IStructuredDocumentReply? reply = null)
    {
        var signed = rows.Select(row => (Row: row, Signature: Signature(candidate, row.Values))).ToArray();
        var signatures = signed.Select(row => row.Signature).OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
        await documents.LockHashAsync(hash, ct);
        await documents.LockSignaturesAsync(signatures, ct);
        var document = await documents.GetForUpdateAsync(job.DocumentId, ct);
        if (document is not { State: FormDocumentState.Received, Read: null }) return Result.Success();
        var duplicate = await documents.FindDuplicateAsync(document.Id, document.CompanyId, hash, ct);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var definition = candidate.Model.DefinitionId;
        var classification = new StructuredDocumentClassification(rows.Count == 0 ? [] : [definition], string.Empty, null);
        if (!document.FinishClassified(hash, JsonSerializer.Serialize(classification, Json), classification.DefinitionIds, duplicate, nowUtc, candidate.Model.Name)
            || duplicate is not null) return Result.Success();
        var previous = await documents.ListSignaturesAsync(definition, document.CompanyId, document.Id, signatures, ct);
        var seen = new Dictionary<string, Guid>(previous, StringComparer.Ordinal);
        var resourceIds = new List<Guid>(rows.Count);
        var proposed = new List<Guid>(Math.Min(rows.Count, maximumAutomaticRows));
        foreach (var (row, key) in signed)
        {
            var serialized = JsonSerializer.Serialize(row.Values, Json);
            var read = new StructuredDocumentClassification([definition], serialized, null);
            Guid? prior = key is not null && seen.TryGetValue(key, out var first) ? first : null;
            var searchText = FormDocumentSearchTextBuilder.FromExtraction(candidate.Model.Name, candidate.Reading, row.Values);
            var entry = document.AddSpreadsheetRow(row.SourceRow, definition, candidate.Model.VersionId,
                JsonSerializer.Serialize(read, Json), serialized, prior, nowUtc, key, searchText);
            documents.Add(entry);
            resourceIds.Add(entry.Id);
            if (!candidate.AppOnly && proposed.Count < maximumAutomaticRows && entry.State == FormDocumentState.Proposed)
                proposed.Add(entry.Id);
            if (key is not null) seen.TryAdd(key, entry.Id);
        }
        if (!await files.TryRetainBatchAsync(document.FileId, FormDocument.FileUse, resourceIds, ct)) return FormDocumentErrors.NotFound;
        document.CompleteSpreadsheet(nowUtc);
        liveNotices.Add();
        if (proposed.Count > 0)
        {
            if (reply is not null) await reply.SendAsync(new(document.Id, StructuredDocumentMessageKind.SpreadsheetReceived,
                Count: rows.Count, Label: candidate.Model.Name), ct);
            await queue.SendAsync(new AutoLoadFormDocument(job.TenantId, proposed[0], job.ChannelId, nowUtc, proposed, rows.Count), ct);
        }
        return Result.Success();
    }

    internal static StructuredDocumentClassification? ReadClassification(string? json) => json is null
        ? null : JsonSerializer.Deserialize<StructuredDocumentClassification>(json, Json);

    internal static string? SealExplanation(string? read, Guid versionId, Guid channelId, DateTime nowUtc, string? explanation) =>
        DocumentExplanationPolicy.Clean(explanation) is { } text && ReadClassification(read) is { } classification
            ? JsonSerializer.Serialize(classification with { OfferExplanation = new(versionId, nowUtc, channelId, text) }, Json)
            : null;

    private async Task<Guid?> FindPreviousAsync(FormDocument document, Guid definition, string signature, CancellationToken ct)
    {
        var previous = await documents.ListSignaturesAsync(definition, document.CompanyId, document.Id, [signature], ct);
        return previous.TryGetValue(signature, out var id) ? id : null;
    }

    private string? Signature(FormDocumentCandidate candidate, IReadOnlyList<FormDocumentCheckedValue> values) =>
        signatures.Sign(candidate.Model.DefinitionId, candidate.Reading,
            values.Where(field => field.Status == FormFixedValidationStatus.Valid).Select(field => field.Value).OfType<StructuredCapturedValue>());

    private string? SimilarityKey(string? topic)
    {
        var bounded = TextNormalizer.Truncate(TextNormalizer.Clean(topic), TextLimits.Description);
        if (bounded is null) return null;
        var normalized = IdentifierNormalizer.ToAsciiIdentifier(bounded, ' ');
        return normalized.Length == 0 ? null : hashes.ForFormDocumentSimilarity(tenant.RequiredTenantId, normalized);
    }
}
