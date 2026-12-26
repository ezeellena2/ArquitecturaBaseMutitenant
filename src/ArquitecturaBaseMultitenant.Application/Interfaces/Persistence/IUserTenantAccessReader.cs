using ArquitecturaBaseMultitenant.Application.Models.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Consulta los accesos de una identidad global para selección y perfil.</summary>
public interface IUserTenantAccessReader
{
    /// <summary>Solo ids de organizaciones activas donde la cuenta es integrante activo. El consumidor comprueba el equipo en su ámbito.</summary>
    Task<IReadOnlyList<Guid>> ListActiveBusinessIdsAsync(Guid userId, Guid? after, int limit, CancellationToken ct);

    Task<IReadOnlyList<UserTenantAccessRow>> ListForUserAsync(Guid userId,
        CancellationToken cancellationToken);
}
