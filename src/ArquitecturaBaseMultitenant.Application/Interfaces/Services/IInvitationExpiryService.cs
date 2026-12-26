using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Invitations;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>
/// El vencimiento de las invitaciones en la auditoría de su organización, en cualquier estado que esté. Una invitación vence por fecha,
/// sin que nadie haga nada: al emitirla queda un aviso para esa hora, y su vencimiento se registra una sola vez, con la fecha en que
/// venció y el sistema como actor.
/// </summary>
public interface IInvitationExpiryService : IQueuedMessageConsumer<CheckInvitationExpiries>
{
    /// <summary>
    /// Vuelve a dejar, en la organización del alcance, el aviso de cada vencimiento sin registrar, también de los que todavía no llegaron:
    /// los de las invitaciones que emitió la versión anterior, que no dejaba aviso, y los que se perdieron con la cola. Va por páginas, después
    /// de <paramref name="after"/>, y devuelve desde dónde sigue la próxima, o null si no queda.
    /// </summary>
    Task<Result<DateTime?>> RequestPendingAsync(DateTime? after, CancellationToken cancellationToken);
}
