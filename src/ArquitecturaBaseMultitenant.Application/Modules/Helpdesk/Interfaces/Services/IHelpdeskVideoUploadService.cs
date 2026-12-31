using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>Recibe por índice y cierra el manifiesto de una reserva de la persona que pide soporte.</summary>
public interface IHelpdeskVideoUploadService
{
    Task<Result> UploadAsync(Guid grantId, int index, Stream content, CancellationToken ct);
    Task<Result<HelpdeskVideoGrantResponse>> CompleteAsync(Guid grantId, CancellationToken ct);
}
