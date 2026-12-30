using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>Al escribir bloquea la membresía incluso en el alta y el participante al silenciar. Devuelve null sin acceso.</summary>
internal interface IHelpdeskNoticeSettingsRepository
{
    Task<HelpdeskNoticePreferencesResponse?> ReadAsync(HelpdeskMemberAccess actor, Guid? requestId, bool forUpdate, CancellationToken ct);
    IVersioned SetChoices(HelpdeskMemberAccess actor, HelpdeskNoticeChoices choices);
    void SetMute(HelpdeskMemberAccess actor, Guid requestId, DateTime? untilUtc);
}
