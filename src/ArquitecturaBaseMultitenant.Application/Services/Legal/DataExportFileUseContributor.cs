using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Legal;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Legal;

/// <summary>Revalida la cuenta, la vigencia y el adjunto exacto antes y después de abrir la copia personal.</summary>
internal sealed class DataExportFileUseContributor(ICurrentUser user, ITenantContext tenant, IActiveSessionReader sessions,
    IDataExportRepository exports, TimeProvider clock) : IFileUseContributor, IStoredFileReadPolicy
{
    public const string Use = DataExportFile.Use;
    private static readonly FileUseDefinition Definition = new(Use,
        new Dictionary<string, long?> { [FileMediaTypes.Json] = null }, CreateImageThumbnail: false);

    public IReadOnlyList<FileUseDefinition> Uses => [Definition with { ReadPolicy = this }];
    public Error NotFound => DataExportErrors.NotFound;
    public StoredFileDelivery DeliveryFor(string verifiedMediaType) => StoredFileDelivery.Attachment;

    public async Task<bool> CanReadAsync(StoredFileReadTarget target, CancellationToken ct)
    {
        if (user.Access is not { } access || access is not (Access.Business or Access.Consumer) || user.UserId is not { } userId
            || user.IntegrationCredentialId is not null) return false;

        var export = await exports.GetAsync(target.ResourceId, ct);
        return export is not null && export.UserId == userId && export.FileId == target.FileId
            && await sessions.IsActiveAsync(userId, access, tenant.TenantId, tenant.TenantKind, ct)
            && export.DownloadError(clock.GetUtcNow().UtcDateTime) is null;
    }
}
