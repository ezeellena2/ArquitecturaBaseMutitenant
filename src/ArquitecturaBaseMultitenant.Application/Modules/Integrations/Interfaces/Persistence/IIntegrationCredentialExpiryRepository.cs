using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Domain.Integrations;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;

/// <summary>Qué credenciales están por vencer: las que muestra la campana y las que todavía no se avisaron.</summary>
public interface IIntegrationCredentialExpiryRepository
{
    /// <summary>
    /// Las organizaciones con el módulo prendido, también las suspendidas, y alguna credencial vigente sin avisar que vence hasta esa hora.
    /// </summary>
    Task<IReadOnlyList<Guid>> ListOrganizationsAsync(DateTime nowUtc, DateTime cutoffUtc, CancellationToken cancellationToken);

    /// <summary>Cuándo vencen las credenciales vigentes de la organización que todavía no se avisaron, sin repetir.</summary>
    Task<IReadOnlyList<DateTime>> ListUnreportedDatesAsync(DateTime nowUtc, CancellationToken cancellationToken);

    Task<IReadOnlyList<IntegrationCredentialExpiryRow>> ListWindowAsync(DateTime nowUtc, DateTime cutoffUtc, int limit,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<IntegrationCredentialSecret>> LockUnreportedAsync(DateTime nowUtc, DateTime cutoffUtc, int limit,
        CancellationToken cancellationToken);
}
