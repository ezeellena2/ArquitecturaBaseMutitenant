using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>El ámbito surge del contexto. El bloqueo cubre el alta y dura hasta el commit.
/// Set avanza la versión incluso al comprobar la clave actual. En la misma transacción audita
/// solo los cambios de estado, la autoría y el motivo seguro, nunca el secreto ni la sesión.</summary>
internal interface IOrganizationOpenRouterConnectionRepository
{
    Task<OrganizationOpenRouterConnection> ReadAsync(CancellationToken ct);
    Task<OrganizationOpenRouterConnection> LockAsync(CancellationToken ct);
    void Set(OrganizationOpenRouterConnection connection, Guid userId, string? safeReason);
}
