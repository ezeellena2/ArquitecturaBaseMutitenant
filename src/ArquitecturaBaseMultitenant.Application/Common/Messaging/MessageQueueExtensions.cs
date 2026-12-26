using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Common.Messaging;

/// <summary>El aviso para una hora: lo deja quien fija el vencimiento, en su misma transacción, y nadie tiene que recorrer nada por reloj.</summary>
public static class MessageQueueExtensions
{
    /// <summary>El aviso vence con el reloj de la base y se compara con el de la copia: sale apenas después de la fecha, para no llegar antes.</summary>
    private static readonly TimeSpan ClockMargin = TimeSpan.FromSeconds(2);

    /// <summary>Entrega el mensaje a esa hora, o enseguida si ya pasó.</summary>
    public static Task SendAtAsync<TMessage>(this IMessageQueue queue, TMessage message, DateTime dueUtc, DateTime nowUtc, CancellationToken ct)
        where TMessage : class, IQueuedMessage
    {
        ArgumentNullException.ThrowIfNull(queue);
        var wait = dueUtc - nowUtc;
        return queue.SendAsync(message, wait > TimeSpan.Zero ? wait + ClockMargin : TimeSpan.Zero, ct);
    }
}
