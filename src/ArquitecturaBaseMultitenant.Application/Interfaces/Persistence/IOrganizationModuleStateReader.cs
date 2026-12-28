using ArquitecturaBaseMultitenant.Application.Models.Features;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Lee módulos y pedidos exclusivamente de la organización del acceso activo.</summary>
public interface IOrganizationModuleStateReader
{
    Task<IReadOnlyList<OrganizationModuleSnapshot>> ListAsync(CancellationToken ct);
    Task<string?> FindRequestKeyAsync(Guid id, CancellationToken ct);
    DateOnly LocalDate(DateTime instantUtc, string timeZoneId);
}
