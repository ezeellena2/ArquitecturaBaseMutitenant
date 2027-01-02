using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Platform;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>El seguimiento de cada caso y la apertura de cada consulta. Toda lectura filtra por el ámbito.</summary>
public interface IWorkCaseFollowUpRepository
{
    /// <summary>Serializa las intervenciones sobre un caso, también la primera, que todavía no tiene fila.</summary>
    Task LockAsync(Guid caseId, CancellationToken ct);

    Task<WorkCaseFollowUp?> FindAsync(Guid? tenantId, string functionKey, Guid caseId, CancellationToken ct);
    void Add(WorkCaseFollowUp followUp);

    /// <summary>Los casos dudosos que alguien ya concilió.</summary>
    Task<IReadOnlyList<Guid>> ListResolvedAsync(Guid? tenantId, DateTime sinceUtc, CancellationToken ct);

    /// <summary>Quién lo tiene tomado, según su evento de auditoría.</summary>
    Task<Guid?> FindHolderAsync(Guid takenEventId, CancellationToken ct);

    Task<WorkScopeOpeningRow?> FindOpeningAsync(Guid eventId, CancellationToken ct);

    Task DeleteExpiredAsync(DateTime beforeUtc, int batchSize, CancellationToken ct);
}
