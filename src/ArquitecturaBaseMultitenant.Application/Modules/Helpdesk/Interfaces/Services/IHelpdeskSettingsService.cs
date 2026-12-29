using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>Consulta y edición de topes desde Plataforma.</summary>
public interface IHelpdeskSettingsService
{
    Task<Result<HelpdeskSettingsResponse>> GetAsync(CancellationToken ct);
    Task<Result<HelpdeskSettingsResponse>> UpdateAsync(UpdateHelpdeskSettingsRequest request, CancellationToken ct);
}
