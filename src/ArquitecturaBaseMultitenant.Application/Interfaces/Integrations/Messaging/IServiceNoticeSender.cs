using ArquitecturaBaseMultitenant.Application.Models.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

/// <summary>Último paso de un intento reservado por el outbox, fuera de la transacción del pedido.</summary>
internal interface IServiceNoticeSender
{
    Task<OutboxDeliveryReceipt> SendAsync(ServiceNoticeTarget target, IServiceNoticePreference preference,
        IChannelReceiptSender transport, CancellationToken ct);
}

/// <summary>Resuelve juntos el vínculo verificado actual del método pedido, los permisos y las preferencias del grupo.</summary>
internal interface IServiceNoticePreference
{
    Task<ServiceNotice?> AuthorizeAsync(ServiceNoticeTarget target, Guid phoneMethodId, CancellationToken ct);
}
