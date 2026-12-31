using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>Comprobación final de un aviso saliente y de la respuesta al envío aceptado.</summary>
public interface IHelpdeskNoticePolicy : IServiceNoticePreference
{
    Task<string?> ReplyLinkAsync(ServiceNoticeTarget target, Guid verifiedUserId, CancellationToken ct, Guid? phoneMethodId = null);
}
