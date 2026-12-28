using ArquitecturaBaseMultitenant.Domain.Legal;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Pedidos globales. Las escrituras se serializan con la misma reserva de cuenta que usa la baja.</summary>
public interface IDataExportRepository
{
    void Add(DataExport export);
    void Remove(DataExport export);
    Task<DataExport?> GetAsync(Guid id, CancellationToken ct);
    Task<DataExport?> GetForUpdateAsync(Guid id, CancellationToken ct);
    Task<DataExport?> PendingAsync(Guid userId, CancellationToken ct);
    Task<IReadOnlyList<Guid>> RevokeAsync(Guid userId, CancellationToken ct);
    Task RemoveReleasedAsync(Guid userId, CancellationToken ct);
    Task<IReadOnlyList<DataExport>> ListPendingAsync(DateTime startedAtUtc, Guid? after, int limit, CancellationToken ct);
}
