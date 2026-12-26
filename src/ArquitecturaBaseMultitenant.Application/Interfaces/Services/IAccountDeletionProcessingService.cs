using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>Los pasos de la baja diferida: reclama una cuenta, planifica dónde limpiar, procesa cada organización por separado y confirma el cierre global.</summary>
public interface IAccountDeletionProcessingService
{
    /// <summary>Toma esa cuenta si le toca ahora. Null si no: se canceló, ya se cumplió o la lleva otro aviso.</summary>
    Task<Result<AccountDeletionClaim?>> ClaimAsync(Guid userId, CancellationToken ct);
    Task<Result<AccountDeletionWork>> PlanAsync(AccountDeletionClaim claim, CancellationToken ct);
    Task<Result> ProcessTenantAsync(AccountDeletionWork work, AccountDeletionTenantRow tenant, CancellationToken ct);
    Task<Result> CompleteAsync(AccountDeletionWork work, CancellationToken ct);
    /// <summary>La baja falló: conserva la reserva hasta el próximo intento y deja su aviso.</summary>
    Task<Result> PostponeAsync(AccountDeletionClaim claim, CancellationToken ct);
    Task<Result<ConsumerDataRetentionPage>> ListExpiredRetentionsAsync(Guid consumerTenantId, RetentionCursor? after, CancellationToken ct);
    Task<Result> ProcessRetentionAsync(ConsumerDataRetentionRow expired, CancellationToken ct);
    /// <summary>No se pudieron reemplazar: anota el próximo intento de esas copias de un espacio personal y deja un aviso para todas.</summary>
    Task<Result> PostponeRetentionsAsync(IReadOnlyCollection<ConsumerDataRetentionRow> failed, CancellationToken ct);
}
