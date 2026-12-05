using ArquitecturaBaseMultitenant.Domain.Authorization;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Prepara cambios de roles dentro de la transacción del servicio llamador.</summary>
public interface IRoleRepository
{
    Task<Role?> GetByIdAsync(Guid roleId, uint expectedVersion, CancellationToken cancellationToken);

    Task<Role?> GetByNameAsync(string name, CancellationToken cancellationToken);

    /// <summary>
    /// Bloquea la fila del rol para cambiar su alcance (<c>FOR NO KEY UPDATE</c>): espera a quien lo está asignando y lo
    /// hace esperar, así las personas se cuentan con lo confirmado (KAN-300).
    /// </summary>
    Task LockForScopeChangeAsync(Guid roleId, CancellationToken cancellationToken);

    /// <summary>
    /// Bloquea las filas de los roles que se asignan (<c>FOR SHARE</c>, en orden de id): dos asignaciones no se esperan entre
    /// sí, pero un cambio de alcance en curso sí, y después se lee el alcance nuevo (KAN-300).
    /// </summary>
    Task LockForAssignmentAsync(IReadOnlyCollection<Guid> roleIds, CancellationToken cancellationToken);

    void Add(Role role);

    void MarkUpdated(Role role);

    void Remove(Role role);
}
