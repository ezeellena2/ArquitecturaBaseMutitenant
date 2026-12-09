namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Asignaciones de un módulo que impiden mover o borrar un rol de la organización.</summary>
public interface IRoleUsageReader
{
    Task<bool> HasAssignmentsAsync(Guid roleId, CancellationToken cancellationToken);
}
