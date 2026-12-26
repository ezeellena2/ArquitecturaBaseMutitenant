using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Common.Messaging;

/// <summary>El aviso para una hora: lo deja quien fija el vencimiento, en su misma transacción, y nadie tiene que recorrer nada por reloj.</summary>
public static class MessageQueueExtensions
{
    /// <summary>El aviso vence con el reloj de la base y se compara con el de la copia: sale apenas después de la fecha, para no llegar antes.</summary>
    private static readonly TimeSpan ClockMargin = TimeSpan.FromSeconds(2);

    /// <summary>
    /// La hora de un aviso, redondeada hacia arriba. La base guarda la fecha con menos precisión: sin redondear, el que se deja con el
    /// cambio y el que se vuelve a pedir al arrancar serían dos avisos distintos, y así se guarda uno solo.
    /// </summary>
    public static DateTime NoticeTime(DateTime dueUtc, TimeSpan step)
    {
        var over = dueUtc.Ticks % step.Ticks;
        return over == 0 ? dueUtc : dueUtc.AddTicks(step.Ticks - over);
    }

    /// <summary>Entrega el mensaje a esa hora, o enseguida si ya pasó.</summary>
    public static Task SendAtAsync<TMessage>(this IMessageQueue queue, TMessage message, DateTime dueUtc, DateTime nowUtc, CancellationToken ct)
        where TMessage : class, IQueuedMessage
    {
        ArgumentNullException.ThrowIfNull(queue);
        var wait = dueUtc - nowUtc;
        return queue.SendAsync(message, wait > TimeSpan.Zero ? wait + ClockMargin : TimeSpan.Zero, ct);
    }
}
