using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;

/// <summary>Abre una lectura autorizada y posicionable para que la Api atienda un único pedido HTTP de rangos.</summary>
public interface IFileRangeReader
{
    Task<Result<StoredFileResponse>> OpenAsync(StoredFileRange range, CancellationToken ct);
}
