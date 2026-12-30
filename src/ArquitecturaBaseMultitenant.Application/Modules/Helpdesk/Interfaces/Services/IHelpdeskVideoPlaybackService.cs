using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>Permiso temporal y apertura privada. El plazo procede de configuración del servidor.</summary>
public interface IHelpdeskVideoPlaybackService
{
    Task<Result<HelpdeskVideoReceipt>> IssueAsync(Guid requestId, Guid fileId, TimeSpan lifetime, CancellationToken ct);
    Task<Result<StoredFileResponse>> OpenAsync(Guid requestId, Guid fileId, string proof, CancellationToken ct);
}
