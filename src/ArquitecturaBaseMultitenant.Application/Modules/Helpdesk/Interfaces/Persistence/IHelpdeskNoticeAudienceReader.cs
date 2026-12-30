using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>
/// Lee la reserva vigente, sus hechos y la membresía activa con permisos refrescados. Para enviar, proyecta en la misma
/// consulta el titular e Id del LoginMethod solicitado de tipo Phone y verificado. Sin vínculo, VerifiedRecipient es null.
/// La respuesta por enlace no solicita un método.
/// </summary>
internal interface IHelpdeskNoticeAudienceReader
{
    Task<HelpdeskNoticeAudienceRow?> ReadCurrentAsync(ServiceNoticeTarget target, Guid? phoneMethodId, CancellationToken ct);
}
