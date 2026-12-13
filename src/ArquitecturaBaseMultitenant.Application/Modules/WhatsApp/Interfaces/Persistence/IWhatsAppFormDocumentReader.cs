using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

public interface IWhatsAppFormDocumentReader
{
    Task<WhatsAppFormDocumentRow?> FindAsync(Guid chatId, Guid messageId, CancellationToken ct);
    Task<WhatsAppDocumentConversationRow?> FindConversationAsync(Guid chatId, CancellationToken ct);
}

public sealed record WhatsAppDocumentConversationRow(Guid ChannelId, Guid? CompanyId, WhatsAppInbox Inbox, Guid? CustomerId,
    Guid? MemberUserId, string SenderPhone)
{
    public override string ToString() => nameof(WhatsAppDocumentConversationRow);
}

public sealed record WhatsAppFormDocumentRow(Guid ChannelId, Guid? CompanyId, Guid FileId, DateTime ReceivedAtUtc,
    WhatsAppInbox Inbox, Guid? CustomerId, Guid? MemberUserId, string SenderPhone, string? Caption, bool LatestInbound)
{
    public override string ToString() => nameof(WhatsAppFormDocumentRow);
}
