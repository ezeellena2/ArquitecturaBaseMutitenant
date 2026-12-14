using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

/// <summary>
/// Contesta las ráfagas de los chats como trabajo del turno del asistente de cada organización (ADR 0080, KAN-705), y atiende
/// el sobre por ráfaga que todavía publica la versión anterior durante un despliegue (0060).
/// </summary>
public interface IWhatsAppAssistantTurnService : IQueuedMessageConsumer<RunWhatsAppAssistantTurn>,
    IOrganizationTurnWork<RunWhatsAppAssistantTurns>
{
    /// <summary>El rescate: encola el turno del alcance activo si no tiene otro vigente.</summary>
    Task<Result> ResumeTurnAsync(CancellationToken ct);
}
