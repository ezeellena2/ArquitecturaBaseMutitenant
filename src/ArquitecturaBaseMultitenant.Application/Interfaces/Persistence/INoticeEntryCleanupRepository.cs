namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Retira novedades privadas en la organización activa y dentro de la transacción de quien llama.</summary>
public interface INoticeEntryCleanupRepository
{
    /// <summary>Las organizaciones con novedades vencidas, en cualquier estado. Es la única lectura fuera de una organización.</summary>
    Task<IReadOnlyList<Guid>> ListOrganizationIdsWithExpiredAsync(DateTime throughUtc, CancellationToken ct);
    Task DeletePeriodAsync(Guid memberId, Guid periodId, CancellationToken ct);
    Task<int> DeleteExpiredAsync(DateTime throughUtc, int batchSize, CancellationToken ct);
}
