using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>Abre un pedido o una captura de la bandeja con una entrada auditada por consulta.</summary>
public interface IPlatformHelpdeskDetailService
{
    Task<Result<PlatformHelpdeskRequestDetailResponse>> GetAsync(Guid id, CancellationToken ct);
    Task<Result<StoredFileResponse>> CaptureAsync(Guid id, Guid fileId, StoredFileVariant variant, CancellationToken ct);
}
