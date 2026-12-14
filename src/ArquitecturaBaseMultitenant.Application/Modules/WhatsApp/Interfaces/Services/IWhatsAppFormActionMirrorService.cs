using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

/// <summary>
/// Copia los avisos de las acciones a la conversación vinculada, como trabajo del turno de cada organización (ADR 0080, KAN-705),
/// y atiende el sobre por aviso que todavía publica la versión anterior durante un despliegue (0060).
/// </summary>
public interface IWhatsAppFormActionMirrorService : IQueuedMessageConsumer<CopyWhatsAppFormActionNotice>,
    IOrganizationTurnWork<CopyWhatsAppFormActionNotices>
{
    /// <summary>El rescate: encola el turno del alcance activo si no tiene otro vigente.</summary>
    Task<Result> ResumeTurnAsync(CancellationToken ct);
}
