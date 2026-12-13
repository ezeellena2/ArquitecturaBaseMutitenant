using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantAudioUseContributor(AssistantAudioAccessPolicy access) : IFileUseContributor, IStoredFileReadPolicy
{
    private static readonly IReadOnlyDictionary<string, long?> Types = new Dictionary<string, long?>(StringComparer.Ordinal)
    {
        [FileMediaTypes.AudioWebm] = AssistantTechnicalLimits.MaxAudioBytes,
        [FileMediaTypes.AudioMp4] = AssistantTechnicalLimits.MaxAudioBytes,
    };

    public IReadOnlyList<FileUseDefinition> Uses => [new(AssistantAudio.FileUse, Types, false) { ReadPolicy = this }];

    public Error NotFound => AssistantAudioErrors.NotFound;

    public async Task<bool> CanReadAsync(StoredFileReadTarget target, CancellationToken ct)
    {
        var row = await access.FindOwnedAsync(target.ResourceId, ct);
        return row.IsSuccess && row.Value.FileId == target.FileId;
    }

    public StoredFileDelivery DeliveryFor(string verifiedMediaType) => StoredFileDelivery.InlineWithRanges;
}
