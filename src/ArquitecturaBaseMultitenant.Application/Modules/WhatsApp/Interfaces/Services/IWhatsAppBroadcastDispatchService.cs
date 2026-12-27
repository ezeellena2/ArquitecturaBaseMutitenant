using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

/// <summary>
/// El envío de las difusiones de la organización actual, por pasos, desde el worker. Repetidos hasta <see cref="WhatsAppBroadcastStep.Idle"/> en
/// el mismo alcance, miran una vez a cada una: ninguna tapa a la que le sigue.
/// </summary>
public interface IWhatsAppBroadcastDispatchService
{
    /// <summary>Empieza la revisión de la organización; false si ya la reemplazó otra, que mira lo mismo.</summary>
    Task<Result<bool>> StartReviewAsync(CheckWhatsAppBroadcasts review, CancellationToken cancellationToken);

    /// <summary>
    /// Manda una tanda de la difusión que más espera, la pausa o la cierra. <paramref name="limitFailures"/> es cuántas revisiones seguidas
    /// llevan sin que Meta diga un tope.
    /// </summary>
    Task<Result<WhatsAppBroadcastStep>> DispatchNextAsync(CancellationToken cancellationToken, TriggerWhatsAppBroadcast? trigger = null,
        int limitFailures = 0);

    /// <summary>
    /// Con el módulo apagado o la organización suspendida, saca de la cola una tanda de lo que una difusión todavía no mandó y devuelve esos
    /// destinatarios a pendiente: los retoma cuando vuelve. También saca lo de una frenada, lo que venció y lo que encoló un número que ya no
    /// es el que manda.
    /// </summary>
    Task<Result<WhatsAppBroadcastStep>> PauseNextAsync(CancellationToken cancellationToken, TriggerWhatsAppBroadcast? trigger = null);
}
