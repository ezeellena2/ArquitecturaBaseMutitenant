using ArquitecturaBaseMultitenant.Application.Models.Legal;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;

/// <summary>
/// Aviso neutral de que terminó una membresía (E16, precisión 9): lo reciben los módulos que guardan datos de la persona en la
/// organización. Corre en la UoW y el alcance de la organización del llamador, sin abrir otra: sacar a alguien, revocar o purgar la
/// última invitación pendiente de quien no entró (tenga cuenta o no) y la baja de la cuenta. Quien no quiera perder esos datos al
/// purgarla lo dice antes, en <see cref="IMembershipRetentionParticipant"/>.
/// </summary>
public interface IMembershipEndParticipant
{
    Task OnEndedAsync(MembershipEndContext context, CancellationToken ct);
}
