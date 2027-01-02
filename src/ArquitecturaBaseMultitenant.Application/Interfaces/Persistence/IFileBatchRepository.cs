using ArquitecturaBaseMultitenant.Application.Models.Platform;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Lo que falta borrar de un lote de la organización activa, y su reclamo para volver a pedirlo.</summary>
public interface IFileBatchRepository
{
    Task<FileBatchRow> ReadAsync(Guid tenantId, Guid batchId, StuckWorkWindow window, CancellationToken ct);

    /// <summary>Toma los archivos que siguen liberados y que nadie está borrando, y les suma el intento. Devuelve los que tomó.</summary>
    Task<IReadOnlyList<Guid>> ClaimAsync(Guid tenantId, IReadOnlyCollection<Guid> fileIds, DateTime nowUtc, CancellationToken ct);
}
