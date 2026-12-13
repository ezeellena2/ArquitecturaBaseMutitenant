using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Messaging;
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
/// alguien toca «Reanudar». Solo si la plantilla dejó de estar aprobada en las cuentas de
/// la organización sus destinatarios quedan como no enviados, con el motivo. Respeta el tope de Meta por 24 horas
/// (<see cref="WhatsAppBroadcastBudgetResolver"/>): lo que no entra sale en otra vuelta; si Meta no lo dice, esa difusión espera
/// y las demás siguen, y tras varias vueltas seguidas se pausa con <c>ChannelUnavailable</c>; un token rechazado marca el número
/// para reconectar y la pausa con <c>ChannelReconnectRequired</c>. Al salir vuelve a mirar el consentimiento: quien ya no acepta
/// promociones no recibe. Con el módulo apagado no encola nada y <see cref="PauseNextAsync"/> saca de la cola todo lo que no
/// salió: la difusión no se pausa, sigue cuando el módulo vuelve.
/// </summary>
internal sealed partial class WhatsAppBroadcastDispatchService(IWhatsAppBroadcastReader reader, IWhatsAppBroadcastRepository broadcasts,
    WhatsAppBroadcastChannelResolver channels, WhatsAppBroadcastBudgetResolver budgets, WhatsAppChannelUsageWriter usage,
    IWhatsAppContactReader contacts, IOutbox outbox, WhatsAppModulePolicy module, IUnitOfWork unitOfWork, TimeProvider clock,
    ILogger<WhatsAppBroadcastDispatchService> logger)
    : IWhatsAppBroadcastDispatchService
{
    internal const int BatchSize = 500;

    public Task<Result<bool>> DispatchNextAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync<bool>(logger, clock, "WhatsAppBroadcastDispatch", async () =>
        {
            if (!await module.IsCurrentEnabledAsync(cancellationToken)) return false;
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            if (await FindNextPlanAsync(nowUtc, cancellationToken) is not { } plan
                || plan.Budget.Kind == WhatsAppBroadcastBudgetKind.Exhausted) return false;
            var dispatched = await unitOfWork.ExecuteInTransactionAsync<Result<bool>>(ct => ApplyAsync(plan, nowUtc, ct),
                CommitPolicy.OnSuccess, cancellationToken);
            if (plan.Budget.Kind == WhatsAppBroadcastBudgetKind.Unavailable && dispatched is { IsSuccess: true, Value: true })
                LimitUnavailable(logger, plan.BroadcastId, WhatsAppBroadcastLimitGuard.FailedRunsBeforePause);
            return dispatched;
        });

    public Task<Result<bool>> PauseNextAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync<bool>(logger, clock, "WhatsAppBroadcastPause", async () =>
        {
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            var enabled = await module.IsCurrentEnabledAsync(cancellationToken);
            var stopped = enabled ? await FindNextStoppedAsync(cancellationToken) : await reader.FindNextQueuedAsync(cancellationToken);
            if (stopped is not { } broadcastId) return false;
            return await unitOfWork.ExecuteInTransactionAsync<Result<bool>>(ct => WithdrawAsync(broadcastId, enabled, nowUtc, ct),
                CommitPolicy.OnSuccess, cancellationToken);
        });

    /// <summary>
    /// Antes de la transacción, la difusión que sale y qué hacer con ella: la regla elige el número y Meta dice cuántos pueden
    /// salir por él. Una cuyo tope Meta no dijo espera a la vuelta siguiente, y sigue la que le sigue (KAN-109).
    /// </summary>
    private async Task<WhatsAppBroadcastPlan?> FindNextPlanAsync(DateTime nowUtc, CancellationToken ct)
    {
        while (await reader.FindNextDueAsync(nowUtc, budgets.Waiting, ct) is { } due)
        {
            var resolution = await channels.ResolveAsync(due.TemplateId, ct);
            var budget = resolution.Channel is { } channel
                ? await budgets.ResolveAsync(due.Id, channel, BatchSize, nowUtc, ct)
                : new WhatsAppBroadcastBudget(WhatsAppBroadcastBudgetKind.Ready, BatchSize);
            if (budget.Kind != WhatsAppBroadcastBudgetKind.Waiting) return new(due.Id, resolution, budget);
        }
        return null;
    }

    private async Task<Result<bool>> ApplyAsync(WhatsAppBroadcastPlan plan, DateTime nowUtc, CancellationToken ct)
    {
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
        if (await broadcasts.GetForUpdateAsync(broadcastId, null, ct) is not { } broadcast || !broadcast.IsDue(nowUtc)) return false;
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
            await EnqueueAsync(broadcast, resolution.Template!, channel, pending, nowUtc, ct);
        else
            foreach (var recipient in pending) recipient.Fail(resolution.Error?.Code ?? WhatsAppErrors.TemplateNotApprovedCode, nowUtc);
        if (!hasMore) broadcast.Finish(nowUtc);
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

    private async Task EnqueueAsync(WhatsAppBroadcast broadcast, WhatsAppTemplateRow template, WhatsAppBroadcastChannelRow channel,
        IReadOnlyList<WhatsAppBroadcastRecipient> pending, DateTime nowUtc, CancellationToken ct)
    {
        var currentSecondStartUtc = WhatsAppFeature.TruncateToSecond(nowUtc);
        var queueWindow = await reader.FindQueueWindowAsync(channel.Id, currentSecondStartUtc, ct);
        var perSecondLimit = WhatsAppFeature.MessagesPerSecond(queueWindow.Coexistence);
        var slotSecondUtc = queueWindow.TailAtUtc is { } tail ? WhatsAppFeature.TruncateToSecond(tail) : currentSecondStartUtc;
        var countInSlot = queueWindow.TailAtUtc is null ? 0 : queueWindow.TailCount;
        var consents = await contacts.ListConsentsAsync([.. pending.Select(recipient => recipient.CustomerId)], ct);
        var validity = await channels.BroadcastValidityAsync(ct);
        foreach (var recipient in pending)
        {
            if (!consents.TryGetValue(recipient.CustomerId, out var consent) || consent != WhatsAppConsent.Accepted)
            {
                recipient.MarkUnsubscribed(nowUtc);
                continue;
            }
            if (countInSlot >= perSecondLimit)
            {
                slotSecondUtc = slotSecondUtc.AddSeconds(1);
                countInSlot = 0;
            }
            var notBeforeUtc = slotSecondUtc <= currentSecondStartUtc ? nowUtc : slotSecondUtc;
            var discardAfterUtc = OutboxValidityPeriods.ComputeDeadlineUtc(nowUtc, validity, notBeforeUtc);
            // Lleva la organización: la cola no lo manda mientras su módulo esté apagado o su canal bloqueado.
            var message = new WhatsAppOutboundMessage(channel.PhoneNumberId, recipient.WaId, template.MetaName, template.MetaLanguage,
                broadcast.Variables, ChannelId: channel.Id,
                QuickReplyPayload: template.HasUnsubscribeButton ? BotButtons.Unsubscribe : null, BroadcastOrganizationId: broadcast.TenantId,
                BroadcastId: broadcast.Id);
            recipient.MarkSent(outbox.Enqueue("whatsapp", JsonSerializer.Serialize(message),
                options: message.QueueOptions(OutboxPriority.Notice, discardAfterUtc, notBeforeUtc)), nowUtc);
            countInSlot++;
        }
    }

    /// <summary>
    /// La primera difusión con cola que no tiene que salir: pausada o cancelada (KAN-54), o frenada por la regla de envío. Con
    /// todos los números sanos y sin pausadas ni canceladas con cola no hay ninguna, y no recorre la cola (KAN-42).
    /// </summary>
    private async Task<Guid?> FindNextStoppedAsync(CancellationToken ct)
    {
        if (await channels.AllConnectedAsync(ct) && !await reader.AnyStoppedAsync(ct)) return null;
        var resolutions = new Dictionary<Guid, WhatsAppBroadcastResolution>();
        foreach (var queued in await reader.ListQueuedAsync(ct))
        {
            if (IsHalted(queued.Status)) return queued.BroadcastId;
            if (!resolutions.TryGetValue(queued.TemplateId, out var resolution))
                resolutions[queued.TemplateId] = resolution = await channels.ResolveAsync(queued.TemplateId, ct);
            if (StopOf(resolution) is not null) return queued.BroadcastId;
        }
        return null;
    }

    /// <summary>
    /// Saca de la cola una tanda de la difusión. Lo que se decidió antes del lock se vuelve a mirar bajo el lock: alguien pudo
    /// reanudarla, o su número volver, y entonces no se toca. Una pausada o cancelada queda como está; una que la regla frena se
    /// pausa con lo que la frena ahora, no con lo que la frenaba antes del lock.
    /// </summary>
    private async Task<Result<bool>> WithdrawAsync(Guid broadcastId, bool enabled, DateTime nowUtc, CancellationToken ct)
    {
        // El lock de la difusión no deja que una tanda la dé por enviada mientras le devuelve destinatarios.
        if (await broadcasts.GetForUpdateAsync(broadcastId, null, ct) is not { } broadcast) return false;
        var halted = IsHalted(broadcast.Status);
        var stop = enabled && !halted ? StopOf(await channels.ResolveAsync(broadcast.TemplateId, ct)) : null;
        if (enabled && !halted && stop is null) return false;
        var queued = await broadcasts.ListQueuedAsync(broadcast.Id, null, BatchSize, ct);
        if (queued.Count == 0)
        {
            if (stop is { } idle) broadcast.Pause(idle.ChannelId, idle.Reason, nowUtc);
            return false;
        }
        var withdrawn = await outbox.WithdrawAsync([.. queued.Select(recipient => recipient.OutboxMessageId!.Value)], ct);
        foreach (var recipient in queued)
            if (withdrawn.Contains(recipient.OutboxMessageId!.Value)) recipient.ReturnToPending(nowUtc);
        if (withdrawn.Count > 0)
        {
            // Con el módulo apagado la difusión no se pausa: vuelve a salir cuando se prenda.
            if (!enabled) broadcast.Reopen();
            else if (stop is { } current) broadcast.Pause(current.ChannelId, current.Reason, nowUtc);
        }
        // Lo que otra copia está reservando no sale (la cola lo posterga) y vuelve en la próxima vuelta.
        return withdrawn.Count > 0 && queued.Count == BatchSize;
    }

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "WhatsApp broadcast {BroadcastId} paused: Meta did not return its messaging limit in {FailedRuns} runs in a row.")]
    private static partial void LimitUnavailable(ILogger logger, Guid broadcastId, int failedRuns);

    // Pausada o cancelada: lo que dejó en la cola no sale (la cola lo retiene al mandarlo) y la vuelta lo saca.
    private static bool IsHalted(WhatsAppBroadcastStatus status) =>
        status is WhatsAppBroadcastStatus.Paused or WhatsAppBroadcastStatus.Cancelled;

    private sealed record WhatsAppBroadcastPlan(Guid BroadcastId, WhatsAppBroadcastResolution Resolution, WhatsAppBroadcastBudget Budget);
}
