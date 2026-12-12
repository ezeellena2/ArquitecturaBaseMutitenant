using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;

/// <summary>Abre para un despacho privado un PDF vinculado y activo en el alcance del consumidor.</summary>
public interface IStructuredFormDocumentSource
{
    Task<Result<StoredFileResponse>> OpenAsync(Guid fileId, CancellationToken ct);
    Task<bool> CanDispatchAsync(Guid fileId, CancellationToken ct) => Task.FromResult(false);
}
