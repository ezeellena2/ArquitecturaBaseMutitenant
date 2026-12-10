using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

public sealed class WhatsAppChatFile : WhatsAppChatFileBase, ITenantOwned
{
    private WhatsAppChatFile() { }

    public Guid TenantId { get; private set; }

    public static WhatsAppChatFile Outbound(WhatsAppChatMessageBase message, Guid fileId)
    {
        var link = new WhatsAppChatFile();
        link.InitializeOutbound(message, fileId);
        return link;
    }

    public static WhatsAppChatFile Inbound(WhatsAppChatMessageBase message, string? mediaId, string? mediaType, string? sha256, string? declaredFileName)
    {
        var link = new WhatsAppChatFile();
        link.Initialize(message, mediaId, mediaType, sha256, declaredFileName);
        return link;
    }
}
