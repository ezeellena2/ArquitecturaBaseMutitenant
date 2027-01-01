using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>El video usa el vínculo del pedido y la misma regla de lectura que las capturas.</summary>
internal sealed class HelpdeskVideoUseContributor(HelpdeskFileUseContributor captures) : IFileUseContributor, IStoredFileReadPolicy
{
    internal const string Use = HelpdeskVideoGrant.Use;

    public IReadOnlyList<FileUseDefinition> Uses => [new FileUseDefinition(Use,
        new Dictionary<string, long?> { [FileMediaTypes.VideoMp4] = null }, false) { ReadPolicy = this }];

    public Error NotFound => captures.NotFound;
    public Task<bool> CanReadAsync(StoredFileReadTarget target, CancellationToken ct) => captures.CanReadAsync(target, ct);
    public StoredFileDelivery DeliveryFor(string verifiedMediaType) =>
        verifiedMediaType == FileMediaTypes.VideoMp4 ? StoredFileDelivery.InlineWithRanges : StoredFileDelivery.Attachment;
}
