using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormActionRecipientRepository
{
    Task<IReadOnlyList<FormActionRecipient>> LockWhatsAppDeliveriesAsync(Guid messageId, CancellationToken ct);
    void Add(FormActionRecipient recipient);
    Task<bool> HasRecipientsAsync(Guid executionId, CancellationToken ct);
    Task<FormActionRecipientDeliveryRow> ReadEmailDeliveryAsync(FormActionRecipient recipient, CancellationToken ct);
    Task<IReadOnlyDictionary<Guid, FormActionRecipientDeliveryRow>> ReadEmailDeliveriesAsync(IReadOnlyCollection<Guid> messageIds,
        CancellationToken ct);
    Task<IReadOnlyList<FormActionRecipient>> ListDeliveriesAsync(FormActionRecipientChannel channel,
        IReadOnlyCollection<Guid> messageIds, CancellationToken ct);
}
