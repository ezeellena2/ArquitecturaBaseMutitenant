using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormPdfFileUseContributor(FormPdfDownloadGuard access, IFormRecordDocumentRepository documents,
    FormPdfPrivacyGuard privacy) : IFileUseContributor, IStoredFileReadPolicy
{
    public const string Use = "forms:pdf";
    private static readonly FileUseDefinition Definition = new(Use,
        new Dictionary<string, long?> { [FileMediaTypes.Pdf] = null }, CreateImageThumbnail: false);

    public IReadOnlyList<FileUseDefinition> Uses => [Definition with { ReadPolicy = this }];
    public Error NotFound => FormPdfDesignErrors.PdfNotFound;
    public StoredFileDelivery DeliveryFor(string verifiedMediaType) => StoredFileDelivery.Inline;

    public async Task<bool> CanReadAsync(StoredFileReadTarget target, CancellationToken ct)
    {
        if (target.ParentId is not { } formId) return false;
        var allowed = await access.CheckAsync(target.OwnResourceOnly, ct);
        return allowed.IsSuccess && await documents.FindLinkedFileAsync(formId, target.ResourceId, target.FileId,
                   target.OwnResourceOnly ? allowed.Value : null, ct) is { } document
            && await privacy.AllowsAsync(document.LocationAccountId, ct);
    }
}
