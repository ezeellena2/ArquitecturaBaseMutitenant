using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

public enum WhatsAppChatModeChangeReason { Manual, Handoff, Returned }

/// <summary>Historial del modo del chat con el autor de cada cambio, si fue una persona.</summary>
public sealed class WhatsAppChatModeChange : Entity, ITenantOwned
{
    private WhatsAppChatModeChange() { }

    public Guid TenantId { get; private set; }
    public Guid ChatId { get; private set; }
    public WhatsAppAttentionMode PreviousMode { get; private set; }
    public WhatsAppAttentionMode Mode { get; private set; }
    public WhatsAppChatModeChangeReason Reason { get; private set; }
    public Guid? ChangedByUserId { get; private set; }
    public DateTime ChangedAtUtc { get; private set; }

    internal static WhatsAppChatModeChange Create(Guid chatId, WhatsAppAttentionMode previous, WhatsAppAttentionMode mode,
        WhatsAppChatModeChangeReason reason, Guid? userId, DateTime nowUtc) =>
        new() { ChatId = chatId, PreviousMode = previous, Mode = mode, Reason = reason, ChangedByUserId = userId, ChangedAtUtc = nowUtc };
}
