using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>
/// Deja en la auditoría lo que se confirmó desde WhatsApp, sin título ni texto: quien prestó el teléfono tiene que poder verlo. Lo
/// hecho en la app no se audita, porque autor y fecha ya están en el pedido. Corre dentro de la transacción de quien guarda.
/// </summary>
internal sealed class HelpdeskChannelWriter(IExecutionActorContext actors, IAuditLog audit)
{
    internal void Record(HelpdeskRequest request)
    {
        if (actors.Actor?.Channel == CapabilityChannel.WhatsApp)
            audit.Record(AuditAction.Updated, nameof(HelpdeskRequest), request.Id, new Dictionary<string, object?>());
    }
}
