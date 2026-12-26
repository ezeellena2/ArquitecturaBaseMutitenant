using ArquitecturaBaseMultitenant.Application.Models.Legal;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Reclamo durable y purga de credenciales globales de una cuenta vencida.</summary>
public interface IAccountDeletionRepository
{
    /// <summary>
    /// Toma esa cuenta si su baja venció y nadie la tiene. Si sigue pedida y no se pudo, devuelve la hora desde la que se puede.
    /// </summary>
    Task<AccountDeletionReservation> ClaimAsync(Guid userId, Guid leaseId, DateTime nowUtc, DateTime leaseExpiresAtUtc, CancellationToken ct);
    /// <summary>Todas las bajas pedidas que no se cumplieron, venzan cuando venzan.</summary>
    Task<IReadOnlyList<ScheduledAccountDeletionRow>> ListScheduledAsync(CancellationToken ct);
    /// <summary>Corre el vencimiento de una reserva vigente y bloquea la cuenta. Falso si venció, es de otra copia o la baja ya no corresponde.</summary>
    Task<bool> RenewLeaseAsync(Guid userId, Guid leaseId, DateTime nowUtc, DateTime leaseExpiresAtUtc, CancellationToken ct);
    Task PurgeCredentialsAsync(Guid userId, CancellationToken ct);
}
