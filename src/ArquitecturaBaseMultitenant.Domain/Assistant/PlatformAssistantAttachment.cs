namespace ArquitecturaBaseMultitenant.Domain.Assistant;

public sealed class PlatformAssistantAttachment : AssistantAttachmentBase
{
    private PlatformAssistantAttachment() { }

    public static PlatformAssistantAttachment Create(Guid conversationId, string fileName, string contentType, string storageKey, long size, DateTime nowUtc)
    {
        var row = new PlatformAssistantAttachment();
        row.Initialize(conversationId, fileName, contentType, storageKey, size, nowUtc);
        return row;
    }
}
