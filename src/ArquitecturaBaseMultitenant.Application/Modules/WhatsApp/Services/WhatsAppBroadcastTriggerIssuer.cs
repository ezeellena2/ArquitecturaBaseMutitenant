using ArquitecturaBaseMultitenant.Application.Common.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Deja en la transacción en curso los avisos de las difusiones: el de una campaña a su hora (KAN-440) y el que vuelve a mirar todas las de
/// la organización, porque se puede liberar un lugar del cupo o cambió algo que las frenaba (trabajo 12).
/// </summary>
internal sealed class WhatsAppBroadcastTriggerIssuer(
    ITenantContext tenantContext,
    IMessageQueue messageQueue,
    IOrganizationTurnQueue turns,
    TimeProvider clock)
{
    /// <summary>
    /// Lo que se espera para mirar la organización cuando la cola frena un mensaje o alguien deja su lugar: suelen venir muchos juntos, y uno
    /// solo los atiende a todos.
    /// </summary>
    internal static readonly TimeSpan BurstDelay = TimeSpan.FromSeconds(10);

    public async Task ScheduleAsync(WhatsAppBroadcast broadcast, CancellationToken ct, bool immediate = false)
    {
        var message = new TriggerWhatsAppBroadcast(tenantContext.RequiredTenantId, broadcast.Id, broadcast.ScheduleRevision);
        await ScheduleAtAsync(message, immediate ? null : broadcast.ScheduledAtUtc, ct);
        if (broadcast.EffectiveSendUntilUtc is { } close)
            await ScheduleAtAsync(message with { Closing = true }, close, ct);
    }

    /// <summary>Pide volver a dejar los avisos con fecha de la organización. Sin marca: una revisión que ya esperaba no los deja.</summary>
    public Task RequestRearmAsync(CancellationToken ct) =>
        messageQueue.SendAsync(new CheckWhatsAppBroadcasts(tenantContext.RequiredTenantId, Rearm: true), ct);

    /// <summary>Los avisos con fecha de una que quedó abierta, por si se perdieron: el inicio, si todavía no llegó, y el cierre.</summary>
    public async Task RearmAsync(WhatsAppOpenBroadcastRow broadcast, CancellationToken ct)
    {
        var message = new TriggerWhatsAppBroadcast(tenantContext.RequiredTenantId, broadcast.Id, broadcast.ScheduleRevision);
        if (broadcast.StartUtc > clock.GetUtcNow().UtcDateTime) await ScheduleAtAsync(message, broadcast.StartUtc, ct);
        await ScheduleAtAsync(message with { Closing = true }, broadcast.DeadlineUtc, ct);
    }

    public Task ScheduleAtAsync(TriggerWhatsAppBroadcast message, DateTime? scheduledAtUtc, CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        return messageQueue.SendAtAsync(message, scheduledAtUtc ?? nowUtc, nowUtc, ct);
    }

    /// <summary>
    /// Vuelve a mirar todas las difusiones de la organización, enseguida o pasada esa espera. Si ya hay un aviso sin empezar para antes, alcanza
    /// con ese; uno para más tarde queda reemplazado, y el que se atiende vuelve a pedir lo que falte.
    /// </summary>
    public Task ReviewAsync(CancellationToken ct, TimeSpan delay = default, int limitFailures = 0) =>
        turns.TrySendAsync(turnId => new CheckWhatsAppBroadcasts(tenantContext.RequiredTenantId, turnId, limitFailures), delay, ct);

    /// <summary>
    /// La revisión de una organización que se recupera. No cuenta con la que ya esperaba, que se pudo perder con la cola: su marca taparía a esta y
    /// a las que siguen hasta vencer.
    /// </summary>
    public Task RestartReviewAsync(CancellationToken ct) =>
        turns.ReplaceAsync(turnId => new CheckWhatsAppBroadcasts(tenantContext.RequiredTenantId, turnId), ct);

    /// <summary>La revisión que empieza suelta su marca: lo que cambie desde acá deja otra. False si ya la reemplazó una más temprana.</summary>
    public Task<bool> StartReviewAsync(CheckWhatsAppBroadcasts review, CancellationToken ct) => turns.TryStartAsync(review, ct);

    /// <summary>
    /// Cambió algo que decide si salen las difusiones de la organización, la del alcance u otra. Se deja sin mirar si hay alguna: una que otra
    /// transacción está guardando todavía no se ve. El número de Plataforma no manda difusiones.
    /// </summary>
    public Task RecheckAsync(CancellationToken ct) => RecheckAsync(tenantContext.TenantId, ct);

    /// <inheritdoc cref="RecheckAsync(CancellationToken)"/>
    public Task RecheckAsync(Guid? organizationId, CancellationToken ct) => organizationId is { } id
        ? messageQueue.SendAsync(new RecheckWhatsAppBroadcasts(id), ct)
        : Task.CompletedTask;
}
