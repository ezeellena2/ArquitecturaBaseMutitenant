using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>Los pasos de la baja diferida: reclama una cuenta, planifica dónde limpiar, procesa cada organización por separado y confirma el cierre global.</summary>
public interface IAccountDeletionProcessingService
{
    Task<Result<AccountDeletionReservation>> ClaimAsync(Guid userId, CancellationToken ct);
    Task<Result<AccountDeletionWork>> PlanAsync(AccountDeletionClaim claim, CancellationToken ct);
    Task<Result> ProcessTenantAsync(AccountDeletionWork work, AccountDeletionTenantRow tenant, CancellationToken ct);
    Task<Result> CompleteAsync(AccountDeletionWork work, CancellationToken ct);
    Task<Result<ConsumerDataRetentionPage>> ListExpiredRetentionsAsync(Guid consumerTenantId, RetentionCursor? after, CancellationToken ct);
    Task<Result> ProcessRetentionAsync(ConsumerDataRetentionRow expired, CancellationToken ct);
}
