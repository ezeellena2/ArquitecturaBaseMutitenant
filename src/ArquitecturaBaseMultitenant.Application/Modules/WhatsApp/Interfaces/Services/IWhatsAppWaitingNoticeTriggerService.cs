using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

/// <summary>Consume <see cref="CheckWhatsAppWaitingNotices"/> para emitir avisos de espera vencidos de organización o Plataforma (KAN-472).</summary>
public interface IWhatsAppWaitingNoticeTriggerService : IQueuedMessageConsumer<CheckWhatsAppWaitingNotices>,
    IQueuedMessageConsumer<RecheckWhatsAppWaitingNotices>
{
    Task<Result> RequestRecoveryAsync(CancellationToken cancellationToken);
}
