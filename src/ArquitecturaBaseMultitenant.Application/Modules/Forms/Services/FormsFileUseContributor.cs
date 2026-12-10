using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormsFileUseContributor(ICurrentUser user, IFeatureService features,
    IPermissionService permissions, IFormRecordFileReader files) : IFileUseContributor, IStoredFileReadPolicy
{
    private static readonly FileUseDefinition Definition = new(StructuredAnswerRules.RecordFileUse,
        StructuredAnswerRules.PhotoMediaTypes.Union(StructuredAnswerRules.DocumentMediaTypes, StringComparer.Ordinal)
            .ToDictionary(type => type, _ => (long?)null, StringComparer.Ordinal), CreateImageThumbnail: true);

    public IReadOnlyList<FileUseDefinition> Uses => [Definition with { ReadPolicy = this }];

    public Error NotFound => FormRecordErrors.FileNotFound;

    public async Task<bool> CanReadAsync(StoredFileReadTarget target, CancellationToken ct) =>
        user.Access == Access.Business && user.UserId is { } viewerId && target.ParentId is { } definitionId
        && await features.IsEnabledAsync("forms", ct)
        && await permissions.HasPermissionAsync(viewerId, Permissions.Forms.RecordsRead, ct)
        && await files.ExistsAsync(definitionId, target.ResourceId, target.FileId, ct);

    public StoredFileDelivery DeliveryFor(string verifiedMediaType) =>
        StructuredAnswerRules.PhotoMediaTypes.Contains(verifiedMediaType, StringComparer.Ordinal)
            ? StoredFileDelivery.Inline : StoredFileDelivery.Attachment;
}
