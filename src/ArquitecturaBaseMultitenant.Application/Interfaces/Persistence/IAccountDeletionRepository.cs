namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Reclamo durable y purga de credenciales globales de una cuenta vencida.</summary>
public interface IAccountDeletionRepository
{
    Task<Guid?> ClaimAsync(Guid leaseId, DateTime nowUtc, DateTime leaseExpiresAtUtc, CancellationToken ct);
    /// <summary>Corre el vencimiento de una reserva vigente y bloquea la cuenta. Falso si venció, es de otra copia o la baja ya no corresponde.</summary>
    Task<bool> RenewLeaseAsync(Guid userId, Guid leaseId, DateTime nowUtc, DateTime leaseExpiresAtUtc, CancellationToken ct);
    Task PurgeCredentialsAsync(Guid userId, CancellationToken ct);
}
