namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

public sealed class PlatformWhatsAppChatFile : WhatsAppChatFileBase
{
    private PlatformWhatsAppChatFile() { }

    public static PlatformWhatsAppChatFile Outbound(WhatsAppChatMessageBase message, Guid fileId)
    {
        var link = new PlatformWhatsAppChatFile();
        link.InitializeOutbound(message, fileId);
        return link;
    }

    public static PlatformWhatsAppChatFile Inbound(WhatsAppChatMessageBase message, string? mediaId, string? mediaType, string? sha256, string? declaredFileName)
    {
        var link = new PlatformWhatsAppChatFile();
        link.Initialize(message, mediaId, mediaType, sha256, declaredFileName);
        return link;
    }
}
