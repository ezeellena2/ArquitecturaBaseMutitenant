using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>Autentica el cuerpo original antes de buscar la organización vinculada y guardar una señal.</summary>
public interface IHelpdeskWebhookService
{
    Task<Result> ReceiveAsync(Stream body, string? signature, CancellationToken ct);
    Task<Result<bool>> ScheduleRefreshAsync(HelpdeskTicketChange change, CancellationToken ct);
}
