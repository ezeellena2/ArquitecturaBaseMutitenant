using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Assistant;

public sealed class AssistantAttachment : AssistantAttachmentBase, ITenantOwned
{
    private AssistantAttachment() { }
    public Guid TenantId { get; private set; }

    public static AssistantAttachment Create(Guid conversationId, string fileName, string contentType, string storageKey, long size, DateTime nowUtc)
    {
        var row = new AssistantAttachment();
        row.Initialize(conversationId, fileName, contentType, storageKey, size, nowUtc);
        return row;
    }
}
