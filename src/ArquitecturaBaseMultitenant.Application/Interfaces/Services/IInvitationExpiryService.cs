using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>
/// El vencimiento de las invitaciones en la auditoría de la organización del alcance, en cualquier estado que esté. Lo llama un
/// trabajo en segundo plano: una invitación vence por fecha, sin que nadie haga nada, y su vencimiento queda registrado una sola vez.
/// </summary>
public interface IInvitationExpiryService
{
    /// <summary>
    /// Registra una tanda de invitaciones vencidas, con la fecha en que vencieron y el sistema como actor, y dice si puede quedar
    /// otra: la tanda vino llena y registró algo.
    /// </summary>
    Task<Result<bool>> RecordExpiredAsync(CancellationToken cancellationToken);
}
