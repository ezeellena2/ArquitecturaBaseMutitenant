using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

/// <summary>
/// Fases de la deprecación en Meta de los Flows cuya versión ya no se usa, en la organización del claim, una UoW cada una (E17, B9).
/// Ningún método llama a Meta adentro de su transacción. Una señal corre <see cref="ReviewAsync"/>, o <see cref="ReserveAsync"/> y
/// <see cref="DeprecateAsync"/> mientras haya un turno reservado. Cada fase que deja algo por hacer deja la señal que lo retoma. Con el
/// módulo apagado en la organización (0069) no se marca ni se reserva nada.
/// </summary>
public interface IWhatsAppFlowDeprecationService
{
    /// <summary>
    /// Fase 1 del trabajo por reloj: marca lo que ya no se usa en una página de los vínculos de la organización y devuelve desde dónde
    /// sigue, o <c>null</c> en la última.
    /// </summary>
    Task<Result<Guid?>> MarkRetiredAsync(Guid? after, CancellationToken cancellationToken);

    /// <summary>
    /// Fase 1: a los vínculos sin marcar de esa página (los de un formulario o los de toda la organización) les pregunta a Forms, fuera de
    /// la UoW, si su versión ya no se usa. Los retirados pasan a «Pendiente» y los que siguen en uso quedan sin fecha. Vuelve a dejar la
    /// señal de lo que ya estaba marcado, y la de la página que sigue.
    /// </summary>
    Task<Result> ReviewAsync(CheckWhatsAppFlowDeprecation signal, CancellationToken cancellationToken);

    /// <summary>Pide revisar la organización entera, sin hacerlo acá.</summary>
    Task<Result> RequestReviewAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Fase 2: bajo el bloqueo del binding, uno marcado al que le toca con sesiones vigentes se vuelve a mirar en su último vencimiento, y
    /// uno con una respuesta recibida a tiempo sin capturar espera a que se cierre; el primero que no tiene ninguna queda en curso con su
    /// turno. <paramref name="seen"/> trae los que este recorrido ya miró y suma los de esta vuelta: <c>null</c> sin ninguno nuevo quiere
    /// decir que no queda nada.
    /// </summary>
    Task<Result<WhatsAppFlowDeprecationWork?>> ReserveAsync(ISet<Guid> seen, CancellationToken cancellationToken);

    /// <summary>El recorrido se cortó por su tope: si queda algo vencido que no miró, deja la señal del tramo siguiente.</summary>
    Task<Result> ContinueAsync(ISet<Guid> seen, CancellationToken cancellationToken);

    /// <summary>
    /// Fases 3 y 4: fuera de toda UoW llama a Meta con el token de un número de esa WABA (sin ninguno es un rechazo), y si el turno
    /// quedó sin confirmar consulta por id, nombre y WABA antes de repetir; después guarda el resultado con <see cref="CompleteAsync"/>.
    /// </summary>
    Task<Result> DeprecateAsync(WhatsAppFlowDeprecationWork work, CancellationToken cancellationToken);

    /// <summary>Fase 4: guarda lo que pasó en Meta con el turno que lo pidió; un turno viejo no escribe (<c>StaleFence</c>).</summary>
    Task<Result> CompleteAsync(WhatsAppFlowDeprecationWork work, WhatsAppFlowDeprecationOutcome outcome, CancellationToken cancellationToken);
}
