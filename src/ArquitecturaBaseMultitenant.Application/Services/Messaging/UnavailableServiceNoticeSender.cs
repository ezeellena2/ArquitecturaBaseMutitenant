using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Services.Messaging;

/// <summary>Sin el módulo de mensajería se mantiene únicamente la novedad de la campana.</summary>
internal sealed class UnavailableServiceNoticeSender : IServiceNoticeSender, IServiceNoticeAvailability
{
    public Task<ServiceNoticeAvailability> ReadAsync(Guid userId, CancellationToken ct) =>
        Task.FromResult(new ServiceNoticeAvailability(false, false, false, false));

    public Task<OutboxDeliveryReceipt> SendAsync(ServiceNoticeTarget target, IServiceNoticePreference preference,
        IChannelReceiptSender transport, CancellationToken ct) =>
        Task.FromResult(OutboxDeliveryReceipt.Rejected("ServiceNotice.Unavailable", retryable: false));
}
