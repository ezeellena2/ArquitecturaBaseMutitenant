using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Assistant;

public sealed class PlatformAssistantTurn : AssistantTurnBase, IGrowsWithoutBound
{
    private PlatformAssistantTurn() { }

    public static PlatformAssistantTurn Create(Guid conversationId, DateTime nowUtc)
    {
        var row = new PlatformAssistantTurn();
        row.Initialize(conversationId, nowUtc);
        return row;
    }
}
