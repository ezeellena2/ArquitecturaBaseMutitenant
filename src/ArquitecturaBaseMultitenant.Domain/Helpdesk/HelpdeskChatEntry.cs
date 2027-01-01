using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Helpdesk;

/// <summary>Un mensaje de entrada solo puede ocupar un paso. Los anteriores conservan únicamente la marca de recepción.</summary>
public sealed class HelpdeskChatEntry : Entity, IGrowsWithoutBound
{
    private HelpdeskChatEntry() { }

    public HelpdeskChatEntry(Guid messageId, Guid chatId, Guid? userId, string? protectedDraft, DateTime expiresAtUtc)
        : base(messageId)
    {
        if (chatId == Guid.Empty || userId == Guid.Empty || expiresAtUtc.Kind != DateTimeKind.Utc
            || (userId is null) != (protectedDraft is null) || protectedDraft is { Length: 0 })
            throw new ArgumentException("Invalid support conversation checkpoint.");
        ChatId = chatId;
        UserId = userId;
        IsVerification = protectedDraft is null;
        ProtectedDraft = protectedDraft;
        ExpiresAtUtc = expiresAtUtc;
    }

    public Guid ChatId { get; private set; }
    public Guid? UserId { get; private set; }
    public string? ProtectedDraft { get; private set; }
    public bool IsVerification { get; private set; }
    public Guid? CompletedDraftId { get; private set; }
    public DateTime ExpiresAtUtc { get; private set; }
}
