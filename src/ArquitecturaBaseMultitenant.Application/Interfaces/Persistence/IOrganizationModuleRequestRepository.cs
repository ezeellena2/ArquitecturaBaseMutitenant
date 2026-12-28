using ArquitecturaBaseMultitenant.Domain.Features;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Escritura del pedido de la organización activa después de los bloqueos del cierre y del módulo.</summary>
public interface IOrganizationModuleRequestRepository
{
    Task LockOfferAsync(string key, CancellationToken ct);
    Task<ModuleRequest?> FindForUpdateAsync(Guid id, CancellationToken ct);
    void Add(ModuleRequest row);
    void MarkUpdated(ModuleRequest row, uint expectedVersion);
}
