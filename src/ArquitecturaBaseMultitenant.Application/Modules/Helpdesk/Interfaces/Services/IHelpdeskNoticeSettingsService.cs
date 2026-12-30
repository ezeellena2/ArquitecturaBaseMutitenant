using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>Preferencias del participante vigente en la organización activa.</summary>
public interface IHelpdeskNoticeSettingsService
{
    Task<Result<HelpdeskNoticePreferencesResponse>> GetAsync(Guid? requestId, CancellationToken ct);
    Task<Result<HelpdeskNoticePreferencesResponse>> UpdateAsync(UpdateHelpdeskNoticePreferencesRequest request, CancellationToken ct);
    Task<Result> MuteAsync(Guid requestId, MuteHelpdeskRequest request, CancellationToken ct);
}
