using ArquitecturaBaseMultitenant.Application.Common;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormDocumentService(FormDocumentReadingPolicy policy, IFormDocumentReadStateService state,
    FormDocumentContentResolver content, FormDocumentValuePolicy values, FormDocumentSheetBuilder sheets, IStructuredDocumentReader reader,
    IExclusiveSlots slots, IFormPublishedDocumentRereadService rereads, TimeProvider clock, ILogger<FormDocumentService> logger) : IFormDocumentService
{
    public Task<Result> ConsumeAsync(ReadFormDocument message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "ReadFormDocument", () => ReadAsync(message, ct));

    public Task<Result> ConsumeAsync(ExtractFormDocument message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "ExtractFormDocument", () => ExtractAsync(message, ct));

    public async Task GiveUpAsync(ReadFormDocument message, CancellationToken ct) =>
        await OperationLog.RunAsync(logger, clock, "GiveUpReadFormDocument", async () =>
        {
            if (!policy.Owns(message.TenantId)) return Result.Success();
            await using var slot = await slots.TakeForDeliveryAsync("forms-document", message.DocumentId, ct);
            using var lease = slot.LinkUntilLeaseLost(ct);
            return await StopAsync(message.DocumentId, FormDocumentUnreadReason.Unreadable, true, lease.Token);
        });

    public async Task GiveUpAsync(ExtractFormDocument message, CancellationToken ct) =>
        await OperationLog.RunAsync(logger, clock, "GiveUpExtractFormDocument", async () =>
        {
            if (!policy.Owns(message.TenantId)) return Result.Success();
            await using var slot = await slots.TakeForDeliveryAsync("forms-document-extraction", message.OperationId, ct);
            using var lease = slot.LinkUntilLeaseLost(ct);
            return await StopExtractionAsync(message, FormDocumentUnreadReason.Unreadable, lease.Token);
        });

    private async Task<Result> ReadAsync(ReadFormDocument job, CancellationToken ct)
    {
        if (!policy.Owns(job.TenantId)) return Result.Success();
        await using var slot = await slots.TakeForDeliveryAsync("forms-document", job.DocumentId, ct);
        using var lease = slot.LinkUntilLeaseLost(ct);
        var workCt = lease.Token;
        var work = await policy.PrepareAsync(job.DocumentId, job.ChannelId, workCt);
        if (work is null) return await StopAsync(job.DocumentId, null, true, workCt);
        if (work.Document.Read is not null) return Result.Success();
        var began = await state.BeginAsync(job.DocumentId, work.Origin.Sender, work.TimeZoneId, workCt, work.Origin);
        if (!began.Value) return Result.Success();

        await using var prepared = await content.ReadAsync(job.DocumentId, work.Document.FileId, work.Limits.PdfPages, workCt);
        if (prepared.Sheet is { } sheet && prepared.Sha256 is { } sheetHash)
            return await ReadSheetAsync(job, work, sheet, sheetHash, workCt);
        if (prepared.UnreadReason is not null || prepared.Model is null || prepared.Sha256 is null)
            return await StopAsync(job.DocumentId, prepared.UnreadReason ?? FormDocumentUnreadReason.Unreadable, true, workCt,
                prepared.PageCount, pdfReadLimitExceeded: prepared.PdfReadLimitExceeded, origin: work.Origin, message: UnreadReply(prepared));

        var classified = await reader.ClassifyAsync(new(prepared.Model, [.. work.Candidates.Select(candidate => candidate.Model)])
        {
            OperationId = job.DocumentId,
            DocumentId = job.DocumentId,
            ChannelId = job.ChannelId,
            BeforeProviderAttempt = token => MarkAttemptAsync(job.DocumentId, work.Origin, token),
        }, workCt);
        EnsureRetryableCanRunAgain(classified);
        if (classified.IsSuccess && classified.Value.ReadText.Length == 0 &&
            prepared.Model is StructuredDocumentBinary { MediaType: FileMediaTypes.Jpeg or FileMediaTypes.Png })
            return await StopAsync(job.DocumentId, FormDocumentUnreadReason.Unreadable, true, workCt,
                origin: work.Origin, message: StructuredDocumentMessageKind.UnreadablePhoto);
        return classified.IsFailure ? await StopAsync(job.DocumentId, FormDocumentUnreadReason.Unreadable, true, workCt)
            : await state.SaveClassificationAsync(job, prepared.Sha256, classified.Value, work.Candidates, workCt, work.Origin);
    }

    private static StructuredDocumentMessageKind? UnreadReply(FormDocumentContent content) => content.UnreadReason switch
    {
        FormDocumentUnreadReason.Protected => StructuredDocumentMessageKind.Protected,
        FormDocumentUnreadReason.TooManyPages => StructuredDocumentMessageKind.TooManyPages,
        _ when content.SpreadsheetRowsExceeded => StructuredDocumentMessageKind.TooManyRows,
        _ => null,
    };

    private async Task<Result> ReadSheetAsync(ReadFormDocument job, FormDocumentReadingWork work, FormCatalogSheetRead sheet, string hash, CancellationToken ct)
    {
        var result = await reader.MapSheetAsync(new(new StructuredDocumentTable(sheet.Headers, []), [.. work.Candidates.Select(candidate => candidate.Model)])
        {
            OperationId = job.DocumentId,
            DocumentId = job.DocumentId,
            ChannelId = job.ChannelId,
            BeforeProviderAttempt = token => MarkAttemptAsync(job.DocumentId, work.Origin, token),
        }, ct);
        EnsureRetryableCanRunAgain(result);
        if (result.IsFailure) return await StopAsync(job.DocumentId, FormDocumentUnreadReason.Unreadable, true, ct);
        var map = result.Value;
        var selected = work.Candidates.SingleOrDefault(candidate => candidate.Model.DefinitionId == map.DefinitionId);
        if (selected is null)
            return await state.SaveClassificationAsync(job, hash, new StructuredDocumentClassification([], string.Empty, null), work.Candidates, ct);
        var rows = await sheets.BuildAsync(sheet, selected, map, ct);
        return await state.SaveSpreadsheetAsync(job, hash, selected, rows, work.Limits.LoadsPerSpreadsheet, ct, work.Origin);
    }

    private async Task<Result> ExtractAsync(ExtractFormDocument job, CancellationToken ct)
    {
        if (!policy.Owns(job.TenantId)) return Result.Success();
        await using var slot = await slots.TakeForDeliveryAsync("forms-document-extraction", job.OperationId, ct);
        using var lease = slot.LinkUntilLeaseLost(ct);
        var workCt = lease.Token;
        var work = await policy.PrepareAsync(job.DocumentId, job.ChannelId, workCt, job.TargetDefinitionId);
        if (work is null) return await StopExtractionAsync(job, null, workCt);
        if (work.Document.ExtractionOperationId != job.OperationId) return Result.Success();
        var definitionId = job.TargetDefinitionId ?? work.Document.DefinitionId;
        var versionId = job.TargetVersionId ?? work.Document.VersionId;
        var chosen = work.Candidates.SingleOrDefault(candidate => candidate.Model.DefinitionId == definitionId &&
            candidate.Model.VersionId == versionId);
        if (chosen is null) return await StopExtractionAsync(job, null, workCt);
        if (job.FromPublishedAuthoring && !await AllowExtractionAsync(job, work, workCt)) return await StopExtractionAsync(job, null, workCt);
        return await ReadExtractionAsync(job, work, chosen, workCt);
    }

    private async Task<Result> ReadExtractionAsync(ExtractFormDocument job, FormDocumentReadingWork work, FormDocumentCandidate chosen,
        CancellationToken ct)
    {
        var priorText = FormDocumentReadingWriter.ReadClassification(work.Document.Read)?.ReadText;
        await using var original = job.FromPublishedAuthoring
            ? await content.ReadAsync(job.DocumentId, work.Document.FileId, work.Limits.PdfPages, ct) : null;
        if (original?.UnreadReason is FormDocumentUnreadReason.Protected or FormDocumentUnreadReason.TooManyPages)
            return await StopExtractionAsync(job, original.UnreadReason, ct);
        var prior = priorText is { } text && (!job.FromPublishedAuthoring || !string.IsNullOrWhiteSpace(text))
            ? new StructuredDocumentText(text) : null;
        var source = original?.Model ?? prior;
        if (source is null) return job.FromPublishedAuthoring
            ? await StopExtractionAsync(job, FormDocumentUnreadReason.Unreadable, ct) : Result.Success();
        var extracted = await reader.ExtractAsync(new(source, [chosen.Model])
        {
            OperationId = job.OperationId,
            DocumentId = job.DocumentId,
            ChannelId = job.ChannelId,
            BeforeProviderAttempt = token => BeforeExtractionAsync(job, work, token),
        }, ct);
        EnsureRetryableCanRunAgain(extracted);
        if (extracted.IsFailure) return await StopExtractionAsync(job, FormDocumentUnreadReason.Unreadable, ct);
        if (job.TargetDefinitionId is not null && !await AllowExtractionAsync(job, work, ct))
            return await StopExtractionAsync(job, null, ct);
        var checkedValues = await values.CheckAsync(chosen, extracted.Value, ct);
        var limits = job.TargetDefinitionId is null ? work.Limits : await policy.EffectiveLimitsAsync(ct);
        return await state.SaveExtractionAsync(job, chosen, checkedValues, limits, ct, job.TargetDefinitionId is null ? work.Origin : null,
            extracted.Value.Explanation);
    }

    private async Task<bool> BeforeExtractionAsync(ExtractFormDocument job, FormDocumentReadingWork work, CancellationToken ct)
    {
        if (!await AllowExtractionAsync(job, work, ct)) return false;
        if (!job.FromPublishedAuthoring) return true;
        var reservation = await rereads.ReserveAsync(job, work.TimeZoneId, ct);
        return reservation.IsSuccess && reservation.Value;
    }

    private async Task<bool> AllowExtractionAsync(ExtractFormDocument job, FormDocumentReadingWork work, CancellationToken ct) =>
        job.TargetDefinitionId is null ? await policy.CanInvokeProviderAsync(work.Origin, ct)
            : await policy.IsCurrentReclassificationAsync(job, work, clock.GetUtcNow().UtcDateTime, ct)
                && (!job.FromPublishedAuthoring || await rereads.IsAuthorizedAsync(job, ct));

    private Task<Result> StopExtractionAsync(ExtractFormDocument job, FormDocumentUnreadReason? reason, CancellationToken ct) =>
        job.TargetDefinitionId is not null ? state.CancelReclassificationAsync(job.DocumentId, job.OperationId, ct)
            : StopAsync(job.DocumentId, reason, false, ct, operationId: job.OperationId);

    private async Task<bool> MarkAttemptAsync(Guid documentId, StructuredDocumentOrigin origin, CancellationToken ct) => await policy.CanInvokeProviderAsync(origin, ct)
        && (await state.MarkProviderAttemptAsync(documentId, ct)).Value;

    private Task<Result> StopAsync(Guid documentId, FormDocumentUnreadReason? reason, bool onlyBeforeClassification, CancellationToken ct,
        int? pageCount = null, Guid? operationId = null, bool pdfReadLimitExceeded = false, StructuredDocumentOrigin? origin = null,
        StructuredDocumentMessageKind? message = null) =>
        state.StopAsync(documentId, reason, onlyBeforeClassification, pageCount, operationId, pdfReadLimitExceeded, ct, origin, message);

    private static void EnsureRetryableCanRunAgain(Result result)
    {
        if (result.IsFailure && result.Error.Code == ConversationAgentErrors.RetryableCode)
            throw new InvalidOperationException("The previous document read is still settling.");
    }
}
