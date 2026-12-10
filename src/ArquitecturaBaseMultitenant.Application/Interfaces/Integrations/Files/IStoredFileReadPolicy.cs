using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;

/// <summary>Comprueba el vínculo exacto del módulo y los permisos actuales de quien lee.</summary>
public interface IStoredFileReadPolicy
{
    Error NotFound { get; }

    Task<bool> CanReadAsync(StoredFileReadTarget target, CancellationToken ct);

    StoredFileDelivery DeliveryFor(string verifiedMediaType);
}
