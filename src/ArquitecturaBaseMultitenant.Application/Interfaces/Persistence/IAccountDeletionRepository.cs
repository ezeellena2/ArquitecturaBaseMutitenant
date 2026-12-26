using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Retention;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Reclamo durable y purga de credenciales globales de una cuenta vencida.</summary>
public interface IAccountDeletionRepository
{
    /// <summary>Toma esa cuenta si su baja venció y nadie la tiene. No espera a quien esté escribiendo en ella.</summary>
    Task<bool> ClaimAsync(Guid userId, Guid leaseId, DateTime nowUtc, DateTime leaseExpiresAtUtc, CancellationToken ct);
    /// <summary>Si a esa cuenta le toca ahora: su baja venció y nadie la tiene.</summary>
    Task<bool> IsDueAsync(Guid userId, DateTime nowUtc, CancellationToken ct);
    /// <summary>Una página de las bajas pedidas que no se cumplieron, venzan cuando venzan, por fecha e Id, después de <paramref name="after"/>.</summary>
    Task<IReadOnlyList<ScheduledAccountDeletionRow>> ListScheduledAsync(RetentionCursor? after, int limit, CancellationToken ct);
    /// <summary>
    /// Bloquea la cuenta mientras dure la transacción y, si su reserva vence antes de <paramref name="renewBeforeUtc"/>, la corre a
    /// <paramref name="leaseExpiresAtUtc"/>.
    /// </summary>
    Task<AccountDeletionLease> RenewLeaseAsync(Guid userId, Guid leaseId, DateTime nowUtc, DateTime renewBeforeUtc, DateTime leaseExpiresAtUtc, CancellationToken ct);
    Task PurgeCredentialsAsync(Guid userId, CancellationToken ct);
}
