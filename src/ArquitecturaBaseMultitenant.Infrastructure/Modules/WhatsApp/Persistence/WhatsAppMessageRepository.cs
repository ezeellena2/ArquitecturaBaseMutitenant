using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;
namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>La cola de entrada en PostgreSQL: los bloqueos y las reservas evitan que dos copias procesen lo mismo.</summary>
internal sealed class WhatsAppMessageRepository(ApplicationDbContext context) : IWhatsAppMessageRepository
{
    public Task LockStreamAsync(string phoneNumberId, string wamid, CancellationToken ct) =>
        context.AcquireAdvisoryLocksAsync(["module:whatsapp:stream:" + phoneNumberId + ":" + wamid], ct);
    public Task LockEventAsync(string phoneNumberId, string wamid, string eventType, CancellationToken ct) =>
        context.AcquireAdvisoryLocksAsync(["module:whatsapp:event:" + phoneNumberId + ":" + wamid + ":" + eventType], ct);
    public Task<WhatsAppMessage?> GetEventAsync(string phoneNumberId, string wamid, string eventType, CancellationToken ct)
    {
        context.RequireTransaction();
        return context.Set<WhatsAppMessage>().SingleOrDefaultAsync(value => value.PhoneNumberId == phoneNumberId
            && value.Wamid == wamid && value.EventType == eventType, ct);
    }
    public Task<DateTime?> FindNextPostponedAsync(Guid organizationId, DateTime afterUtc, DateTime untilUtc, CancellationToken ct) =>
        Postponed(organizationId).Where(message => message.NextAttemptAtUtc > afterUtc && message.NextAttemptAtUtc <= untilUtc)
            .MinAsync(message => message.NextAttemptAtUtc, ct);

    public Task<bool> HasPostponedToAsync(Guid organizationId, DateTime resumeAtUtc, CancellationToken ct) =>
        Postponed(organizationId).AnyAsync(message => message.NextAttemptAtUtc == resumeAtUtc, ct);

    /// <summary>Lo que espera en la cola de los números de una organización, sin que lo tenga reservado una copia.</summary>
    private IQueryable<WhatsAppMessage> Postponed(Guid organizationId) =>
        from message in context.Set<WhatsAppMessage>().AsNoTracking()
        join channel in context.Set<WhatsAppChannel>() on message.ChannelId equals channel.Id
        where channel.OrganizationId == organizationId && message.ProcessedAtUtc == null && message.LeaseId == null
            && message.Status == WhatsAppMessageStatus.Pending
        select message;

    public Task<bool> HasPostponedInboundAsync(DateTime nowUtc, CancellationToken ct) =>
        PendingInbound(context.Set<WhatsAppMessage>().AsNoTracking()).AnyAsync(message => message.NextAttemptAtUtc > nowUtc, ct);

    public Task PostponeReadyAsync(Guid organizationId, Guid claimedId, DateTime nowUtc, DateTime resumeAtUtc, int limit,
        bool technicalPause, CancellationToken ct)
    {
        context.RequireTransaction();
        return context.Database.ExecuteSqlAsync($"""
            WITH ready AS (
                SELECT m."Id" FROM identity."WhatsAppMessages" m
                JOIN identity."WhatsAppChannels" c ON c."Id" = m."ChannelId"
                WHERE c."OrganizationId" = {organizationId} AND m."Id" <> {claimedId} AND m."ProcessedAtUtc" IS NULL
                  AND m."NextAttemptAtUtc" <= {nowUtc} AND (m."LeaseUntilUtc" IS NULL OR m."LeaseUntilUtc" <= {nowUtc})
                ORDER BY m."Id" LIMIT {limit} FOR UPDATE OF m SKIP LOCKED
            )
            UPDATE identity."WhatsAppMessages" SET "NextAttemptAtUtc" = {resumeAtUtc},
                "DeferredForPause" = CASE WHEN {technicalPause} THEN TRUE ELSE "DeferredForPause" END
            WHERE "Id" IN (SELECT "Id" FROM ready)
            """, ct);
    }

    public Task<DateTime?> FindInboundWakeupAsync(DateTime nowUtc, CancellationToken ct)
    {
        var pending = PendingInbound(context.Set<WhatsAppMessage>().AsNoTracking());
        return pending.Where(row => row.NextAttemptAtUtc <= nowUtc)
            .Where(row => row.ContactId == null || row.ProtectedFlowResponse != null
                || (row.EventType != WhatsAppMessage.InboundEventType && row.EventType != WhatsAppMessage.EchoEventType)
                || !pending.Any(previous => previous.PhoneNumberId == row.PhoneNumberId && previous.ContactId == row.ContactId
                    && previous.ProtectedFlowResponse == null
                    && (previous.EventType == WhatsAppMessage.InboundEventType || previous.EventType == WhatsAppMessage.EchoEventType)
                    && (previous.ReceivedAtUtc < row.ReceivedAtUtc || (previous.ReceivedAtUtc == row.ReceivedAtUtc
                        && (previous.OccurredAtUtc < row.OccurredAtUtc || (previous.OccurredAtUtc == row.OccurredAtUtc
                            && previous.Id.CompareTo(row.Id) < 0))))))
            .MinAsync(row => row.LeaseUntilUtc > nowUtc ? row.LeaseUntilUtc : (DateTime?)nowUtc, ct);
    }

    public async Task<IReadOnlyList<WhatsAppMessage>> ListPendingAsync(DateTime nowUtc, int limit, CancellationToken ct)
    {
        context.RequireTransaction();
        return await FilterClaimableInbound(context.Set<WhatsAppMessage>(), nowUtc)
            .OrderBy(value => value.ReceivedAtUtc).ThenBy(value => value.Id).Take(limit).ToArrayAsync(ct);
    }

    private static IQueryable<WhatsAppMessage> FilterClaimableInbound(IQueryable<WhatsAppMessage> query, DateTime nowUtc) =>
        PendingInbound(query).Where(value => value.NextAttemptAtUtc <= nowUtc
            && (value.LeaseUntilUtc == null || value.LeaseUntilUtc <= nowUtc));

    private static IQueryable<WhatsAppMessage> PendingInbound(IQueryable<WhatsAppMessage> query) =>
        query.Where(value =>
            ((value.Direction == WhatsAppMessageDirection.Inbound && value.EventType == WhatsAppMessage.InboundEventType)
                || (value.Direction == WhatsAppMessageDirection.Outbound && (value.EventType == WhatsAppMessage.EchoEventType
                    || value.EventType == WhatsAppMessage.DeliveryFailureEventType
                    || value.EventType == WhatsAppMessage.DeliveryDeliveredEventType
                    || value.EventType == WhatsAppMessage.DeliveryReadEventType)))
            && value.ProcessedAtUtc == null
            && value.NextAttemptAtUtc != null);

    public async Task<IReadOnlyList<WhatsAppExpiredMessage>> ListExpiredAsync(DateTime receivedBeforeOrAtUtc, int limit,
        IReadOnlyCollection<Guid> excludedIds, CancellationToken ct)
    {
        var excluded = excludedIds.ToArray();
        return await context.Set<WhatsAppMessage>()
            .AsNoTracking()
            .Where(value => value.ReceivedAtUtc <= receivedBeforeOrAtUtc && value.NextAttemptAtUtc == null && value.LeaseId == null
                && (value.ProcessedAtUtc != null || value.Direction == WhatsAppMessageDirection.Outbound && value.EventType == "accepted")
                && !excluded.Contains(value.Id))
            .OrderBy(value => value.ReceivedAtUtc).ThenBy(value => value.Id)
            .Take(limit)
            .Select(value => new WhatsAppExpiredMessage(value.Id, value.OutboxMessageId, value.ChannelId, value.PhoneNumberId,
                value.EventType, value.Status, value.Wamid, value.FailureReason, value.OccurredAtUtc))
            .ToArrayAsync(ct);
    }

    public Task<bool> HasProtectedExpiredAsync(DateTime beforeUtc, CancellationToken ct) =>
        context.Set<WhatsAppMessage>().AnyAsync(value => value.ReceivedAtUtc <= beforeUtc
            && (value.NextAttemptAtUtc != null || value.LeaseId != null
                || value.ProcessedAtUtc == null && !(value.Direction == WhatsAppMessageDirection.Outbound && value.EventType == "accepted")), ct);

    public async Task<IReadOnlyList<WhatsAppExpiredMessage>> LockExpiredByIdsAsync(IReadOnlyCollection<Guid> ids,
        DateTime receivedBeforeOrAtUtc, CancellationToken ct)
    {
        context.RequireTransaction();
        if (ids.Count == 0) return [];
        var idArray = ids.ToArray();
        var rows = await context.Database.SqlQuery<WhatsAppExpiredRow>($"""
            SELECT "Id", "OutboxMessageId", "ChannelId", "PhoneNumberId", "EventType", "Status", "Wamid", "FailureReason", "OccurredAtUtc"
            FROM identity."WhatsAppMessages"
            WHERE "Id" = ANY({idArray}) AND "ReceivedAtUtc" <= {receivedBeforeOrAtUtc}
                AND "NextAttemptAtUtc" IS NULL AND "LeaseId" IS NULL
                AND ("ProcessedAtUtc" IS NOT NULL OR ("Direction" = 'Outbound' AND "EventType" = 'accepted'))
            ORDER BY "Id" FOR UPDATE SKIP LOCKED
            """).ToArrayAsync(ct);
        return [.. rows.Select(row => new WhatsAppExpiredMessage(row.Id, row.OutboxMessageId, row.ChannelId, row.PhoneNumberId,
            row.EventType, Enum.Parse<WhatsAppMessageStatus>(row.Status), row.Wamid, row.FailureReason, row.OccurredAtUtc))];
    }

    public Task<int> ClearExpiredTextAsync(DateTime beforeUtc, int limit, CancellationToken ct)
    {
        context.RequireTransaction();
        return context.Database.ExecuteSqlAsync($"""
            WITH expired AS (
                SELECT "Id" FROM identity."WhatsAppMessages"
                WHERE "ReceivedAtUtc" <= {beforeUtc} AND "ProcessedAtUtc" IS NOT NULL
                    AND "LeaseId" IS NULL AND "NextAttemptAtUtc" IS NULL AND "OutboxMessageId" IS NULL
                    AND ("EncryptedText" IS NOT NULL OR "EncryptedProfileName" IS NOT NULL OR "ProtectedFlowResponse" IS NOT NULL
                        OR "MediaId" IS NOT NULL OR "EncryptedFileName" IS NOT NULL OR "MediaMimeType" IS NOT NULL OR "MediaSha256" IS NOT NULL)
                ORDER BY "ReceivedAtUtc", "Id" LIMIT {limit} FOR UPDATE SKIP LOCKED
            )
            UPDATE identity."WhatsAppMessages" SET "EncryptedText" = NULL, "EncryptedProfileName" = NULL, "ProtectedFlowResponse" = NULL,
                "MediaId" = NULL, "EncryptedFileName" = NULL, "MediaMimeType" = NULL, "MediaSha256" = NULL
            WHERE "Id" IN (SELECT "Id" FROM expired)
            """, ct);
    }

    public Task<int> DeleteByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        context.RequireTransaction();
        if (ids.Count == 0) return Task.FromResult(0);
        var idArray = ids.ToArray();
        return context.Database.ExecuteSqlAsync($"""
            DELETE FROM identity."WhatsAppMessages"
            WHERE "Id" = ANY({idArray})
            """, ct);
    }

    public async Task<IReadOnlyList<WhatsAppMessage>> ListDeliverySnapshotsByOutboxAsync(IReadOnlyCollection<Guid> outboxMessageIds,
        CancellationToken ct)
    {
        if (outboxMessageIds.Count == 0) return [];
        var ids = outboxMessageIds.ToArray();
        return await context.Set<WhatsAppMessage>()
            .AsNoTracking()
            .Where(value => value.OutboxMessageId != null && ids.Contains(value.OutboxMessageId.Value)
                && (value.EventType == "accepted"
                    || value.EventType == WhatsAppMessage.DeliveryFailureEventType
                    || value.EventType == WhatsAppMessage.DeliveryDeliveredEventType
                    || value.EventType == WhatsAppMessage.DeliveryReadEventType))
            .ToArrayAsync(ct);
    }

    public Task<bool> ExistsDeliveryEventAsync(Guid outboxMessageId, string eventType, CancellationToken ct) =>
        context.Set<WhatsAppMessage>().AnyAsync(value => value.OutboxMessageId == outboxMessageId && value.EventType == eventType, ct);

    private sealed record WhatsAppExpiredRow(Guid Id, Guid? OutboxMessageId, Guid? ChannelId, string PhoneNumberId,
        string EventType, string Status, string Wamid, string? FailureReason, DateTime OccurredAtUtc);
    public async Task<IReadOnlyList<WhatsAppMessage>> ListOriginalForUpdateAsync(Guid userId, Guid? methodId, CancellationToken ct)
    {
        context.RequireTransaction();
        var rows = methodId is { } method
            ? await context.Set<WhatsAppMessage>().FromSqlInterpolated($"""
                SELECT *, xmin FROM identity."WhatsAppMessages"
                WHERE "OriginalUserId" = {userId} AND "OriginalMethodId" = {method}
                ORDER BY "Id" FOR UPDATE
                """).ToArrayAsync(ct)
            : await context.Set<WhatsAppMessage>().FromSqlInterpolated($"""
                SELECT *, xmin FROM identity."WhatsAppMessages" WHERE "OriginalUserId" = {userId}
                ORDER BY "Id" FOR UPDATE
                """).ToArrayAsync(ct);
        foreach (var row in rows) await context.Entry(row).ReloadAsync(ct);
        return rows;
    }
    public void Add(WhatsAppMessage message) { context.RequireTransaction(); context.Set<WhatsAppMessage>().Add(message); }
    public Task<WhatsAppInboundHint?> GetProcessingHintAsync(Guid messageId, CancellationToken ct)
    {
        context.RequireTransaction();
        return (from message in context.Set<WhatsAppMessage>().AsNoTracking()
                join contact in context.Set<WhatsAppContact>().AsNoTracking() on message.ContactId equals contact.Id into contacts
                from contact in contacts.DefaultIfEmpty()
                where message.Id == messageId
                select new WhatsAppInboundHint(message.Id, contact == null ? null : contact.WaId, message.OriginalUserId, message.OriginalMethodId)
                {
                    ChannelId = message.ChannelId,
                    OccurredAtUtc = message.OccurredAtUtc,
                }).SingleOrDefaultAsync(ct);
    }
    public async Task<WhatsAppMessage?> GetForUpdateAsync(Guid messageId, CancellationToken ct)
    {
        context.RequireTransaction();
        var rows = await context.Set<WhatsAppMessage>().FromSqlInterpolated($"SELECT *, xmin FROM identity.\"WhatsAppMessages\" WHERE \"Id\" = {messageId} FOR UPDATE").ToArrayAsync(ct);
        var message = rows.SingleOrDefault();
        if (message is not null) await context.Entry(message).ReloadAsync(ct);
        return message;
    }
    /// <summary>
    /// Lo siguiente de la cola de entrada, en dos pasadas (KAN-63): primero lo entrante y los ecos, que espera una persona, y
    /// después los estados de entrega. Una difusión grande deja miles de «entregado» y «leído», y lo que escribe alguien, de esta
    /// organización o de otra, no queda detrás de ellos. Cada pasada para en su primera fila: la primera lee en orden
    /// <c>IX_WhatsAppMessages_PendingConversation</c>, que tiene solo lo que le queda, y la segunda, el índice de <c>Direction</c>.
    /// </summary>
    public async Task<WhatsAppInboundClaim?> ClaimNextAsync(DateTime nowUtc, TimeSpan leaseLifetime, int maxAttempts, CancellationToken ct)
    {
        context.RequireTransaction();
        var exhausted = new List<Guid>();
        for (var index = 0; index < 50; index++)
        {
            var skip = exhausted.ToArray();
            var message = await NextConversationAsync(nowUtc, skip, ct) ?? await NextDeliveryStatusAsync(nowUtc, skip, ct);
            if (message is null) return null;
            await context.Entry(message).ReloadAsync(ct);
            if (message.TryLease(Guid.CreateVersion7(), nowUtc, leaseLifetime, maxAttempts))
            {
                // La entrada de un número de organización se procesa dentro de su alcance (decisión 4 de la E11).
                var organizationId = message.ChannelId is { } channelId
                    ? await context.Set<WhatsAppChannel>().AsNoTracking().Where(value => value.Id == channelId).Select(value => value.OrganizationId).SingleOrDefaultAsync(ct)
                    : null;
                return new(message.Id, message.LeaseId!.Value, organizationId, message.IsFlowReply || message.IsErasedFlowReply);
            }
            exhausted.Add(message.Id);
        }
        return null;
    }

    /// <summary>
    /// Lo entrante y los ecos: un mensaje de un contacto espera mientras el contacto tenga otro anterior pendiente. El
    /// <c>EventType IN</c> repite literal el filtro del índice parcial, así PostgreSQL lo usa también con un plan genérico.
    /// </summary>
    private async Task<WhatsAppMessage?> NextConversationAsync(DateTime nowUtc, Guid[] skip, CancellationToken ct) =>
        (await context.Set<WhatsAppMessage>().FromSqlInterpolated($"""
            SELECT m.*, m.xmin FROM identity."WhatsAppMessages" m
            WHERE m."EventType" IN ('inbound', 'echo')
              AND ((m."Direction" = 'Inbound' AND m."EventType" = 'inbound') OR (m."Direction" = 'Outbound' AND m."EventType" = 'echo'))
              AND m."ProcessedAtUtc" IS NULL
              AND m."NextAttemptAtUtc" <= {nowUtc} AND (m."LeaseUntilUtc" IS NULL OR m."LeaseUntilUtc" <= {nowUtc})
              AND NOT (m."Id" = ANY({skip}))
              AND (m."ContactId" IS NULL OR m."ProtectedFlowResponse" IS NOT NULL OR NOT EXISTS (
                SELECT 1 FROM identity."WhatsAppMessages" e
                WHERE e."PhoneNumberId" = m."PhoneNumberId" AND e."ContactId" = m."ContactId"
                  AND e."ProtectedFlowResponse" IS NULL
                  AND ((e."Direction" = 'Inbound' AND e."EventType" = 'inbound') OR (e."Direction" = 'Outbound' AND e."EventType" = 'echo'))
                  AND e."ProcessedAtUtc" IS NULL AND e."NextAttemptAtUtc" IS NOT NULL
                  AND NOT (e."Id" = ANY({skip}))
                  AND (e."ReceivedAtUtc", e."OccurredAtUtc", e."Id") < (m."ReceivedAtUtc", m."OccurredAtUtc", m."Id")))
            ORDER BY m."NextAttemptAtUtc", m."ReceivedAtUtc", m."OccurredAtUtc", m."Id" LIMIT 1 FOR UPDATE OF m SKIP LOCKED
            """).ToArrayAsync(ct)).SingleOrDefault();

    /// <summary>Los estados de entrega de un número de organización: no tienen contacto, así que no esperan a otro.</summary>
    private async Task<WhatsAppMessage?> NextDeliveryStatusAsync(DateTime nowUtc, Guid[] skip, CancellationToken ct) =>
        (await context.Set<WhatsAppMessage>().FromSqlInterpolated($"""
            SELECT m.*, m.xmin FROM identity."WhatsAppMessages" m
            WHERE m."Direction" = 'Outbound' AND m."EventType" IN ('delivery_failure', 'delivery_delivered', 'delivery_read')
              AND m."ProcessedAtUtc" IS NULL
              AND m."NextAttemptAtUtc" <= {nowUtc} AND (m."LeaseUntilUtc" IS NULL OR m."LeaseUntilUtc" <= {nowUtc})
              AND NOT (m."Id" = ANY({skip}))
            ORDER BY m."NextAttemptAtUtc", m."ReceivedAtUtc", m."OccurredAtUtc", m."Id" LIMIT 1 FOR UPDATE OF m SKIP LOCKED
            """).ToArrayAsync(ct)).SingleOrDefault();

    public Task<Guid?> FindServiceNoticeAsync(string phoneNumberId, string quotedWamid, CancellationToken ct) =>
        (from message in context.Set<WhatsAppMessage>().AsNoTracking()
         join sent in context.OutboxMessages.AsNoTracking() on message.OutboxMessageId equals sent.Id
         where message.PhoneNumberId == phoneNumberId && message.Wamid == quotedWamid && message.EventType == "accepted"
             && sent.Channel == WhatsAppServiceNoticeReply.Channel && sent.Status == Domain.Messaging.OutboxStatus.Sent
         select message.OutboxMessageId).SingleOrDefaultAsync(ct);

    public Task<bool> ExpiredAfterPauseAsync(Guid outboxMessageId, string? inboundWamid, CancellationToken ct) =>
        context.OutboxMessages.AsNoTracking().AnyAsync(value => value.Id == outboxMessageId
            && value.Status == Domain.Messaging.OutboxStatus.Failed
            && (value.ExpiredBeforeSend == true || value.LastErrorCode == Domain.Messaging.OutboxMessage.ExpiredCode)
            && (value.DeferredForPause == true || context.Set<WhatsAppMessage>().Any(inbound => inbound.Wamid == inboundWamid
                && inbound.EventType == WhatsAppMessage.InboundEventType && inbound.DeferredForPause == true)), ct);

    public Task<Guid?> GetOutboxUserIdAsync(Guid outboxMessageId, CancellationToken ct)
    {
        context.RequireTransaction();
        return context.OutboxMessages.Where(value => value.Id == outboxMessageId).Select(value => value.UserId).SingleOrDefaultAsync(ct);
    }
    public async Task<IReadOnlyList<WhatsAppMessage>> ListDeliveryEventsAsync(string phoneNumberId, string wamid, CancellationToken ct)
    {
        context.RequireTransaction();
        return await context.Set<WhatsAppMessage>().AsNoTracking().Where(value => value.PhoneNumberId == phoneNumberId
            && value.Wamid == wamid && value.Kind == WhatsAppMessageKind.Delivery).ToArrayAsync(ct);
    }
}
