using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Application.Services.Platform;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormSettingsService(IFormSettingsReader reader, IFormSettingsRepository repository, FormSettingsResolver resolver,
    IUnitOfWork unitOfWork, IRequestValidator validator, PlatformSettingsAuditWriter audit, TimeProvider clock,
    IDurableIdempotencyWriter idempotency, ITenantContext tenant, ILogger<FormSettingsService> logger) : IFormSettingsService
{
    public Task<Result<FormOrganizationSettingsResponse>> GetOrganizationAsync(CancellationToken ct) =>
        OperationLog.RunAsync<FormOrganizationSettingsResponse>(logger, clock, "FormSettingsGetOrganization",
            async () => await resolver.ReadOrganizationAsync(ct));

    public Task<Result<FormPlatformSettingsResponse>> GetPlatformAsync(CancellationToken ct) =>
        OperationLog.RunAsync<FormPlatformSettingsResponse>(logger, clock, "FormSettingsGetPlatform", async () =>
        {
            var row = await reader.FindPlatformAsync(ct);
            return new FormPlatformSettingsResponse(row?.MaxFileMiB ?? FormFileLimits.DefaultFileMiB, row?.Version ?? 0)
            {
                LoadsPerSpreadsheet = row?.MaxLoadsPerSpreadsheet ?? FormDocumentLimits.Maximums.LoadsPerSpreadsheet,
                PdfPages = row?.MaxPdfPages ?? FormDocumentLimits.Maximums.PdfPages,
                RereadsPerPersonPerDay = row?.MaxRereadsPerPersonPerDay ?? FormDocumentLimits.Maximums.RereadsPerPersonPerDay,
                SimilarDocumentsToSuggest = row?.MaxSimilarDocumentsToSuggest ?? FormDocumentLimits.Maximums.SimilarDocumentsToSuggest,
                ProposedExpiryDays = row?.MaxProposedExpiryDays ?? FormDocumentLimits.Maximums.ProposedExpiryDays,
                DiscardedRetentionDays = row?.MaxDiscardedRetentionDays ?? FormDocumentLimits.Maximums.DiscardedRetentionDays,
            };
        });

    public Task<Result<VersionResponse>> UpdateOrganizationAsync(UpdateFormSettingsRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "FormSettingsUpdateOrganization", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            var saved = await unitOfWork.ExecuteInTransactionAsync<Result<FormOrganizationSettings>>(async token =>
            {
                var existing = await repository.GetOrganizationForUpdateAsync(request.Version!.Value, token);
                var (fileCeiling, documentCeilings) = await resolver.ReadCeilingsAsync(token);
                var maximum = fileCeiling.Count!.Value;
                var row = existing ?? FormOrganizationSettings.Create();
                var updated = row.Update(request.MaxFileMiB!.Value, maximum);
                if (updated.IsFailure) return InvalidSize(maximum);
                if (request.HasDocumentLimits)
                {
                    var selected = request.MergeDocumentLimits(row.ReadDocumentLimits());
                    if (InvalidDocuments(request, documentCeilings, isOrganization: true) is { } invalidLimits) return invalidLimits;
                    var documentsUpdated = row.UpdateDocumentLimits(selected, FormDocumentLimits.Maximums);
                    if (documentsUpdated.IsFailure) return Result.Failure<FormOrganizationSettings>(documentsUpdated.Error);
                }
                if (existing is null) repository.Add(row); else repository.MarkUpdated(row);
                idempotency.BindReceipt(FormSettingsWriteReceipts.ReferenceKind, tenant.RequiredTenantId);
                return row;
            }, CommitPolicy.OnSuccess, ct);
            return VersionResponse.Of(saved);
        });

    public Task<Result<VersionResponse>> UpdatePlatformAsync(UpdateFormSettingsRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "FormSettingsUpdatePlatform", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            var saved = await unitOfWork.ExecuteInTransactionAsync<Result<FormPlatformSettings>>(async token =>
            {
                var existing = await repository.GetPlatformForUpdateAsync(request.Version!.Value, token);
                var row = existing ?? FormPlatformSettings.Create();
                var before = row.MaxFileMiB;
                var updated = row.Update(request.MaxFileMiB!.Value);
                if (updated.IsFailure) return InvalidSize(FormFileLimits.MaxFileMiB);
                var previousDocuments = row.ReadDocumentLimits();
                if (request.HasDocumentLimits)
                {
                    var selected = request.MergeDocumentLimits(previousDocuments);
                    if (InvalidDocuments(request, FormDocumentLimits.Maximums, isOrganization: false) is { } invalidLimits)
                        return invalidLimits;
                    var documentsUpdated = row.UpdateDocumentLimits(selected);
                    if (documentsUpdated.IsFailure) return Result.Failure<FormPlatformSettings>(documentsUpdated.Error);
                }
                if (existing is null) repository.Add(row); else repository.MarkUpdated(row);
                var changes = new SecurityEventChanges();
                changes.AddCount("formsMaxFileMiB", before, row.MaxFileMiB);
                if (request.HasDocumentLimits)
                {
                    var currentDocuments = row.ReadDocumentLimits();
                    changes.AddCount("formsLoadsPerSpreadsheet", previousDocuments.LoadsPerSpreadsheet, currentDocuments.LoadsPerSpreadsheet);
                    changes.AddCount("formsPdfPages", previousDocuments.PdfPages, currentDocuments.PdfPages);
                    changes.AddCount("formsRereadsPerPersonPerDay", previousDocuments.RereadsPerPersonPerDay, currentDocuments.RereadsPerPersonPerDay);
                    changes.AddCount("formsSimilarDocumentsToSuggest", previousDocuments.SimilarDocumentsToSuggest, currentDocuments.SimilarDocumentsToSuggest);
                    changes.AddCount("formsProposedExpiryDays", previousDocuments.ProposedExpiryDays, currentDocuments.ProposedExpiryDays);
                    changes.AddCount("formsDiscardedRetentionDays", previousDocuments.DiscardedRetentionDays, currentDocuments.DiscardedRetentionDays);
                }
                audit.Record("Forms platform settings changed", changes);
                return row;
            }, CommitPolicy.OnSuccess, ct);
            return VersionResponse.Of(saved);
        });

    private static ValidationError? InvalidDocuments(UpdateFormSettingsRequest request, FormDocumentLimits maximums,
        bool isOrganization)
    {
        var minimums = FormDocumentLimits.Minimums;
        return CheckDocumentRange(request.LoadsPerSpreadsheet, minimums.LoadsPerSpreadsheet, maximums.LoadsPerSpreadsheet, nameof(request.LoadsPerSpreadsheet), isOrganization)
            ?? CheckDocumentRange(request.PdfPages, minimums.PdfPages, maximums.PdfPages, nameof(request.PdfPages), isOrganization)
            ?? CheckDocumentRange(request.RereadsPerPersonPerDay, minimums.RereadsPerPersonPerDay, maximums.RereadsPerPersonPerDay, nameof(request.RereadsPerPersonPerDay), isOrganization)
            ?? CheckDocumentRange(request.SimilarDocumentsToSuggest, minimums.SimilarDocumentsToSuggest, maximums.SimilarDocumentsToSuggest, nameof(request.SimilarDocumentsToSuggest), isOrganization)
            ?? CheckDocumentRange(request.ProposedExpiryDays, minimums.ProposedExpiryDays, maximums.ProposedExpiryDays, nameof(request.ProposedExpiryDays), isOrganization)
            ?? CheckDocumentRange(request.DiscardedRetentionDays, minimums.DiscardedRetentionDays, maximums.DiscardedRetentionDays, nameof(request.DiscardedRetentionDays), isOrganization);
    }

    private static ValidationError? CheckDocumentRange(int? value, int minimum, int maximum, string field, bool isOrganization)
    {
        if (value is not { } selected || selected >= minimum && selected <= maximum) return null;
        var text = isOrganization ? "Forms.Settings.Documents.Invalid.PlatformRange" : "Forms.Settings.Documents.Invalid.Range";
        return FieldErrors.On(FormSettingsErrors.Invalid, field,
            DisplayFormatter.FormatResource(FormsTexts.Get(text), CultureInfo.CurrentCulture, minimum, maximum));
    }

    private static ValidationError InvalidSize(int maximum) => FieldErrors.On(FormSettingsErrors.Invalid,
        nameof(UpdateFormSettingsRequest.MaxFileMiB), DisplayFormatter.FormatResource(
            FormsTexts.Get("Forms.Settings.Invalid.Range"), CultureInfo.CurrentCulture, maximum));
}
