using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;

/// <summary>Revalida al entregar la respuesta sin entregar datos al transporte antes de tiempo.</summary>
public interface IWhatsAppServiceNoticeReplyBuilder
{
    Task<WhatsAppOutboundMessage?> BuildAsync(WhatsAppServiceNoticeReply reply, CancellationToken ct);
}
