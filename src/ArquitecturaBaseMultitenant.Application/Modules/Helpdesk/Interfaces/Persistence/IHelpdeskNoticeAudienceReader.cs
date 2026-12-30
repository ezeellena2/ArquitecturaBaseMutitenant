using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>Lee la reserva vigente, sus hechos y la membresía activa con permisos refrescados. Devuelve null al perder alcance.</summary>
internal interface IHelpdeskNoticeAudienceReader
{
    Task<HelpdeskNoticeAudienceRow?> ReadCurrentAsync(ServiceNoticeTarget target, CancellationToken ct);
}
