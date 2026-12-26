using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>
/// Disparo puntual agendado en el transporte RabbitMQ para comprobar y emitir el correo «Chats esperando» (D6) al cumplirse
/// <c>NotifyAfterMinutes</c> en una organización (<paramref name="TenantId"/> con valor) o en Plataforma (<c>null</c>, KAN-472).
/// Sin equipo ni pedido de rearme, revisa lo vencido y termina: es lo que deja un cambio de destinatario, o la versión anterior.
/// </summary>
/// <param name="TenantId">La organización; null en Plataforma.</param>
/// <param name="TeamId">El equipo por el que se agendó.</param>
/// <param name="WaitingSinceUtc">
/// Cubre a quien espera desde esta fecha o antes: el que empezó a esperar después trae su propia señal.
/// </param>
/// <param name="CoversTeam">
/// Va por todos los que ya esperaban cuando cambió el equipo o se soltaron sus chats, que no tienen una propia para el plazo de hoy:
/// sigue al que espera hace más hasta que no queda ninguno. En falso va por un solo chat.
/// </param>
/// <param name="Rearm">Al recuperar, reactivar o cambiar el Asistente, agenda también lo que todavía no vence.</param>
/// <param name="AssistantExpiryUtc">La fecha del Asistente que se espera. Si cambió la habilitación, manda la base.</param>
public sealed record CheckWhatsAppWaitingNotices(Guid? TenantId = null, Guid? TeamId = null, DateTime? WaitingSinceUtc = null,
    bool CoversTeam = false, bool Rearm = false, DateTime? AssistantExpiryUtc = null) : IQueuedMessage
{
    /// <summary>
    /// Cuándo vuelve una señal que llegó antes del plazo; null si ya atendieron a los que cubre. Cada señal deja a lo sumo una, así
    /// una bandeja que se atiende a tiempo no las acumula.
    /// </summary>
    internal DateTime? NextCheckUtc(Guid teamId, DateTime oldestWaitingSinceUtc, int notifyAfterMinutes) =>
        TeamId != teamId || WaitingSinceUtc is not { } coveredUtc || oldestWaitingSinceUtc > coveredUtc
            ? null
            : (CoversTeam ? oldestWaitingSinceUtc : coveredUtc).AddMinutes(notifyAfterMinutes);
}
