using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Files;

internal sealed class StoredFileService(IStoredFileReader reader, IFileStore store,
    IEnumerable<IFileUseContributor> contributors, TimeProvider clock, ILogger<StoredFileService> logger) : IStoredFileService
{
    public Task<Result<StoredFileResponse>> OpenAsync(string use, StoredFileReadTarget target,
        StoredFileVariant variant, CancellationToken ct) =>
        OperationLog.RunQuietAsync<StoredFileResponse>(logger, clock, "OpenStoredFile", async () =>
        {
            var policy = contributors.SelectMany(contributor => contributor.Uses)
                .Single(definition => definition.Key == use).ReadPolicy
                ?? throw new InvalidOperationException("The stored file use has no read policy.");
            if (!await policy.CanReadAsync(target, ct)
                || await reader.FindActiveAsync(use, target.FileId, ct) is not { } row)
                return policy.NotFound;

            var thumbnail = variant == StoredFileVariant.Thumbnail;
            var key = thumbnail ? row.ThumbnailKey : row.StorageKey;
            if (key is null || await store.OpenReadAsync(key, ct) is not { } content)
                return policy.NotFound;

            var transferred = false;
            try
            {
                if (!await policy.CanReadAsync(target, ct)
                    || await reader.FindActiveAsync(use, target.FileId, ct) != row)
                    return policy.NotFound;

                var mediaType = thumbnail ? FileMediaTypes.Jpeg : row.MediaType;
                var name = FileNamePolicy.ForDownload(row.FileName, mediaType, FormattingTexts.DownloadFileName);
                var delivery = thumbnail ? StoredFileDelivery.Inline : policy.DeliveryFor(mediaType);
                var response = new StoredFileResponse(content, mediaType, name, delivery);
                transferred = true;
                return response;
            }
            finally
            {
                if (!transferred)
                    await content.DisposeAsync();
            }
        });
}
