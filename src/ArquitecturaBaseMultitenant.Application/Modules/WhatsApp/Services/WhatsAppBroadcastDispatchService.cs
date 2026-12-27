using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Messaging;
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
/// organización sus destinatarios quedan como no enviados, con el motivo. Al salir vuelve a mirar el consentimiento: quien ya no
/// acepta promociones no recibe. Con el módulo apagado o la organización suspendida no encola nada y <see cref="PauseNextAsync"/>
/// saca de la cola todo lo que no salió: la difusión no se pausa, sigue cuando vuelve.
///
/// Lo que espera deja su propio aviso en la misma transacción (trabajo 12), y nadie tiene que recorrerlo por reloj: uno solo por organización,
/// porque el cupo es de toda la organización. Con el tope de Meta por 24 horas lleno, para la hora en que se libera un lugar; si antes termina su
/// plazo, queda en pausa para que alguien la reprograme. Si Meta no dice el tope de un número, prueba de nuevo a los cinco minutos y las que
/// salen por otro siguen; a la tercera revisión seguida, las de ese número se pausan con <c>ChannelUnavailable</c>. Un token rechazado marca el
/// número para reconectar y la pausa con <c>ChannelReconnectRequired</c>.
/// </summary>
internal sealed partial class WhatsAppBroadcastDispatchService(IWhatsAppBroadcastReader reader, IWhatsAppBroadcastRepository broadcasts,
    WhatsAppBroadcastChannelResolver channels, WhatsAppBroadcastBudgetResolver budgets, WhatsAppChannelUsageWriter usage,
    WhatsAppBroadcastQueueWriter queue, WhatsAppBroadcastTriggerIssuer triggers, WhatsAppBroadcastPolicy policy, IUnitOfWork unitOfWork,
    TimeProvider clock, ILogger<WhatsAppBroadcastDispatchService> logger)
    : IWhatsAppBroadcastDispatchService
{
    internal const int BatchSize = 500;

    /// <summary>Con el cupo lleno, cada cuánto se le vuelve a preguntar el tope a Meta: lo puede subir sin que nos enteremos.</summary>
    internal static readonly TimeSpan LimitMemory = TimeSpan.FromHours(1);

    /// <summary>El tope de Meta es por 24 horas móviles.</summary>
    private static readonly TimeSpan LimitWindow = TimeSpan.FromHours(24);

    /// <summary>Los lugares se liberan de a uno, con el ritmo del día anterior: se junta lo que se libera en cinco minutos.</summary>
    private static readonly TimeSpan PlaceStep = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Cuándo se vuelve a mirar un cierre que encontró algo reservado por otra copia, y hasta cuándo después del plazo. La reserva dura menos;
    /// si algo queda peor que eso, lo retoma el arranque.
    /// </summary>
    private static readonly TimeSpan ClosingRetry = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ClosingMargin = TimeSpan.FromDays(1);

    // Las que este aviso ya miró buscando qué sacar de la cola. La que tiene todo tomado por otra copia no tapa a la que le sigue.
    private readonly HashSet<Guid> _looked = [];

    public Task<Result<bool>> StartReviewAsync(CheckWhatsAppBroadcasts review, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<bool>(logger, clock, "WhatsAppBroadcastReviewStart", () =>
        {
            ArgumentNullException.ThrowIfNull(review);
            return unitOfWork.ExecuteInTransactionAsync<Result<bool>>(async ct => await triggers.StartReviewAsync(review, ct),
                CommitPolicy.OnSuccess, cancellationToken);
        });

    public Task<Result<WhatsAppBroadcastStep>> DispatchNextAsync(CancellationToken cancellationToken, TriggerWhatsAppBroadcast? trigger = null,
        int limitFailures = 0) =>
        OperationLog.RunAsync<WhatsAppBroadcastStep>(logger, clock, "WhatsAppBroadcastDispatch", async () =>
        {
            if (!await policy.CanAdvanceAsync(cancellationToken)) return WhatsAppBroadcastStep.Idle;
            if (await FindNextPlanAsync(clock.GetUtcNow().UtcDateTime, trigger, limitFailures, cancellationToken) is not { } plan)
                return budgets.IsWaiting ? await AskLaterAsync(limitFailures, cancellationToken) : WhatsAppBroadcastStep.Idle;
            var dispatched = await unitOfWork.ExecuteInTransactionAsync<Result<WhatsAppBroadcastStep>>(ct => ApplyAsync(plan, trigger, ct),
                CommitPolicy.OnSuccess, cancellationToken);
            if (plan.Budget.Kind == WhatsAppBroadcastBudgetKind.Unavailable
                && dispatched is { IsSuccess: true, Value: WhatsAppBroadcastStep.Advanced })
                LimitUnavailable(logger, plan.BroadcastId, WhatsAppBroadcastBudgetResolver.FailuresBeforePause);
            return dispatched;
        });

    public Task<Result<WhatsAppBroadcastStep>> PauseNextAsync(CancellationToken cancellationToken, TriggerWhatsAppBroadcast? trigger = null) =>
        OperationLog.RunAsync<WhatsAppBroadcastStep>(logger, clock, "WhatsAppBroadcastPause", async () =>
        {
            var enabled = await policy.CanAdvanceAsync(cancellationToken);
            Guid? stopped;
            if (trigger?.ScheduleRevision is not null) stopped = _looked.Contains(trigger.BroadcastId) ? null : trigger.BroadcastId;
            else if (enabled) stopped = await FindNextStoppedAsync(cancellationToken);
            else stopped = await reader.FindNextQueuedAsync(_looked, cancellationToken);
            if (stopped is not { } broadcastId) return WhatsAppBroadcastStep.Idle;
            return await unitOfWork.ExecuteInTransactionAsync<Result<WhatsAppBroadcastStep>>(ct => WithdrawAsync(broadcastId, enabled, trigger, ct),
                CommitPolicy.OnSuccess, cancellationToken);
        });

    /// <summary>
    /// Ya no queda ninguna que pueda avanzar y a alguna Meta no le dijo el tope: un aviso para volver a preguntarlo, el mismo para todas.
    /// </summary>
    private Task<Result<WhatsAppBroadcastStep>> AskLaterAsync(int limitFailures, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync<Result<WhatsAppBroadcastStep>>(async ct =>
        {
            await triggers.ReviewAsync(ct, WhatsAppBroadcastBudgetResolver.RetryDelay, limitFailures + 1);
            return WhatsAppBroadcastStep.Idle;
        }, CommitPolicy.OnSuccess, cancellationToken);

    /// <summary>
    /// Antes de la transacción, la próxima difusión con algo para hacer y qué hacer con ella: la regla elige el número y Meta dice su tope. Una que
    /// espera el tope o un lugar no se toca, y sigue la que le sigue (KAN-109).
    /// </summary>
    private async Task<WhatsAppBroadcastPlan?> FindNextPlanAsync(DateTime nowUtc, TriggerWhatsAppBroadcast? trigger, int limitFailures,
        CancellationToken ct)
    {
        var target = trigger?.ScheduleRevision is null ? null : (Guid?)trigger.BroadcastId;
        while (await reader.FindNextDueAsync(nowUtc, budgets.Skipped, ct, target) is { } due)
        {
            // Terminado su plazo solo falta cerrarla: no hace falta un número ni preguntarle el tope a Meta.
            if (due.WindowEnded) return new(due.Id, default, new(WhatsAppBroadcastBudgetKind.WindowEnded));
            var resolution = await channels.ResolveAsync(due.TemplateId, ct);
            var budget = resolution.Channel is { } channel
                ? await budgets.ResolveAsync(channel, limitFailures, ct)
                : new WhatsAppBroadcastBudget(WhatsAppBroadcastBudgetKind.Known);
            if (budget.Kind is not (WhatsAppBroadcastBudgetKind.Waiting or WhatsAppBroadcastBudgetKind.Full)) return new(due.Id, resolution, budget);
            budgets.Skip(due.Id);
        }
        return null;
    }

    private async Task<Result<WhatsAppBroadcastStep>> ApplyAsync(WhatsAppBroadcastPlan plan, TriggerWhatsAppBroadcast? trigger, CancellationToken ct)
    {
        var (broadcastId, resolution, budget) = plan;
        // Dos copias pueden haber preguntado el tope a la vez: la organización se serializa y el cupo se cuenta acá adentro (KAN-299). El
        // conteo es de toda la organización, así que el lock también, aunque salgan por números distintos (KAN-675).
        if (budget.Kind == WhatsAppBroadcastBudgetKind.Known && resolution.Channel is { } sending)
            await broadcasts.LockDailyLimitAsync(sending.Id, ct);
        if (budget.Kind == WhatsAppBroadcastBudgetKind.ReconnectRequired)
            await usage.MarkReconnectRequiredAsync(resolution.Channel!.PhoneNumberId, ct);
        if (await LockAsync(broadcastId, trigger, ct) is not { } broadcast) return Skip(broadcastId);
        var validity = await channels.BroadcastValidityAsync(ct);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        broadcast.TightenWindow(validity);
        if (broadcast.IsWindowExpired(nowUtc, validity))
        {
            broadcast.ExpireWindow(nowUtc);
            return WhatsAppBroadcastStep.Advanced;
        }
        // Mientras se preguntaba el tope o se esperaba el lock, alguien la pausó, la canceló o la reprogramó: puede haber otra esperando.
        if (budget.Kind == WhatsAppBroadcastBudgetKind.WindowEnded || !broadcast.IsDue(nowUtc)) return Skip(broadcastId);
        // O Plataforma apagó el módulo o suspendió la organización.
        if (!await policy.CanAdvanceAsync(ct)) return WhatsAppBroadcastStep.Idle;
        if (PauseOf(resolution, budget) is { } pause)
        {
            broadcast.Pause(pause.ChannelId, pause.Reason, nowUtc);
            return WhatsAppBroadcastStep.Advanced;
        }
        var size = budget.Limit is { } max ? await ReservePlacesAsync(max, nowUtc, ct) : BatchSize;
        if (size <= 0)
        {
            budgets.Fill();
            return Skip(broadcastId);
        }
        await SendBatchAsync(broadcast, resolution, size, nowUtc, validity, ct);
        return WhatsAppBroadcastStep.Advanced;
    }

    /// <summary>Sigue con la que le sigue: este aviso puede ser el único que quedaba para las demás.</summary>
    private WhatsAppBroadcastStep Skip(Guid broadcastId)
    {
        budgets.Skip(broadcastId);
        return WhatsAppBroadcastStep.Skipped;
    }

    /// <summary>Lo mismo, al buscar qué sacar de la cola: de esta ya no hay nada que se pueda retirar.</summary>
    private WhatsAppBroadcastStep Looked(Guid broadcastId)
    {
        _looked.Add(broadcastId);
        return WhatsAppBroadcastStep.Skipped;
    }

    /// <summary>La difusión, bloqueada; null si ya no está o si el aviso es de una programación anterior.</summary>
    private async Task<WhatsAppBroadcast?> LockAsync(Guid broadcastId, TriggerWhatsAppBroadcast? trigger, CancellationToken ct) =>
        await broadcasts.GetForUpdateAsync(broadcastId, null, ct) is { } broadcast
            && (trigger?.ScheduleRevision is not { } revision || broadcast.ScheduleRevision == revision) ? broadcast : null;

    /// <summary>
    /// Cuántos entran en el cupo, hasta una tanda. Si está lleno, deja el aviso para cuando se libera un lugar, que mira a toda la
    /// organización: la que más espera sale primero. Mientras tanto se le vuelve a preguntar el tope a Meta una vez por hora.
    /// </summary>
    private async Task<int> ReservePlacesAsync(int max, DateTime nowUtc, CancellationToken ct)
    {
        var sinceUtc = nowUtc - LimitWindow;
        var used = await reader.CountContactsSentSinceAsync(sinceUtc, ct);
        if (used < max) return Math.Min(BatchSize, max - used);
        var wait = LimitMemory;
        // El lugar se libera recién pasado ese instante, y el aviso no tiene que llegar antes.
        if (await reader.FindPlaceReleaseAsync(sinceUtc, used - max, ct) is { } takenAtUtc
            && MessageQueueExtensions.NoticeTime(takenAtUtc + LimitWindow + TimeSpan.FromSeconds(1), PlaceStep) - nowUtc is var release
            && release < wait) wait = release;
        await triggers.ReviewAsync(ct, wait);
        return 0;
    }

    private async Task SendBatchAsync(WhatsAppBroadcast broadcast, WhatsAppBroadcastResolution resolution, int size, DateTime nowUtc,
        TimeSpan validity, CancellationToken ct)
    {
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
        if (await reader.FindExpiredQueuedAsync(clock.GetUtcNow().UtcDateTime, _looked, ct) is { } expired) return expired;
        var onlyStopped = await channels.AllConnectedAsync(ct);
        var resolutions = new Dictionary<Guid, WhatsAppBroadcastResolution>();
        foreach (var queued in await reader.ListQueuedAsync(ct, onlyStopped))
        {
            if (_looked.Contains(queued.BroadcastId)) continue;
            if (IsHalted(queued.Status)) return queued.BroadcastId;
            if (!resolutions.TryGetValue(queued.TemplateId, out var resolution))
                resolutions[queued.TemplateId] = resolution = await channels.ResolveAsync(queued.TemplateId, ct);
            if (queued.HeldByNumber || StopOf(resolution) is not null) return queued.BroadcastId;
        }
        return null;
    }

    /// <summary>Concilia el cierre de la difusión, saca de la cola una tanda de lo que no puede salir y deja el aviso de lo que falte.</summary>
    private async Task<Result<WhatsAppBroadcastStep>> WithdrawAsync(Guid broadcastId, bool enabled, TriggerWhatsAppBroadcast? trigger,
        CancellationToken ct)
    {
        // El lock de la difusión no deja que una tanda la dé por enviada mientras le devuelve destinatarios.
        if (await LockAsync(broadcastId, trigger, ct) is not { } broadcast) return Looked(broadcastId);
        var validity = await channels.BroadcastValidityAsync(ct);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        broadcast.TightenWindow(validity);
        if (trigger is { Closing: false, ScheduleRevision: not null } && broadcast.Status == WhatsAppBroadcastStatus.Scheduled
            && broadcast.WindowStartUtc > nowUtc)
        {
            // Llegó antes de hora porque un reloj está corrido: vuelve a esperar la suya.
            await triggers.ScheduleAtAsync(trigger, broadcast.WindowStartUtc, ct);
            return Looked(broadcastId);
        }
        if (await queue.ReconcileAsync(broadcast, BatchSize, nowUtc, validity, trigger, ct)) return WhatsAppBroadcastStep.Advanced;
        if (trigger is { Closing: true } && !broadcast.IsWindowExpired(nowUtc, validity)) return Looked(broadcastId);
        if (await ReturnStoppedAsync(broadcast, enabled, trigger is { ScheduleRevision: not null }, nowUtc, ct))
        {
            // Los lugares que dejó son de toda la organización, y un aviso dirigido no mira a las demás.
            if (trigger is not null) await triggers.ReviewAsync(ct);
            return WhatsAppBroadcastStep.Advanced;
        }
        // Lo que otra copia tiene reservado no se puede retirar ni sale: vuelve solo a la cola, que deja otro aviso, o lo mira de nuevo el cierre.
        if (trigger is { Closing: true } && nowUtc < broadcast.EffectiveSendUntilUtc + ClosingMargin
            && await broadcasts.HasQueuedAsync(broadcast.Id, ct))
            await triggers.ScheduleAtAsync(trigger, nowUtc + ClosingRetry, ct);
        return Looked(broadcastId);
    }

    /// <summary>
    /// Devuelve a pendiente una tanda de lo que no puede salir; true si devolvió alguno. Lo que se decidió antes del lock se vuelve a mirar bajo
    /// el lock: alguien pudo reanudarla, o su número volver, y entonces no se toca. Una pausada o cancelada queda como está; una que la regla
    /// frena se pausa con lo que la frena ahora, no con lo que la frenaba antes del lock; y de las demás vuelve solo lo que la cola retuvo por
    /// su número: la tanda siguiente lo manda por el que corresponde o, si ninguno la puede mandar, queda en pausa.
    /// </summary>
    private async Task<bool> ReturnStoppedAsync(WhatsAppBroadcast broadcast, bool enabled, bool targeted, DateTime nowUtc, CancellationToken ct)
    {
        var running = enabled && !IsHalted(broadcast.Status);
        var resolution = running ? await channels.ResolveAsync(broadcast.TemplateId, ct) : default;
        var stop = StopOf(resolution);
        // Lo retenido por su número lo encuentra el aviso de la organización. Uno dirigido no recorre la cola de la difusión para buscarlo.
        var onlyHeld = running && stop is null;
        if (onlyHeld && targeted) return false;
        var queued = await broadcasts.ListQueuedAsync(broadcast.Id, null, BatchSize, ct, onlyHeldByNumber: onlyHeld);
        // Lo retenido no tiene otro número por donde salir (la plantilla no está aprobada en su cuenta): se pausa como sin ninguno.
        if (queued.Count > 0 && onlyHeld && resolution.Channel is null) stop = (null, WhatsAppBroadcastPauseReason.ChannelUnavailable);
        var withdrawn = queued.Count == 0 ? 0 : await queue.WithdrawAsync(queued, nowUtc, ct);
        if (withdrawn > 0) broadcast.ClearWindowFull();
        // Con el módulo apagado o la organización suspendida no se pausa: sigue cuando vuelve. Tampoco si lo retenido sale por otro número.
        if (stop is { } current && (withdrawn > 0 || queued.Count == 0)) broadcast.Pause(current.ChannelId, current.Reason, nowUtc);
        else if (withdrawn > 0) broadcast.Reopen();
        return withdrawn > 0;
    }

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "WhatsApp broadcast {BroadcastId} paused: Meta did not return its messaging limit in {FailedRuns} runs in a row.")]
    private static partial void LimitUnavailable(ILogger logger, Guid broadcastId, int failedRuns);

    // Pausada o cancelada: lo que dejó en la cola no sale (la cola lo retiene al mandarlo) y su aviso lo saca.
    private static bool IsHalted(WhatsAppBroadcastStatus status) =>
        status is WhatsAppBroadcastStatus.Paused or WhatsAppBroadcastStatus.Cancelled;

    private sealed record WhatsAppBroadcastPlan(Guid BroadcastId, WhatsAppBroadcastResolution Resolution, WhatsAppBroadcastBudget Budget);
}
