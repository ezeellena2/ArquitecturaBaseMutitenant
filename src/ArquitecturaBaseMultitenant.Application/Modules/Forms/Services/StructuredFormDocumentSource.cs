using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class StructuredFormDocumentSource(IFormRecordDocumentRepository documents, IStoredFileReader files,
    IFileStore storage, IFormRecordRepository records, FormPdfPrivacyGuard privacy, FormActionModuleGuard module, TimeProvider clock,
    ILogger<StructuredFormDocumentSource> logger) : IStructuredFormDocumentSource
{
    public Task<Result<StoredFileResponse>> OpenAsync(Guid fileId, CancellationToken ct) =>
        OperationLog.RunQuietAsync<StoredFileResponse>(logger, clock, "OpenFormPdfForDispatch", async () =>
        {
            if (await FindAllowedAsync(fileId, ct) is not { } document
                || await files.FindActiveAsync(FormPdfFileUseContributor.Use, fileId, ct) is not { } file
                || await storage.OpenReadAsync(file.StorageKey, ct) is not { } content)
                return FormPdfDesignErrors.PdfNotFound;

            try
            {
                if (await FindAllowedAsync(fileId, ct) is { } latest && latest.Id == document.Id
                    && await files.FindActiveAsync(FormPdfFileUseContributor.Use, fileId, ct) == file)
                    return new StoredFileResponse(content, file.MediaType, FormPdfFieldsPolicy.FileName(file.FileName), StoredFileDelivery.Attachment);
            }
            catch
            {
                await content.DisposeAsync();
                throw;
            }
            await content.DisposeAsync();
            return FormPdfDesignErrors.PdfNotFound;
        });

    public Task<bool> CanDispatchAsync(Guid fileId, CancellationToken ct) =>
        OperationLog.RunQuietValueAsync(logger, clock, "CheckFormPdfForDispatch", async () =>
            await FindAllowedAsync(fileId, ct) is not null
            && await files.FindActiveAsync(FormPdfFileUseContributor.Use, fileId, ct) is not null);

    private async Task<FormRecordDocument?> FindAllowedAsync(Guid fileId, CancellationToken ct) =>
        await module.IsEnabledAsync(ct) && await documents.FindByFileAsync(fileId, ct) is { } document
            && await records.FindAsync(document.RecordId, ct) is { SupersededAtUtc: null, VoidedAtUtc: null }
            && await privacy.AllowsAsync(document.LocationAccountId, ct) ? document : null;
}
