using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

/// <summary>
/// Fases de la deprecación en Meta de los Flows cuya versión ya no se usa, en la organización del claim, una UoW cada una (E17, B9).
/// Ningún método llama a Meta adentro de su transacción. El trabajo de fondo corre, por organización, <see cref="MarkRetiredAsync(CancellationToken)"/> y
/// después <see cref="ReserveAsync"/> y <see cref="DeprecateAsync"/> mientras haya un turno reservado. Con el módulo apagado en la
/// organización (0069), las dos primeras fases no hacen nada.
/// </summary>
public interface IWhatsAppFlowDeprecationService
{
    /// <summary>
    /// Fase 1: a los vínculos publicados, sin marcar y con la mirada vencida les pregunta a Forms, fuera de la UoW, si su versión ya no se
    /// usa; los retirados pasan a «Pendiente» y los demás se vuelven a mirar a los 15 minutos.
    /// </summary>
    Task<Result> MarkRetiredAsync(CancellationToken cancellationToken) =>
        MarkRetiredAsync(includeDeferred: false, cancellationToken);

    Task<Result> MarkRetiredAsync(bool includeDeferred, CancellationToken cancellationToken);

    /// <summary>
    /// Fase 2: bajo el bloqueo del binding, uno marcado al que le toca con sesiones vigentes o respuestas recibidas a tiempo sin capturar
    /// se vuelve a mirar en su último vencimiento; el primero que no tiene ninguna queda en curso con su turno. <c>null</c> si en esta
    /// vuelta no queda ninguno.
    /// </summary>
    Task<Result<WhatsAppFlowDeprecationWork?>> ReserveAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Fases 3 y 4: fuera de toda UoW llama a Meta con el token de un número de esa WABA (sin ninguno es un rechazo), y si el turno
    /// quedó sin confirmar consulta por id, nombre y WABA antes de repetir; después guarda el resultado con <see cref="CompleteAsync"/>.
    /// </summary>
    Task<Result> DeprecateAsync(WhatsAppFlowDeprecationWork work, CancellationToken cancellationToken);

    /// <summary>Fase 4: guarda lo que pasó en Meta con el turno que lo pidió; un turno viejo no escribe (<c>StaleFence</c>).</summary>
    Task<Result> CompleteAsync(WhatsAppFlowDeprecationWork work, WhatsAppFlowDeprecationOutcome outcome, CancellationToken cancellationToken);
}
