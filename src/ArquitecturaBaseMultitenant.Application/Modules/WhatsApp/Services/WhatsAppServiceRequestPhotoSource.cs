using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Descarga privada con el número de Plataforma. La custodia final sigue en la entrada común de archivos.</summary>
internal sealed class WhatsAppServiceRequestPhotoSource(WhatsAppChatMediaResolver numbers, IWhatsAppMediaClient media)
    : IServiceRequestPhotoSource
{
    public async Task<ServiceRequestPhoto?> DownloadAsync(Guid channelId, string mediaId, string mediaType, string? sha256,
        CancellationToken ct)
    {
        if (channelId == Guid.Empty || string.IsNullOrWhiteSpace(mediaId)
            || WhatsAppChatMediaPolicy.Find(mediaType) is not { Kind: WhatsAppMediaKind.Image } allowed
            || await numbers.FindAsync(null, channelId, ct) is not { } channel) return null;

        var result = await media.DownloadAsync<ServiceRequestPhoto?>(mediaId, channel.PhoneNumberId, channel.Token, ReadAsync, ct);
        ct.ThrowIfCancellationRequested();
        return result.Outcome == WhatsAppMediaOutcome.Success ? result.Value : null;

        async Task<ServiceRequestPhoto?> ReadAsync(WhatsAppMediaDownload body, CancellationToken token)
        {
            if (body.Id != mediaId || body.ByteLength <= 0 || body.ByteLength > allowed.Limit
                || !string.Equals(WhatsAppChatMediaPolicy.Normalize(body.MediaType), mediaType, StringComparison.OrdinalIgnoreCase)
                || FileSha256.Decode(body.Sha256) is not { } digest
                || sha256 is not null && (FileSha256.Decode(sha256) is not { } expected || !expected.SequenceEqual(digest)))
                return null;

            var bytes = new byte[(int)body.ByteLength];
            var count = await body.Content.ReadAtLeastAsync(bytes, bytes.Length, throwOnEndOfStream: false, token);
            if (count != bytes.Length || await body.Content.ReadAsync(new byte[1], token) != 0
                || !SHA256.HashData(bytes).AsSpan().SequenceEqual(digest)) return null;
            return new(mediaType, body.Sha256, bytes);
        }
    }
}
