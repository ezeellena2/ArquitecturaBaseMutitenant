using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>Transacciones cortas antes y después de escribir la copia en el almacenamiento privado.</summary>
public interface IDataExportPreparationService
{
    Task<Result<DataExportClaim?>> ClaimAsync(Guid id, CancellationToken ct);
    Task<Result<bool>> PublishAsync(DataExportClaim claim, VerifiedFile file, CancellationToken ct);
}
