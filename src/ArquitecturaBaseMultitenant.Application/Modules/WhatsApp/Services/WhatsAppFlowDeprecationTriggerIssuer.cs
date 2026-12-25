using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Deja en la transacción que llama la señal que retoma el retiro de los Flows (trabajo 13). Quien deja un vínculo con algo por hacer
/// deja también quién lo mire a esa hora: nada depende de un recorrido por reloj.
/// </summary>
internal sealed class WhatsAppFlowDeprecationTriggerIssuer(IMessageQueue queue, ITenantContext tenant, TimeProvider clock)
{
    /// <summary>La señal vence con el reloj de la base y se compara con el de la copia: sale apenas después de la fecha, para no llegar antes.</summary>
    private static readonly TimeSpan ClockMargin = TimeSpan.FromSeconds(2);

    /// <summary>Lo que tarda en volver lo que otra transacción tenía tomado, y lo menos que espera una señal que llegó antes de su fecha.</summary>
    private static readonly TimeSpan RetryWait = TimeSpan.FromSeconds(30);

    /// <summary>La pausa entre dos tramos de una organización: deja pasar a los demás mensajes de la cola.</summary>
    private static readonly TimeSpan TurnPause = TimeSpan.FromSeconds(5);

    internal Task OrganizationAsync(CancellationToken ct) => queue.SendAsync(new CheckWhatsAppFlowDeprecation(tenant.RequiredTenantId), ct);

    internal Task FormAsync(Guid formId, CancellationToken ct) =>
        queue.SendAsync(new CheckWhatsAppFlowDeprecation(tenant.RequiredTenantId, WhatsAppFlowDeprecationSignal.Form, formId), ct);

    /// <summary>
    /// Mirar lo que vence a esa hora, o enseguida si ya pasó. La señal lleva siempre la fecha: quien la deja y quien la toma son copias
    /// distintas, y con el reloj apenas atrasado la segunda no vería nada vencido y la daría por hecha.
    /// </summary>
    internal Task DueAsync(DateTime dueUtc, CancellationToken ct)
    {
        var wait = dueUtc - clock.GetUtcNow().UtcDateTime;
        return SendDueAsync(dueUtc, wait > TimeSpan.Zero ? wait + ClockMargin : TimeSpan.Zero, ct);
    }

    /// <summary>
    /// La señal llegó antes de su fecha, porque los relojes de las copias y de la base no coinciden: vuelve cuando llega. Con un mínimo,
    /// para no dar vueltas mientras tanto.
    /// </summary>
    internal Task DeferAsync(DateTime dueUtc, CancellationToken ct)
    {
        var earliestUtc = clock.GetUtcNow().UtcDateTime + RetryWait;
        return DueAsync(dueUtc > earliestUtc ? dueUtc : earliestUtc, ct);
    }

    /// <summary>Queda más por retirar, vencido a esa hora, de lo que entra en un mensaje.</summary>
    internal Task NextTurnAsync(DateTime dueUtc, CancellationToken ct) => SendDueAsync(dueUtc, TurnPause, ct);

    /// <summary>Otra transacción tenía tomado algo vencido a esa hora.</summary>
    internal Task RetryDueAsync(DateTime dueUtc, CancellationToken ct) => SendDueAsync(dueUtc, RetryWait, ct);

    /// <summary>La misma página, porque otra transacción tenía tomado algo por marcar.</summary>
    internal Task RetryPageAsync(CheckWhatsAppFlowDeprecation page, CancellationToken ct) => queue.SendAsync(page, RetryWait, ct);

    internal Task NextPageAsync(CheckWhatsAppFlowDeprecation page, Guid after, CancellationToken ct) =>
        queue.SendAsync(page with { After = after }, ct);

    /// <summary>Desde Plataforma, buscar las organizaciones con algo abierto.</summary>
    internal Task PlatformAsync(TimeSpan delay, CancellationToken ct) => queue.SendAsync(new CheckWhatsAppFlowDeprecation(null), delay, ct);

    private Task SendDueAsync(DateTime dueUtc, TimeSpan delay, CancellationToken ct) =>
        queue.SendAsync(new CheckWhatsAppFlowDeprecation(tenant.RequiredTenantId, WhatsAppFlowDeprecationSignal.Due, DueUtc: dueUtc), delay, ct);
}
