using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

/// <summary>
/// Consumidor de un <see cref="IQueuedMessage"/> implementado por un servicio de Application (ADR 0076 §4).
/// La entrega es «al menos una vez»: el mismo mensaje puede llegar de nuevo, porque una excepción se reintenta con sus
/// esperas y porque, si la copia se cae entre el commit del consumidor y la marca del sobre, el barrido de huérfanos lo
/// vuelve a correr. Por eso <see cref="ConsumeAsync"/> tiene que poder repetirse sin repetir su efecto
/// (<c>docs/rules/trabajos-de-fondo.md</c>).
/// </summary>
public interface IQueuedMessageConsumer<in TMessage>
    where TMessage : class, IQueuedMessage
{
    /// <summary>
    /// Procesa el mensaje en su propia unidad de trabajo y comprueba ahí, con el lock de lo que toca, si ya lo hizo antes.
    /// Un efecto con un proveedor (Meta, correo, IA) cuyo resultado no se sabe, como un plazo vencido después de mandar, no se
    /// relanza para que se reintente: antes de llamar al proveedor se deja anotado el envío en curso y, ante respuesta incierta,
    /// se registra como «no se sabe si salió» (ADR 0066) y se devuelve un <see cref="Result"/> fallido, que no se reintenta.
    /// Solo se lanza lo que se puede repetir sin duplicar. Un fallo pasajero que no es un bug se devuelve como <see cref="Result"/> y
    /// el mensaje lo declara con <c>RetriesFailures</c>.
    /// </summary>
    Task<Result> ConsumeAsync(TMessage message, CancellationToken ct);

    /// <summary>Corre una vez, en un scope propio, cuando se agotaron los intentos; también tiene que poder repetirse.</summary>
    Task GiveUpAsync(TMessage message, CancellationToken ct) => Task.CompletedTask;
}
