using ArquitecturaBaseMultitenant.Application.Models.Features;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Contratos de la organización autorizada, por módulo y revisión aceptada. El origen definitivo corresponde a E4.</summary>
public interface IModuleCoverageReader
{
    Task<IReadOnlyList<ModuleCoverageRow>> ListAsync(Guid organizationId, IReadOnlyCollection<string> modules, CancellationToken ct);
}
