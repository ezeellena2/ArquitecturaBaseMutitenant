using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

public interface IWhatsAppFormActionReader
{
    Task<WhatsAppChat?> FindChatAsync(StructuredRecipient recipient, CancellationToken ct);
    Task<WhatsAppChat?> FindChatAsync(Guid chatId, CancellationToken ct);
    Task<Guid?> FindOutboxAsync(Guid noticeId, CancellationToken ct);
    Task<IReadOnlyList<StructuredActionState>> ListStatesAsync(IReadOnlyCollection<Guid> outboxIds, CancellationToken ct);
    Task<WhatsAppChatMessage?> FindNoticeAsync(Guid messageId, CancellationToken ct);
    Task<bool> HasLinkedCopyAsync(Guid linkId, Guid messageId, CancellationToken ct);
}
