using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>Solo los participantes vigentes que optaron por recibir avisos del pedido.</summary>
public interface IHelpdeskNoticeDeliveryRepository
{
    const string Channel = "helpdesk.notice";
    Task<IReadOnlyList<HelpdeskNoticeSubscriber>> ListAsync(Guid requestId, Guid? after, DateTime nowUtc, CancellationToken ct);
    void Add(HelpdeskNoticeDelivery delivery);
}
