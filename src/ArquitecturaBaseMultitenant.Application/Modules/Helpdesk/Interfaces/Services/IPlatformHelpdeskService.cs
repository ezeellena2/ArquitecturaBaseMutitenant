using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>Consulta la bandeja común sin abrir una organización.</summary>
public interface IPlatformHelpdeskService
{
    Task<Result<PlatformHelpdeskPageResponse>> ListAsync(PlatformHelpdeskQuery query, CancellationToken ct);
}
