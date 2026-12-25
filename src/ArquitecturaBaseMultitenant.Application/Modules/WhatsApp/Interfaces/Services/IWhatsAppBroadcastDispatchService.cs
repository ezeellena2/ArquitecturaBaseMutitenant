using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

/// <summary>El envío de las difusiones de la organización actual, por tandas, desde el worker.</summary>
public interface IWhatsAppBroadcastDispatchService
{
    /// <summary>Manda una tanda de la difusión que más espera; true si hizo algo (puede quedar más).</summary>
    Task<Result<bool>> DispatchNextAsync(CancellationToken cancellationToken, TriggerWhatsAppBroadcast? trigger = null);

    /// <summary>
    /// Con el módulo apagado, saca de la cola una tanda de lo que una difusión todavía no mandó y devuelve esos destinatarios a
    /// pendiente: la difusión queda en pausa y los retoma al prenderlo. También saca lo de una frenada y lo que encoló un número
    /// que ya no es el que manda. True si puede quedar más por sacar.
    /// </summary>
    Task<Result<bool>> PauseNextAsync(CancellationToken cancellationToken, TriggerWhatsAppBroadcast? trigger = null);
}
