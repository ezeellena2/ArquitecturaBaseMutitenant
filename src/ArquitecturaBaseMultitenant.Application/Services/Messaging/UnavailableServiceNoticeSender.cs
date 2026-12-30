using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Services.Messaging;

/// <summary>Sin el módulo de mensajería se mantiene únicamente la novedad de la campana.</summary>
internal sealed class UnavailableServiceNoticeSender : IServiceNoticeSender
{
    public Task<OutboxDeliveryReceipt> SendAsync(ServiceNoticeTarget target, IServiceNoticePreference preference,
        IChannelReceiptSender transport, CancellationToken ct) =>
        Task.FromResult(OutboxDeliveryReceipt.Rejected("ServiceNotice.Unavailable", retryable: false));
}
