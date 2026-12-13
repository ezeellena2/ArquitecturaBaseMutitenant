using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Registra el vínculo junto con el mensaje de atención. La descarga queda pendiente en la fila y, si la organización no
/// tiene un turno vigente, encola uno (ADR 0080 §1, <see cref="IOrganizationTurnQueue"/>): una ráfaga de 600 fotos deja 600
/// filas y un solo turno. Si la transacción no se confirma, la marca queda sin turno hasta que vence y lo retoma el rescate.
/// </summary>
internal sealed class WhatsAppInboundMediaWriter(IWhatsAppChatFileRepository files, IMessageQueue queue, IOrganizationTurnQueue turns,
    IPayloadProtector protector, WhatsAppModulePolicy modules)
{
    public string? Unprotect(string? cipher) => cipher is null ? null : protector.Unprotect(cipher);

    public async Task RecordAsync(WhatsAppMessage source, WhatsAppChatMessageBase message, Guid? tenantId, CancellationToken ct)
    {
        if (message.MediaKind is not (WhatsAppMediaKind.Image or WhatsAppMediaKind.Audio or WhatsAppMediaKind.Video or WhatsAppMediaKind.Document))
            return;

        var mediaId = WhatsAppChatMediaPolicy.Find(source.MediaMimeType) is { } allowed && allowed.Kind == message.MediaKind
            ? source.MediaId : null;
        var name = mediaId is null || source.EncryptedFileName is not { } cipher ? null
            : tenantId is { } scope ? protector.TryUnprotect(cipher, scope) : protector.TryUnprotect(cipher);
        WhatsAppChatFileBase link = tenantId is null
            ? PlatformWhatsAppChatFile.Inbound(message, mediaId, source.MediaMimeType, source.MediaSha256, name)
            : WhatsAppChatFile.Inbound(message, mediaId, source.MediaMimeType, source.MediaSha256, name);
        files.Add(link);
        if (link.CanDownload)
            await turns.TrySendAsync(id => new DownloadChatMedia(tenantId, id), TimeSpan.Zero, ct);
        else if (tenantId is not null && message.MediaKind == WhatsAppMediaKind.Audio &&
            await modules.IsAssistantCurrentEnabledAsync(ct))
            await queue.SendAsync(new TranscribeWhatsAppChatAudio(tenantId, message.ChatId, message.Id), ct);
    }
}
