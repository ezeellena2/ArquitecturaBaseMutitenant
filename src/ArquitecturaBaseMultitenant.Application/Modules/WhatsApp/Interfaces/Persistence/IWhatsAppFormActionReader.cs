using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

public interface IWhatsAppFormActionReader
{
    Task<WhatsAppFormActionChatRow?> FindChatAsync(StructuredRecipient recipient, CancellationToken ct);
    Task<WhatsAppFormActionChatRow?> FindChatAsync(Guid chatId, CancellationToken ct);
    Task<Guid?> FindOutboxAsync(Guid noticeId, CancellationToken ct);
    Task<IReadOnlyList<WhatsAppFormActionStateRow>> ListStatesAsync(IReadOnlyCollection<Guid> outboxIds, CancellationToken ct);
    Task<WhatsAppFormActionNoticeRow?> FindNoticeForCopyAsync(Guid messageId, CancellationToken ct);
    Task<bool> HasLinkedCopyAsync(Guid linkId, Guid messageId, CancellationToken ct);
}
