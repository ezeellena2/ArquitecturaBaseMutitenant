using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormRecordPdfService(FormPdfDownloadGuard access, IFormRecordDocumentRepository documents,
    IFormRecordRepository records, IStoredFileService storedFiles, IAccountCultureReader accountCultures, ICultureCatalog cultures,
    TimeProvider clock, ILogger<FormRecordPdfService> logger) : IFormRecordPdfService
{
    public Task<Result<StoredFileResponse>> OpenAsync(Guid formId, Guid recordId, Guid? documentId, bool own, CancellationToken ct) =>
        OperationLog.RunAsync<StoredFileResponse>(logger, clock, "OpenFormRecordPdf", async () =>
        {
            var allowed = await access.CheckAsync(own, ct);
            if (allowed.IsFailure) return allowed.Error;
            if (await records.FindAsync(recordId, ct) is not { } record || record.DefinitionId != formId
                || own && record.RespondentUserId != allowed.Value)
                return FormRecordErrors.NotFound;
            var culture = await accountCultures.FindByUserIdAsync(allowed.Value, ct);
            var profile = await new CultureProfiles(cultures).LoadAsync(culture, ct);
            var doc = await documents.FindDownloadAsync(formId, recordId, documentId, profile.TranslationOrder, own ? allowed.Value : null, ct);
            return doc is null ? FormPdfDesignErrors.PdfNotFound
                : await storedFiles.OpenAsync(FormPdfFileUseContributor.Use,
                    new StoredFileReadTarget(doc.FileId, recordId, formId) { OwnResourceOnly = own }, StoredFileVariant.Content, ct);
        });
}
