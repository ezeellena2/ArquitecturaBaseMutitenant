using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>Solicita o descarga la copia de los datos de la cuenta autenticada.</summary>
public interface IDataExportService
{
    Task<Result<DataExportResponse>> RequestAsync(RequestDataExportRequest request, CancellationToken ct);
    Task<Result<StoredFileResponse>> DownloadAsync(Guid id, CancellationToken ct);
}
