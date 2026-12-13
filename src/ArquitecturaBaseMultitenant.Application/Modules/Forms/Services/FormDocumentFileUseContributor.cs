using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormDocumentFileUseContributor(ICurrentUser user, IFeatureService features, IPermissionService permissions,
    IFormDocumentFileReader documents) : IFileUseContributor, IStoredFileReadPolicy
{
    private static readonly FileUseDefinition Definition = new(FormDocument.FileUse,
        new Dictionary<string, long?>(StringComparer.Ordinal)
        {
            [FileMediaTypes.Jpeg] = null,
            [FileMediaTypes.Png] = null,
            [FileMediaTypes.Pdf] = null,
            [FileMediaTypes.WordOpenXml] = null,
            [FileMediaTypes.ExcelOpenXml] = null,
            [FileMediaTypes.PlainText] = null,
        }, CreateImageThumbnail: true)
    { AllowsRetainedReferences = true };

    public IReadOnlyList<FileUseDefinition> Uses => [Definition with { ReadPolicy = this }];
    public Error NotFound => FormDocumentErrors.NotFound;

    public async Task<bool> CanReadAsync(StoredFileReadTarget target, CancellationToken ct) =>
        user.Access == Access.Business && user.UserId is { } viewer && !target.OwnResourceOnly
        && await features.IsEnabledAsync("forms", ct) && await permissions.HasPermissionAsync(viewer, Permissions.Forms.RecordsRead, ct)
        && await documents.ExistsAsync(target.ResourceId, target.FileId, ct);

    public StoredFileDelivery DeliveryFor(string verifiedMediaType) => verifiedMediaType switch
    {
        FileMediaTypes.Jpeg or FileMediaTypes.Png => StoredFileDelivery.Inline,
        FileMediaTypes.Pdf => StoredFileDelivery.InlineWithRanges,
        _ => StoredFileDelivery.Attachment,
    };
}
