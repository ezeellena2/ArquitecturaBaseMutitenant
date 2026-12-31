using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>Sugerencias para una persona que está preparando un pedido compartido.</summary>
public interface IHelpdeskSimilarService
{
    Task<Result<HelpdeskSimilarResponse>> SearchAsync(HelpdeskSimilarRequest request, CancellationToken ct);
}
