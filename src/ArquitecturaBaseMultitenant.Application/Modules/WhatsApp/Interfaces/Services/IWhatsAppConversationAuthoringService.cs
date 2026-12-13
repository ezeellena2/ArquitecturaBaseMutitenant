using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

internal interface IWhatsAppConversationAuthoringService
{
    Task<bool> TryApplyDocumentAsync(StructuredIncomingDocument incoming, CancellationToken ct);

    Task<bool> TryApplyTurnAsync(RunWhatsAppAssistantTurn message, WhatsAppPreparedConversationTurn prepared, CancellationToken ct);
}
