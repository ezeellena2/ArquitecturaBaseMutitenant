using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormActionDeliveryEventRepository
{
    void Add(FormActionDeliveryEvent entry);
    Task<bool> ExistsAsync(Guid id, CancellationToken ct);
    Task<bool> ContainsRetryAsync(FormActionDeliveryEvent request, CancellationToken ct);
}
