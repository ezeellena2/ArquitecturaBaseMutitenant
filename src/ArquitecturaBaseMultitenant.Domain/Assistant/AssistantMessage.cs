using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Assistant;

public sealed class AssistantMessage : AssistantMessageBase, ITenantOwned, IGrowsWithoutBound
{
    private AssistantMessage() { }
    public Guid TenantId { get; private set; }
    public Guid? AudioRequestId { get; private set; }

    public void AttachAudio(Guid requestId)
    {
        if (requestId == Guid.Empty || Role != "User" || AudioRequestId is not null)
            throw new InvalidOperationException("An audio can only be attached to a new user message.");
        AudioRequestId = requestId;
    }

    public static AssistantMessage Create(Guid conversationId, string role, string status, string? text, DateTime nowUtc)
    {
        var row = new AssistantMessage();
        row.Initialize(conversationId, role, status, text, nowUtc);
        return row;
    }
}
