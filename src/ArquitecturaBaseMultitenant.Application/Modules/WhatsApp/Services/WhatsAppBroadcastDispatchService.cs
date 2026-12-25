using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Manda una tanda de la difusión que más espera, dentro del alcance de la organización, por el número que elige la regla
/// única de envío (<see cref="WhatsAppBroadcastChannelResolver"/>), la misma que la crea y la reanuda. Sin un número que la
/// mande, la difusión queda en <c>Paused</c> con su motivo (<c>ChannelReconnectRequired</c>, <c>ChannelRestricted</c>,
/// <c>ChannelPaymentMissing</c> o <c>ChannelUnavailable</c>) y el número que la frena; <see cref="PauseNextAsync"/> retira lo
/// que tenía en la cola (mientras tanto la cola no lo manda: cada mensaje lleva su difusión y se mira al salir), y sigue cuando
/// alguien toca «Reanudar». Si dejó de mandar el número que la encoló, lo que quedó atado a él vuelve a pendiente: con otro que
/// la pueda mandar sale por ese y no se pausa. Solo si Meta rechazó, pausó o dio de baja la plantilla en una cuenta de la
/// organización sus destinatarios quedan como no enviados, con el motivo. Respeta el tope de Meta por 24 horas
/// (<see cref="WhatsAppBroadcastBudgetResolver"/>): lo que no entra sale cuando se libera lugar y, si antes termina su plazo,
/// queda en pausa para que alguien la reprograme; si Meta no dice el tope, esa difusión espera y las demás siguen, y tras
/// varias vueltas seguidas se pausa con <c>ChannelUnavailable</c>; un token rechazado marca el número
/// para reconectar y la pausa con <c>ChannelReconnectRequired</c>. Al salir vuelve a mirar el consentimiento: quien ya no acepta
/// promociones no recibe. Con el módulo apagado no encola nada y <see cref="PauseNextAsync"/> saca de la cola todo lo que no
/// salió: la difusión no se pausa, sigue cuando el módulo vuelve.
/// </summary>
internal sealed partial class WhatsAppBroadcastDispatchService(IWhatsAppBroadcastReader reader, IWhatsAppBroadcastRepository broadcasts,
    WhatsAppBroadcastChannelResolver channels, WhatsAppBroadcastBudgetResolver budgets, WhatsAppChannelUsageWriter usage,
    WhatsAppBroadcastQueueWriter queue, WhatsAppModulePolicy module, IUnitOfWork unitOfWork, TimeProvider clock,
    ILogger<WhatsAppBroadcastDispatchService> logger)
    : IWhatsAppBroadcastDispatchService
{
    internal const int BatchSize = 500;

    public Task<Result<bool>> DispatchNextAsync(CancellationToken cancellationToken, TriggerWhatsAppBroadcast? trigger = null) =>
        OperationLog.RunAsync<bool>(logger, clock, "WhatsAppBroadcastDispatch", async () =>
        {
            if (!await module.IsCurrentEnabledAsync(cancellationToken)) return false;
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            if (await FindNextPlanAsync(nowUtc, trigger, cancellationToken) is not { } plan
                || plan.Budget.Kind == WhatsAppBroadcastBudgetKind.Exhausted) return false;
            var dispatched = await unitOfWork.ExecuteInTransactionAsync<Result<bool>>(ct => ApplyAsync(plan, trigger, ct),
                CommitPolicy.OnSuccess, cancellationToken);
            if (plan.Budget.Kind == WhatsAppBroadcastBudgetKind.Unavailable && dispatched is { IsSuccess: true, Value: true })
                LimitUnavailable(logger, plan.BroadcastId, WhatsAppBroadcastLimitGuard.FailedRunsBeforePause);
            return dispatched;
        });

    public Task<Result<bool>> PauseNextAsync(CancellationToken cancellationToken, TriggerWhatsAppBroadcast? trigger = null) =>
        OperationLog.RunAsync<bool>(logger, clock, "WhatsAppBroadcastPause", async () =>
        {
            var enabled = await module.IsCurrentEnabledAsync(cancellationToken);
            var stopped = trigger?.ScheduleRevision is not null ? trigger.BroadcastId
                : enabled ? await FindNextStoppedAsync(cancellationToken) : await reader.FindNextQueuedAsync(cancellationToken);
            if (stopped is not { } broadcastId) return false;
            return await unitOfWork.ExecuteInTransactionAsync<Result<bool>>(ct => WithdrawAsync(broadcastId, enabled, trigger, ct),
                CommitPolicy.OnSuccess, cancellationToken);
        });

    /// <summary>
    /// Antes de la transacción, la difusión que sale y qué hacer con ella: la regla elige el número y Meta dice cuántos pueden
    /// salir por él. Una cuyo tope Meta no dijo espera a la vuelta siguiente, y sigue la que le sigue (KAN-109).
    /// </summary>
    private async Task<WhatsAppBroadcastPlan?> FindNextPlanAsync(DateTime nowUtc, TriggerWhatsAppBroadcast? trigger, CancellationToken ct)
    {
        var target = trigger?.ScheduleRevision is null ? null : (Guid?)trigger.BroadcastId;
        while (await reader.FindNextDueAsync(nowUtc, budgets.Waiting, ct, target) is { } due)
        {
            // Terminado su plazo solo falta cerrarla: no hace falta un número ni preguntarle el tope a Meta.
            if (due.WindowEnded) return new(due.Id, default, new(WhatsAppBroadcastBudgetKind.WindowEnded, 0));
            var resolution = await channels.ResolveAsync(due.TemplateId, ct);
            var budget = resolution.Channel is { } channel
                ? await budgets.ResolveAsync(due.Id, channel, BatchSize, nowUtc, ct)
                : new WhatsAppBroadcastBudget(WhatsAppBroadcastBudgetKind.Ready, BatchSize);
            if (budget.Kind != WhatsAppBroadcastBudgetKind.Waiting) return new(due.Id, resolution, budget);
        }
        return null;
    }

    private async Task<Result<bool>> ApplyAsync(WhatsAppBroadcastPlan plan, TriggerWhatsAppBroadcast? trigger, CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var (broadcastId, resolution, budget) = plan;
        var size = budget.Size;
        if (budget.Kind == WhatsAppBroadcastBudgetKind.Ready && resolution.Channel is { } sending)
        {
            // Dos copias pueden haber calculado el tope antes de esta transacción: la organización se serializa y el cupo se vuelve
            // a contar (KAN-299). El conteo es de toda la organización, así que el lock también, aunque salgan por números distintos (KAN-675).
            await broadcasts.LockDailyLimitAsync(sending.Id, ct);
            if (budget.Limit is { } max)
            {
                size = Math.Min(BatchSize, max - await reader.CountContactsSentSinceAsync(nowUtc.AddHours(-24), ct));
                if (size <= 0) return false;
            }
        }
        if (budget.Kind == WhatsAppBroadcastBudgetKind.ReconnectRequired)
            await usage.MarkReconnectRequiredAsync(resolution.Channel!.PhoneNumberId, ct);
        if (await broadcasts.GetForUpdateAsync(broadcastId, null, ct) is not { } broadcast
            || trigger?.ScheduleRevision is { } revision && broadcast.ScheduleRevision != revision) return false;
        var validity = await channels.BroadcastValidityAsync(ct);
        nowUtc = clock.GetUtcNow().UtcDateTime;
        broadcast.TightenWindow(validity);
        if (broadcast.IsWindowExpired(nowUtc, validity))
        {
            broadcast.ExpireWindow(nowUtc);
            return true;
        }
        if (budget.Kind == WhatsAppBroadcastBudgetKind.WindowEnded || !broadcast.IsDue(nowUtc)) return false;
        if (PauseOf(resolution, budget) is { } pause)
        {
            broadcast.Pause(pause.ChannelId, pause.Reason, nowUtc);
            return true;
        }
        broadcast.Start(nowUtc);
        // Pide uno más que la tanda para saber en esta misma vuelta si ya no queda nadie pendiente.
        var fetched = await broadcasts.ListPendingAsync(broadcast.Id, size + 1, ct);
        var hasMore = fetched.Count > size;
        var pending = hasMore ? fetched.Take(size).ToArray() : fetched;
        if (resolution.Channel is { } channel)
            await queue.EnqueueAsync(broadcast, resolution.Template!, channel, pending, nowUtc, validity, ct);
        else
            foreach (var recipient in pending) recipient.Fail(resolution.Error?.Code ?? WhatsAppErrors.TemplateNotApprovedCode, nowUtc);
        if (!hasMore && !pending.Any(recipient => recipient.Status is WhatsAppRecipientStatus.Pending or WhatsAppRecipientStatus.Queued)
            && !await broadcasts.HasQueuedAsync(broadcast.Id, ct)) broadcast.Finish(nowUtc);
        return true;
    }

    // La pausa: la de la regla (con el número que la frena), la de un token que Meta rechazó o la de un tope que no llega.
    private static (Guid? ChannelId, WhatsAppBroadcastPauseReason Reason)? PauseOf(WhatsAppBroadcastResolution resolution,
        WhatsAppBroadcastBudget budget) => budget.Kind switch
        {
            WhatsAppBroadcastBudgetKind.ReconnectRequired => (resolution.Channel!.Id, WhatsAppBroadcastPauseReason.ChannelReconnectRequired),
            WhatsAppBroadcastBudgetKind.Unavailable => (resolution.Channel!.Id, WhatsAppBroadcastPauseReason.ChannelUnavailable),
            _ => StopOf(resolution),
        };

    // La pausa que pide la regla de envío, con el número que la frena; null si hay un número que la mande.
    private static (Guid? ChannelId, WhatsAppBroadcastPauseReason Reason)? StopOf(WhatsAppBroadcastResolution resolution) =>
        resolution.PauseReason is { } reason ? (resolution.Blocker?.Id, reason) : null;

    /// <summary>
    /// Primero concilia los cierres omitidos, incluso si el outbox ya venció. Con números sanos, de la cola activa solo
    /// interesan las pausadas o canceladas y las que tienen algo atado a un número que ya no es el que manda. La decisión se
    /// vuelve a tomar bajo el bloqueo de la difusión.
    /// </summary>
    private async Task<Guid?> FindNextStoppedAsync(CancellationToken ct)
    {
        if (await reader.FindExpiredQueuedAsync(clock.GetUtcNow().UtcDateTime, ct) is { } expired) return expired;
        var onlyStopped = await channels.AllConnectedAsync(ct);
        var resolutions = new Dictionary<Guid, WhatsAppBroadcastResolution>();
        foreach (var queued in await reader.ListQueuedAsync(ct, onlyStopped))
        {
            if (IsHalted(queued.Status)) return queued.BroadcastId;
            if (!resolutions.TryGetValue(queued.TemplateId, out var resolution))
                resolutions[queued.TemplateId] = resolution = await channels.ResolveAsync(queued.TemplateId, ct);
            if (queued.HeldByNumber || StopOf(resolution) is not null) return queued.BroadcastId;
        }
        return null;
    }

    /// <summary>
    /// Saca de la cola una tanda de la difusión. Lo que se decidió antes del lock se vuelve a mirar bajo el lock: alguien pudo
    /// reanudarla, o su número volver, y entonces no se toca. Una pausada o cancelada queda como está; una que la regla frena se
    /// pausa con lo que la frena ahora, no con lo que la frenaba antes del lock; y de las demás vuelve solo lo que la cola retuvo
    /// por su número: la tanda siguiente lo manda por el que corresponde o, si ninguno la puede mandar, queda en pausa.
    /// </summary>
    private async Task<Result<bool>> WithdrawAsync(Guid broadcastId, bool enabled, TriggerWhatsAppBroadcast? trigger, CancellationToken ct)
    {
        // El lock de la difusión no deja que una tanda la dé por enviada mientras le devuelve destinatarios.
        if (await broadcasts.GetForUpdateAsync(broadcastId, null, ct) is not { } broadcast
            || trigger?.ScheduleRevision is { } revision && broadcast.ScheduleRevision != revision) return false;
        var validity = await channels.BroadcastValidityAsync(ct);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        broadcast.TightenWindow(validity);
        if (await queue.ReconcileAsync(broadcast, BatchSize, nowUtc, validity, trigger, ct)) return true;
        if (trigger is { Closing: true } && !broadcast.IsWindowExpired(nowUtc, validity)) return false;
        var running = enabled && !IsHalted(broadcast.Status);
        var resolution = running ? await channels.ResolveAsync(broadcast.TemplateId, ct) : default;
        var stop = StopOf(resolution);
        // Lo retenido por su número lo encuentra la vuelta. Un aviso dirigido no recorre la cola de la difusión para buscarlo.
        var onlyHeld = running && stop is null;
        if (onlyHeld && trigger?.ScheduleRevision is not null) return false;
        var queued = await broadcasts.ListQueuedAsync(broadcast.Id, null, BatchSize, ct, onlyHeldByNumber: onlyHeld);
        if (queued.Count == 0)
        {
            if (stop is { } idle) broadcast.Pause(idle.ChannelId, idle.Reason, nowUtc);
            return false;
        }
        // Lo retenido no tiene otro número por donde salir (la plantilla no está aprobada en su cuenta): se pausa como sin ninguno.
        if (onlyHeld && resolution.Channel is null) stop = (null, WhatsAppBroadcastPauseReason.ChannelUnavailable);
        var withdrawn = await queue.WithdrawAsync(queued, nowUtc, ct);
        if (withdrawn > 0)
        {
            broadcast.ClearWindowFull();
            // Con el módulo apagado no se pausa: vuelve a salir cuando se prenda. Tampoco si lo retenido sale por otro número.
            if (stop is { } current) broadcast.Pause(current.ChannelId, current.Reason, nowUtc);
            else broadcast.Reopen();
        }
        // Lo que otra copia está reservando no sale (la cola lo posterga) y vuelve en la próxima vuelta. Lo retenido no espera
        // otra: la misma vuelta sigue con lo que quede y lo manda por el que corresponde.
        return withdrawn > 0 && (onlyHeld || queued.Count == BatchSize);
    }

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "WhatsApp broadcast {BroadcastId} paused: Meta did not return its messaging limit in {FailedRuns} runs in a row.")]
    private static partial void LimitUnavailable(ILogger logger, Guid broadcastId, int failedRuns);

    // Pausada o cancelada: lo que dejó en la cola no sale (la cola lo retiene al mandarlo) y la vuelta lo saca.
    private static bool IsHalted(WhatsAppBroadcastStatus status) =>
        status is WhatsAppBroadcastStatus.Paused or WhatsAppBroadcastStatus.Cancelled;

    private sealed record WhatsAppBroadcastPlan(Guid BroadcastId, WhatsAppBroadcastResolution Resolution, WhatsAppBroadcastBudget Budget);
}
