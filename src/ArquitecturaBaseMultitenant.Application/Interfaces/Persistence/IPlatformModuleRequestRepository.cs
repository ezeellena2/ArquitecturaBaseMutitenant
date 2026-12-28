using ArquitecturaBaseMultitenant.Domain.Features;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Acceso de Plataforma bajo la clave del cierre de la organización y la del módulo.</summary>
public interface IPlatformModuleRequestRepository
{
    Task<ModuleRequest?> GetForDecisionAsync(Guid id, Guid tenantId, string key, CancellationToken ct);
    Task<int> CancelPendingAsync(Guid tenantId, CancellationToken ct);
    Task TouchPendingAsync(Guid tenantId, string key, CancellationToken ct);
}
