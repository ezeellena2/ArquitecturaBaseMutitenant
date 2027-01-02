using ArquitecturaBaseMultitenant.Application.Models.Features;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>
/// Lee juntos el plan y las excepciones de la organización autorizada. Devuelve una fila por clave solicitada,
/// incluso sin plan ni excepción. Si la lectura falla, no puede responder como si no hubiera límites.
/// </summary>
public interface IOrganizationModuleLimitReader
{
    Task<IReadOnlyList<OrganizationModuleLimitRow>> ListAsync(Guid organizationId, IReadOnlyCollection<string> keys,
        CancellationToken ct);
}
