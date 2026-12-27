using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>
/// Las difusiones con sus resultados. El estado de un destinatario que salió se lee del envío: fallido si el outbox no lo
/// pudo mandar; si no, lo último que informó Meta en la fila «accepted» (enviado, entregado, leído o fallido). Mientras Meta no
/// avise nada, lo que la cola dejó «Sin confirmar» se lee así (decisión 255): no cuenta como enviado ni como «No llegó».
/// </summary>
internal sealed class WhatsAppBroadcastReader(ApplicationDbContext context, ITenantContext tenant,
    IOutboxValidityPolicy validity, TimeProvider clock) : IWhatsAppBroadcastReader
{
    // Las columnas con un dato de la tabla de difusiones (264). Entregados y leídos se cuentan como en la fila y, antes de salir,
    // están vacíos (la raya), al final; la fecha es la de la fila (cuándo salió, si no para cuándo está), y la de alta mientras
    // no tiene ninguna, el orden de siempre.
    private static readonly SortMap<BroadcastSortRow> Sort = new()
    {
        ["name"] = row => row.Broadcast.Name,
        ["template"] = row => row.Broadcast.TemplateName,
        ["recipients"] = row => row.Broadcast.Recipients,
        ["status"] = row => row.Status,
        ["delivered"] = row => row.Delivered,
        ["read"] = row => row.Read,
        ["date"] = row => row.Broadcast.SentAtUtc ?? row.Broadcast.ScheduledAtUtc ?? row.Broadcast.CreatedAtUtc,
    };

    private static readonly SortDescriptor DefaultSort = new("date", Descending: true);

    // Los destinatarios de una difusión, por las columnas de su tabla; el estado por su circuito.
    private static readonly SortMap<RecipientProjection> RecipientSort = new()
    {
        ["contact"] = recipient => recipient.ContactName,
        ["number"] = recipient => recipient.WaId,
        ["status"] = recipient => recipient.Status,
        ["changedAtUtc"] = recipient => recipient.ChangedAtUtc,
    };

    private static readonly SortDescriptor DefaultRecipientSort = new("changedAtUtc", Descending: true);

    // Las difusiones de la ficha de un contacto, por las columnas de su tabla; la fecha es la de la fila (cuándo le salió) y el
    // estado, el de su destinatario, por su circuito. Sin orden pedido, la más nueva primero.
    private static readonly SortMap<ContactBroadcastRow> ContactBroadcastSort = new()
    {
        ["name"] = row => row.Name,
        ["sentAtUtc"] = row => row.SentAtUtc,
        ["status"] = row => row.Status,
    };

    private static readonly SortDescriptor DefaultContactBroadcastSort = new("sentAtUtc", Descending: true);

    public async Task<WhatsAppBroadcastListResponse> ListWithCountsAsync(WhatsAppBroadcastListRequest request, CancellationToken ct)
    {
        var period = await validity.ForAsync(OutboxValidityCategory.Broadcasts, ct);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var rows = BroadcastRows(nowUtc, period);
        var totals = await rows
            .Where(row => row.Broadcast.Status == WhatsAppBroadcastStatus.Scheduled || row.Broadcast.Status == WhatsAppBroadcastStatus.Sending
                || row.Broadcast.Status == WhatsAppBroadcastStatus.Paused)
            .GroupBy(row => row.Status)
            .Select(group => new { Status = group.Key, Total = group.Count() })
            .ToDictionaryAsync(row => row.Status, row => row.Total, ct);
        var page = await PageAsync(rows, request, nowUtc, period, ct);
        return new WhatsAppBroadcastListResponse(page, totals.GetValueOrDefault(WhatsAppBroadcastStatus.Scheduled),
            totals.GetValueOrDefault(WhatsAppBroadcastStatus.Paused));
    }

    public async Task<PagedResult<WhatsAppBroadcastResponse>> ListAsync(WhatsAppBroadcastListRequest request, CancellationToken ct)
    {
        var period = await validity.ForAsync(OutboxValidityCategory.Broadcasts, ct);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        return await PageAsync(BroadcastRows(nowUtc, period), request, nowUtc, period, ct);
    }

    // La señal de cierre puede demorarse. El filtro, el orden y los totales siguen la misma ventana que el detalle.
    private IQueryable<BroadcastSortRow> BroadcastRows(DateTime nowUtc, TimeSpan period)
    {
        var cutoffUtc = nowUtc - period;
        var recipients = Recipients();
        return from broadcast in Broadcasts()
               let hasResults = broadcast.Status == WhatsAppBroadcastStatus.Sent || broadcast.Status == WhatsAppBroadcastStatus.Sending
                   || broadcast.Status == WhatsAppBroadcastStatus.Paused
                   || broadcast.Status == WhatsAppBroadcastStatus.Cancelled && broadcast.StartedAtUtc != null
               select new BroadcastSortRow
               {
                   Broadcast = broadcast,
                   Status = (broadcast.Status == WhatsAppBroadcastStatus.Scheduled || broadcast.Status == WhatsAppBroadcastStatus.Sending)
                       && (broadcast.EffectiveSendUntilUtc <= nowUtc || broadcast.SendUntilUtc <= nowUtc
                           || (broadcast.WindowStartUtc ?? broadcast.ScheduledAtUtc ?? broadcast.CreatedAtUtc) <= cutoffUtc)
                       && context.Set<WhatsAppBroadcastRecipient>().Any(recipient => recipient.TenantId == broadcast.TenantId
                           && recipient.BroadcastId == broadcast.Id && (recipient.Status == WhatsAppRecipientStatus.Pending
                               || recipient.Status == WhatsAppRecipientStatus.Queued))
                       ? WhatsAppBroadcastStatus.Paused : broadcast.Status,
                   Delivered = hasResults
                       ? recipients.Count(recipient => recipient.BroadcastId == broadcast.Id && (recipient.Status == WhatsAppRecipientStatus.Delivered
                           || recipient.Status == WhatsAppRecipientStatus.Read || recipient.Status == WhatsAppRecipientStatus.Replied)) : null,
                   Read = hasResults
                       ? recipients.Count(recipient => recipient.BroadcastId == broadcast.Id
                           && (recipient.Status == WhatsAppRecipientStatus.Read || recipient.Status == WhatsAppRecipientStatus.Replied)) : null,
               };
    }

    private async Task<PagedResult<WhatsAppBroadcastResponse>> PageAsync(IQueryable<BroadcastSortRow> rows,
        WhatsAppBroadcastListRequest request, DateTime nowUtc, TimeSpan period, CancellationToken ct)
    {
        if (request.Status is { } status) rows = rows.Where(row => row.Status == status);
        var page = await rows.ApplySearch(request.Search, row => row.Broadcast.Name)
            .ApplySort(SortDescriptor.Parse(request.Sort), Sort, DefaultSort, row => row.Broadcast.Id)
            .Select(row => row.Broadcast)
            .ToPagedResultAsync(request, ct);
        return page.WithItems(await ResponsesAsync(page.Items, nowUtc, period, ct));
    }

    public async Task<WhatsAppBroadcastResponse?> FindAsync(Guid id, CancellationToken ct)
    {
        if (await Broadcasts().SingleOrDefaultAsync(broadcast => broadcast.Id == id, ct) is not { } broadcast) return null;
        var period = await validity.ForAsync(OutboxValidityCategory.Broadcasts, ct);
        return (await ResponsesAsync([broadcast], clock.GetUtcNow().UtcDateTime, period, ct))[0];
    }

    public async Task<PagedResult<WhatsAppRecipientResponse>> ListRecipientsAsync(Guid broadcastId, WhatsAppBroadcastDetailRequest request, CancellationToken ct)
    {
        var recipients = Recipients().Where(recipient => recipient.BroadcastId == broadcastId);
        if (request.Status is { } status) recipients = recipients.Where(recipient => recipient.Status == status);
        var page = await recipients.ApplySearch(request.Search, recipient => recipient.ContactName, recipient => recipient.WaId)
            .ApplySort(SortDescriptor.Parse(request.Sort), RecipientSort, DefaultRecipientSort, recipient => recipient.Id)
            .ToPagedResultAsync(request, ct);
        return page.Map(recipient => new WhatsAppRecipientResponse(recipient.ContactId,
            recipient.ContactName, recipient.WaId, recipient.Status, recipient.FailureReason, recipient.ChangedAtUtc));
    }

    public Task<PagedResult<WhatsAppContactBroadcastResponse>> ListForContactAsync(Guid contactId, WhatsAppContactBroadcastListRequest request,
        CancellationToken ct) =>
        (from recipient in Recipients().Where(recipient => recipient.ContactId == contactId && recipient.Status != WhatsAppRecipientStatus.Pending)
         join broadcast in Broadcasts() on recipient.BroadcastId equals broadcast.Id
         select new ContactBroadcastRow
         {
             Id = recipient.Id,
             BroadcastId = broadcast.Id,
             Name = broadcast.Name,
             SentAtUtc = recipient.SentAtUtc ?? recipient.ChangedAtUtc,
             Status = recipient.Status,
         })
        .ApplySort(SortDescriptor.Parse(request.Sort), ContactBroadcastSort, DefaultContactBroadcastSort, row => row.Id)
        .Select(row => new WhatsAppContactBroadcastResponse(row.BroadcastId, row.Name, row.SentAtUtc, row.Status))
        .ToPagedResultAsync(request, ct);

    // El outbox puede estar vencido y sin próximo intento. La cola de salida ya no lo ve, pero falta asentar el resultado.
    public Task<Guid?> FindExpiredQueuedAsync(DateTime nowUtc, IReadOnlyCollection<Guid> skipped, CancellationToken ct)
    {
        Guid[] skippedIds = [.. skipped];
        var tenantId = tenant.RequiredTenantId;
        var available = from recipient in context.Set<WhatsAppBroadcastRecipient>().AsNoTracking()
                        join message in context.OutboxMessages.AsNoTracking() on recipient.OutboxMessageId equals (Guid?)message.Id
                        where recipient.TenantId == tenantId && recipient.Status == WhatsAppRecipientStatus.Queued
                            && message.TenantId == tenantId && message.Channel == "whatsapp" && message.Priority == OutboxPriority.Notice
                            && message.LeaseId == null
                        select recipient;
        return Broadcasts().Where(b => (b.Status == WhatsAppBroadcastStatus.Sending || b.Status == WhatsAppBroadcastStatus.Paused)
                && b.EffectiveSendUntilUtc <= nowUtc && !skippedIds.Contains(b.Id)
                && available.Any(r => r.BroadcastId == b.Id && r.ScheduleRevision == b.ScheduleRevision))
            .OrderBy(b => b.EffectiveSendUntilUtc).ThenBy(b => b.Id).Select(b => (Guid?)b.Id).FirstOrDefaultAsync(ct);
    }

    public Task<bool> IsStoppedAsync(Guid id, CancellationToken ct) =>
        Broadcasts().AnyAsync(broadcast => broadcast.Id == id
            && (broadcast.Status == WhatsAppBroadcastStatus.Paused || broadcast.Status == WhatsAppBroadcastStatus.Cancelled), ct);

    public async Task<WhatsAppDueBroadcast?> FindNextDueAsync(DateTime nowUtc, IReadOnlyCollection<Guid> skipped, CancellationToken ct,
        Guid? broadcastId = null)
    {
        Guid[] skippedIds = [.. skipped];
        // El plazo se mira con la vigencia de hoy, que Plataforma pudo acortar, igual que WhatsAppBroadcast.IsWindowExpired.
        var cutoffUtc = nowUtc - await validity.ForAsync(OutboxValidityCategory.Broadcasts, ct);
        return await (from broadcast in Broadcasts()
                      let ended = broadcast.EffectiveSendUntilUtc != null && broadcast.EffectiveSendUntilUtc <= nowUtc
                          || (broadcast.WindowStartUtc ?? broadcast.ScheduledAtUtc ?? broadcast.CreatedAtUtc) <= cutoffUtc
                      where (broadcastId == null || broadcast.Id == broadcastId) && !skippedIds.Contains(broadcast.Id)
                          && (broadcast.Status == WhatsAppBroadcastStatus.Sending || broadcast.Status == WhatsAppBroadcastStatus.Scheduled
                              && (broadcast.ScheduledAtUtc == null || broadcast.ScheduledAtUtc <= nowUtc))
                          && (!broadcast.WindowFull || ended)
                          && context.Set<WhatsAppBroadcastRecipient>().Any(recipient => recipient.TenantId == broadcast.TenantId
                              && recipient.BroadcastId == broadcast.Id && recipient.Status == WhatsAppRecipientStatus.Pending)
                      orderby ended descending, broadcast.StartedAtUtc ?? broadcast.ScheduledAtUtc ?? broadcast.CreatedAtUtc, broadcast.Id
                      select new WhatsAppDueBroadcast(broadcast.Id, broadcast.TemplateId, EF.Property<List<string>>(broadcast, "_variables"), ended))
            .FirstOrDefaultAsync(ct);
    }

    // La difusión del mensaje que sale primero, en el orden de IX_OutboxMessages_Rotation: la lectura recorre la cola de la
    // organización y para en el primero que es de un destinatario, sin pasar por el historial de destinatarios (KAN-42).
    public Task<Guid?> FindNextQueuedAsync(IReadOnlyCollection<Guid> skipped, CancellationToken ct)
    {
        Guid[] skippedIds = [.. skipped];
        var tenantId = tenant.RequiredTenantId;
        return (from message in QueuedOutbox(tenantId)
                join recipient in SentRecipients(tenantId).Where(recipient => !skippedIds.Contains(recipient.BroadcastId))
                    on (Guid?)message.Id equals recipient.OutboxMessageId
                orderby message.NextAttemptAtUtc, message.Id
                select (Guid?)recipient.BroadcastId)
            .FirstOrDefaultAsync(ct);
    }

    // Los destinatarios con su mensaje todavía en la cola de la organización y sin reservar: entra por el índice de la rotación
    // (prioridad y organización), así no recorre la cola de las demás organizaciones.
    public async Task<IReadOnlyList<WhatsAppQueuedBroadcastRow>> ListQueuedAsync(CancellationToken ct, bool onlyStopped = false)
    {
        var tenantId = tenant.RequiredTenantId;
        var queued = from message in QueuedOutbox(tenantId)
                     join recipient in SentRecipients(tenantId) on (Guid?)message.Id equals recipient.OutboxMessageId
                     join broadcast in Broadcasts() on recipient.BroadcastId equals broadcast.Id
                     select new
                     {
                         broadcast.Id,
                         broadcast.TemplateId,
                         broadcast.Status,
                         Held = message.LastErrorCode != null && message.LastErrorCode == WhatsAppBroadcastPermit.ChannelBlocked,
                     };
        // Dos búsquedas y no un «o»: lo retenido se filtra en la propia cola, sin unir cada mensaje con su destinatario.
        if (onlyStopped)
            queued = queued.Where(row => row.Held).Union(queued.Where(row => row.Status == WhatsAppBroadcastStatus.Paused
                || row.Status == WhatsAppBroadcastStatus.Cancelled));
        return await queued.Distinct()
            .OrderBy(row => row.Id).ThenBy(row => row.Held)
            .Select(row => new WhatsAppQueuedBroadcastRow(row.Id, row.TemplateId, row.Status, row.Held))
            .ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<WhatsAppBroadcastChannelRow>> ListSendingChannelsAsync(CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return await context.Set<WhatsAppChannel>().AsNoTracking()
            .Where(channel => channel.OrganizationId == tenantId && channel.Status != WhatsAppNumberStatus.Disconnected)
            .OrderBy(channel => channel.ConnectedAtUtc).ThenBy(channel => channel.Id)
            .Select(channel => new WhatsAppBroadcastChannelRow(channel.Id, channel.PhoneNumberId, channel.DisplayNumber, channel.Status,
                channel.RestrictedUntilUtc, channel.IsPermanentlyRestricted, channel.EncryptedToken))
            .ToArrayAsync(ct);
    }

    private IQueryable<OutboxMessage> QueuedOutbox(Guid tenantId) =>
        StillToGoBroadcastOutbox(tenantId).Where(message => message.NextAttemptAtUtc != null && message.LeaseId == null);

    private IQueryable<WhatsAppBroadcastRecipient> SentRecipients(Guid tenantId) =>
        context.Set<WhatsAppBroadcastRecipient>().AsNoTracking()
            .Where(recipient => recipient.TenantId == tenantId
                && (recipient.Status == WhatsAppRecipientStatus.Queued || recipient.QueuedAtUtc == null
                    && (recipient.Status == WhatsAppRecipientStatus.Sent || recipient.Status == WhatsAppRecipientStatus.Replied)));

    public Task<int> CountContactsSentSinceAsync(DateTime sinceUtc, CancellationToken ct) =>
        PlacesTaken(sinceUtc).Select(recipient => recipient.CustomerId).Distinct().CountAsync(ct);

    // Un contacto suelta su lugar 24 horas después de la última vez que lo tomó.
    public Task<DateTime?> FindPlaceReleaseAsync(DateTime sinceUtc, int excess, CancellationToken ct) =>
        PlacesTaken(sinceUtc)
            .GroupBy(recipient => recipient.CustomerId)
            .Select(places => places.Max(recipient => recipient.QueuedAtUtc == null || recipient.SentAtUtc > recipient.QueuedAtUtc
                ? recipient.SentAtUtc : recipient.QueuedAtUtc))
            .OrderBy(takenAtUtc => takenAtUtc).Skip(excess).FirstOrDefaultAsync(ct);

    private IQueryable<WhatsAppBroadcastRecipient> PlacesTaken(DateTime sinceUtc)
    {
        var tenantId = tenant.RequiredTenantId;
        return context.Set<WhatsAppBroadcastRecipient>().AsNoTracking()
            .Where(recipient => recipient.TenantId == tenantId
                && (recipient.SentAtUtc >= sinceUtc || recipient.QueuedAtUtc >= sinceUtc));
    }

    public async Task<IReadOnlyList<WhatsAppOpenBroadcastRow>> ListOpenAsync(CancellationToken ct)
    {
        var period = await validity.ForAsync(OutboxValidityCategory.Broadcasts, ct);
        var open = await Broadcasts()
            .Where(broadcast => broadcast.Status == WhatsAppBroadcastStatus.Scheduled || broadcast.Status == WhatsAppBroadcastStatus.Sending
                || broadcast.Status == WhatsAppBroadcastStatus.Paused && broadcast.PausedReason != WhatsAppBroadcastPauseReason.WindowExpired)
            .OrderBy(broadcast => broadcast.Id)
            .Select(broadcast => new
            {
                broadcast.Id,
                broadcast.ScheduleRevision,
                StartUtc = broadcast.WindowStartUtc ?? broadcast.ScheduledAtUtc ?? broadcast.CreatedAtUtc,
                broadcast.EffectiveSendUntilUtc,
            })
            .ToArrayAsync(ct);
        return
        [
            .. open.Select(row => new WhatsAppOpenBroadcastRow(row.Id, row.ScheduleRevision, row.StartUtc,
                row.EffectiveSendUntilUtc is { } until && until < row.StartUtc + period ? until : row.StartUtc + period)),
        ];
    }

    public async Task<WhatsAppBroadcastQueueRow> FindQueueWindowAsync(Guid channelId, DateTime fromSecondUtc, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var coexistence = await context.Set<WhatsAppChannel>().AsNoTracking()
            .Where(channel => channel.Id == channelId && channel.OrganizationId == tenantId)
            .Select(channel => channel.Coexistence)
            .SingleOrDefaultAsync(ct);
        var queued = PendingBroadcastOutbox(tenantId);
        var tailAtUtc = await queued
            .Where(message => message.NextAttemptAtUtc >= fromSecondUtc)
            .OrderByDescending(message => message.NextAttemptAtUtc)
            .Select(message => message.NextAttemptAtUtc)
            .FirstOrDefaultAsync(ct);
        if (tailAtUtc is not { } tail) return new WhatsAppBroadcastQueueRow(coexistence, null, 0);
        var tailSecondStartUtc = WhatsAppFeature.TruncateToSecond(tail);
        var tailSecondEndUtc = tailSecondStartUtc.AddSeconds(1);
        var tailCount = await queued
            .CountAsync(message => message.NextAttemptAtUtc >= tailSecondStartUtc && message.NextAttemptAtUtc < tailSecondEndUtc, ct);
        return new WhatsAppBroadcastQueueRow(coexistence, tailSecondStartUtc, tailCount);
    }

    // Solo lo que encoló una difusión (tiene su destinatario): las invitaciones y los avisos de la cuenta van por el mismo canal y
    // la misma prioridad, y no ocupan los segundos de las difusiones.
    private IQueryable<OutboxMessage> PendingBroadcastOutbox(Guid tenantId) =>
        StillToGoBroadcastOutbox(tenantId)
            .Where(message => context.Set<WhatsAppBroadcastRecipient>().Any(recipient => recipient.TenantId == tenantId
                && recipient.OutboxMessageId == message.Id));

    // Lo que todavía sale por WhatsApp con la prioridad de las difusiones, de una organización: las columnas y el filtro de
    // IX_OutboxMessages_Rotation.
    private IQueryable<OutboxMessage> StillToGoBroadcastOutbox(Guid tenantId) =>
        context.OutboxMessages.AsNoTracking()
            .Where(message => message.Priority == OutboxPriority.Notice
                && message.TenantId == tenantId
                && message.Channel == "whatsapp"
                && (message.Status == OutboxStatus.Pending || message.Status == OutboxStatus.Failed));

    private async Task<IReadOnlyList<WhatsAppBroadcastResponse>> ResponsesAsync(IReadOnlyList<WhatsAppBroadcast> broadcasts,
        DateTime nowUtc, TimeSpan period, CancellationToken ct)
    {
        if (broadcasts.Count == 0) return [];
        var ids = broadcasts.Select(broadcast => broadcast.Id).ToArray();
        var counts = (await Recipients().Where(recipient => ids.Contains(recipient.BroadcastId))
                .GroupBy(recipient => new { recipient.BroadcastId, recipient.Status })
                .Select(group => new { group.Key.BroadcastId, group.Key.Status, Count = group.Count(), Eligible = group.Count(row => row.Eligible) })
                .ToArrayAsync(ct))
            .ToLookup(row => row.BroadcastId);

        // Lo guardado de la pausa: el motivo, el número que la frenó y desde cuándo. Si se puede reanudar, y qué número y plazo
        // la frenan hoy, lo arma el servicio con la misma regla que la reanuda.
        var pausedChannelIds = broadcasts.Where(broadcast => broadcast.Status == WhatsAppBroadcastStatus.Paused)
            .Select(broadcast => broadcast.PausedChannelId).OfType<Guid>().Distinct().ToArray();
        var pausedNumbers = pausedChannelIds.Length == 0
            ? []
            : await context.Set<WhatsAppChannel>().AsNoTracking()
                .Where(channel => pausedChannelIds.Contains(channel.Id))
                .ToDictionaryAsync(channel => channel.Id, channel => channel.DisplayNumber, ct);

        return [.. broadcasts.Select(broadcast =>
        {
            var byStatus = counts[broadcast.Id].ToDictionary(row => row.Status, row => row.Count);
            int Count(params WhatsAppRecipientStatus[] statuses) => statuses.Sum(status => byStatus.GetValueOrDefault(status));
            // Solo lo que salió: el salteado por no aceptar, el que no llegó y el «Sin confirmar» van en su contador, así cada
            // destinatario cuenta una vez y los que faltan son los que quedan sin contar.
            var sent = Count(WhatsAppRecipientStatus.Sent, WhatsAppRecipientStatus.Delivered, WhatsAppRecipientStatus.Read,
                WhatsAppRecipientStatus.Replied);
            var pending = Count(WhatsAppRecipientStatus.Pending);
            var queued = Count(WhatsAppRecipientStatus.Queued);
            // La vista anticipa el cierre aunque la señal de vencimiento llegue tarde. Las filas no se rastrean.
            if ((broadcast.Status == WhatsAppBroadcastStatus.Paused || pending > 0 || queued > 0) && broadcast.IsWindowExpired(nowUtc, period))
            {
                broadcast.TightenWindow(period);
                broadcast.ExpireWindow(nowUtc);
            }
            return new WhatsAppBroadcastResponse(broadcast.Id, broadcast.Name, new WhatsAppReferenceResponse(broadcast.TemplateId, broadcast.TemplateName),
                [.. broadcast.Variables], new WhatsAppAudienceResponse(broadcast.AudienceKind, broadcast.AudienceTag), broadcast.Recipients, broadcast.Status,
                broadcast.ScheduledAtUtc, broadcast.SentAtUtc,
                Count(WhatsAppRecipientStatus.Delivered, WhatsAppRecipientStatus.Read, WhatsAppRecipientStatus.Replied),
                Count(WhatsAppRecipientStatus.Read, WhatsAppRecipientStatus.Replied), Count(WhatsAppRecipientStatus.Replied),
                Count(WhatsAppRecipientStatus.Unsubscribed), Count(WhatsAppRecipientStatus.Failed), Count(WhatsAppRecipientStatus.Uncertain),
                broadcast.EstimatedCost, broadcast.Version, sent, broadcast.Status == WhatsAppBroadcastStatus.Paused
                    ? new WhatsAppBroadcastPauseResponse(broadcast.PausedReason ?? WhatsAppBroadcastPauseReason.ChannelUnavailable,
                        broadcast.PausedChannelId is { } channelId ? pausedNumbers.GetValueOrDefault(channelId) : null, CanResume: false,
                        PausedAtUtc: broadcast.PausedAtUtc)
                    : null, broadcast.SendUntilUtc, broadcast.EffectiveDeadlineUtc(period), (int)period.TotalHours,
                broadcast.ScheduleRevision, CanReschedule: broadcast.PausedReason == WhatsAppBroadcastPauseReason.WindowExpired
                    && queued == 0 && counts[broadcast.Id].Any(row => row.Eligible > 0), Pending: pending, Queued: queued);
        })];
    }

    private IQueryable<WhatsAppBroadcast> Broadcasts()
    {
        var tenantId = tenant.RequiredTenantId;
        return context.Set<WhatsAppBroadcast>().AsNoTracking().Where(broadcast => broadcast.TenantId == tenantId);
    }

    // En estos estados la fecha procede del destinatario. Un webhook tardío no debe desplazarla.
    private static readonly WhatsAppRecipientStatus[] PreserveRecipientTime =
    [
        WhatsAppRecipientStatus.Replied, WhatsAppRecipientStatus.Unsubscribed, WhatsAppRecipientStatus.Failed,
        WhatsAppRecipientStatus.Pending, WhatsAppRecipientStatus.Read,
    ];

    private IQueryable<RecipientDelivery> RecipientDeliveries()
    {
        var tenantId = tenant.RequiredTenantId;
        return from recipient in context.Set<WhatsAppBroadcastRecipient>().AsNoTracking().Where(recipient => recipient.TenantId == tenantId)
               from outbox in context.OutboxMessages.AsNoTracking().Where(outbox => outbox.Id == recipient.OutboxMessageId).DefaultIfEmpty()
               from accepted in context.Set<WhatsAppMessage>().AsNoTracking()
                   .Where(accepted => accepted.EventType == "accepted" && accepted.OutboxMessageId == recipient.OutboxMessageId).DefaultIfEmpty()
               from customer in context.Set<WhatsAppCustomer>().AsNoTracking()
                   .Where(customer => customer.TenantId == tenantId && customer.Id == recipient.CustomerId).DefaultIfEmpty()
                   // Hasta que el observador devuelva el vencido a pendiente, sigue reservado en la revisión anterior.
                   // Permitir reprogramar en ese intervalo impediría recuperar a ese destinatario.
               let settlingExpiry = outbox != null && outbox.Status == OutboxStatus.Failed && outbox.LastErrorCode == OutboxMessage.ExpiredCode
                   && (recipient.Status == WhatsAppRecipientStatus.Queued || recipient.Status == WhatsAppRecipientStatus.Sent && recipient.QueuedAtUtc == null)
               let waiting = settlingExpiry || outbox != null && (outbox.Status == OutboxStatus.Pending
                   || outbox.Status == OutboxStatus.Failed && outbox.NextAttemptAtUtc != null)
               let failed = !settlingExpiry && outbox != null && (outbox.Status == OutboxStatus.Cancelled
                   || outbox.Status == OutboxStatus.Failed && outbox.NextAttemptAtUtc == null)
               select new RecipientDelivery
               {
                   Recipient = recipient,
                   Accepted = accepted,
                   ContactName = customer == null ? null : customer.Name,
                   Eligible = recipient.Status == WhatsAppRecipientStatus.Pending && customer != null && customer.Consent == WhatsAppConsent.Accepted,
                   HasOutbox = outbox != null,
                   Waiting = waiting,
                   Failed = failed,
                   Uncertain = outbox != null && outbox.Status == OutboxStatus.Uncertain,
                   FailureReason = recipient.FailureReason ?? (failed ? outbox!.LastErrorCode : null),
                   SentAtUtc = accepted == null && outbox != null && outbox.Status != OutboxStatus.Sent
                       ? null : recipient.SentAtUtc,
               };
    }

    private static readonly WhatsAppRecipientStatus[] Unsent =
        [WhatsAppRecipientStatus.Unsubscribed, WhatsAppRecipientStatus.Failed, WhatsAppRecipientStatus.Pending];

    private IQueryable<RecipientProjection> Recipients() =>
        from delivery in RecipientDeliveries()
        let recipient = delivery.Recipient
        let accepted = delivery.Accepted
        select new RecipientProjection
        {
            Id = recipient.Id,
            BroadcastId = recipient.BroadcastId,
            ContactId = recipient.CustomerId,
            ContactName = delivery.ContactName,
            WaId = recipient.WaId,
            Eligible = delivery.Eligible,
            Status = Unsent.Contains(recipient.Status) ? recipient.Status
                : accepted == null && delivery.Waiting
                    ? WhatsAppRecipientStatus.Queued
                : accepted == null && delivery.Uncertain
                    ? WhatsAppRecipientStatus.Uncertain
                : recipient.Status == WhatsAppRecipientStatus.Replied ? WhatsAppRecipientStatus.Replied
                : recipient.Status == WhatsAppRecipientStatus.Read
                    || (accepted != null && accepted.Status == WhatsAppMessageStatus.Read) ? WhatsAppRecipientStatus.Read
                : recipient.Status == WhatsAppRecipientStatus.Delivered
                    || (accepted != null && accepted.Status == WhatsAppMessageStatus.Delivered) ? WhatsAppRecipientStatus.Delivered
                : (accepted != null && accepted.Status == WhatsAppMessageStatus.Failed) || delivery.Failed
                    ? WhatsAppRecipientStatus.Failed
                : accepted == null && (recipient.Status == WhatsAppRecipientStatus.Uncertain
                    || recipient.Status == WhatsAppRecipientStatus.Queued && !delivery.HasOutbox) ? WhatsAppRecipientStatus.Uncertain
                : WhatsAppRecipientStatus.Sent,
            FailureReason = delivery.FailureReason,
            ChangedAtUtc = !PreserveRecipientTime.Contains(recipient.Status)
                && accepted != null && accepted.OccurredAtUtc > recipient.ChangedAtUtc
                ? accepted.OccurredAtUtc : recipient.ChangedAtUtc,
            SentAtUtc = delivery.SentAtUtc,
        };

    private sealed class RecipientDelivery
    {
        public WhatsAppBroadcastRecipient Recipient { get; init; } = null!;
        public WhatsAppMessage? Accepted { get; init; }
        public string? ContactName { get; init; }
        public bool Eligible { get; init; }
        public bool HasOutbox { get; init; }
        public bool Waiting { get; init; }
        public bool Failed { get; init; }
        public bool Uncertain { get; init; }
        public string? FailureReason { get; init; }
        public DateTime? SentAtUtc { get; init; }
    }

    private sealed class BroadcastSortRow
    {
        public WhatsAppBroadcast Broadcast { get; init; } = null!;
        public WhatsAppBroadcastStatus Status { get; init; }
        public int? Delivered { get; init; }
        public int? Read { get; init; }
    }

    private sealed class ContactBroadcastRow
    {
        public Guid Id { get; init; }
        public Guid BroadcastId { get; init; }
        public string Name { get; init; } = string.Empty;
        public DateTime SentAtUtc { get; init; }
        public WhatsAppRecipientStatus Status { get; init; }
    }

    private sealed class RecipientProjection
    {
        public Guid Id { get; init; }
        public Guid BroadcastId { get; init; }
        public Guid ContactId { get; init; }
        public string? ContactName { get; init; }
        public string WaId { get; init; } = string.Empty;
        public bool Eligible { get; init; }
        public WhatsAppRecipientStatus Status { get; init; }
        public string? FailureReason { get; init; }
        public DateTime ChangedAtUtc { get; init; }
        public DateTime? SentAtUtc { get; init; }
    }
}
