using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormEmailDeliveryObserver(IFormActionRecipientRepository recipients, FormEmailNoticeIssuer issuer,
    ITenantContext tenant) : IOutboxDeliveryObserver
{
    public string Key => OutboxChannel.Email;
    public bool ObservesSettlements => true;

    public Task RecordAcceptedAsync(Guid messageId, OutboxDeliveryReceipt receipt, DateTime acceptedAtUtc, CancellationToken ct) =>
        Task.CompletedTask;

    public Task RecordExpiredAsync(Guid messageId, DateTime expiredAtUtc, CancellationToken ct) => RecordSettlementAsync(messageId, ct);

    public async Task RecordSettlementAsync(Guid messageId, CancellationToken ct)
    {
        if (tenant.TenantId is null) return;
        var linked = await recipients.ListDeliveriesAsync(FormActionRecipientChannel.Email, [messageId], ct);
        foreach (var recipient in linked)
        {
            var delivery = await recipients.ReadEmailDeliveryAsync(recipient, ct);
            if (delivery.State is FormActionRecipientState.Failed or FormActionRecipientState.Unconfirmed)
                await issuer.EnqueueStallAsync(recipient.ExecutionId, ct);
        }
    }
}
