using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppFlowSessionRepository(ApplicationDbContext context, ITenantContext tenantContext) : IWhatsAppFlowSessionRepository
{
    public void Add(WhatsAppFlowSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        context.RequireTransaction();
        _ = tenantContext.RequiredTenantId;
        context.Set<WhatsAppFlowSession>().Add(session);
    }

    public async Task<WhatsAppFlowSession?> GetByTokenHashForUpdateAsync(string tokenHash, CancellationToken ct)
    {
        context.RequireTransaction();
        if (string.IsNullOrWhiteSpace(tokenHash)) return null;
        var tenantId = tenantContext.RequiredTenantId;
        var rows = await context.Set<WhatsAppFlowSession>().FromSqlInterpolated($"""
            SELECT * FROM tenant."WhatsAppFlowSessions"
            WHERE "TenantId" = {tenantId} AND "TokenHash" = {tokenHash}
            FOR UPDATE
            """).ToArrayAsync(ct);
        return await ReloadSingleAsync(rows, ct);
    }

    public async Task<WhatsAppFlowSession?> GetForUpdateAsync(Guid sessionId, CancellationToken ct)
    {
        context.RequireTransaction();
        if (sessionId == Guid.Empty) return null;
        var tenantId = tenantContext.RequiredTenantId;
        var rows = await context.Set<WhatsAppFlowSession>().FromSqlInterpolated($"""
            SELECT * FROM tenant."WhatsAppFlowSessions"
            WHERE "TenantId" = {tenantId} AND "Id" = {sessionId}
            FOR UPDATE
            """).ToArrayAsync(ct);
        return await ReloadSingleAsync(rows, ct);
    }

    public async Task<IReadOnlyList<WhatsAppFlowResendCandidate>> ListResendCandidatesAsync(Guid channelId, string waId,
        DateTime lostAtUtc, DateTime nowUtc, (DateTime SentAtUtc, Guid Id)? after, int limit, CancellationToken ct)
    {
        context.RequireTransaction();
        var tenantId = tenantContext.RequiredTenantId;
        var candidates = from chat in context.Set<WhatsAppChat>().AsNoTracking()
                         join session in context.Set<WhatsAppFlowSession>().AsNoTracking()
                             on new { chat.TenantId, ConversationId = chat.Id } equals new { session.TenantId, session.ConversationId }
                         where chat.TenantId == tenantId && chat.ChannelId == channelId && chat.WaId == waId
                             && session.State == WhatsAppFlowSessionState.Pending && session.SentByUserId != null
                             && session.SentAtUtc < lostAtUtc && session.ExpiresAtUtc > nowUtc
                             && session.ResponseMessageId == null && session.ReplacedBySessionId == null
                         select session;
        if (after is { } cursor)
            candidates = candidates.Where(session => session.SentAtUtc > cursor.SentAtUtc
                || (session.SentAtUtc == cursor.SentAtUtc && session.Id.CompareTo(cursor.Id) > 0));

        return await candidates.OrderBy(session => session.SentAtUtc).ThenBy(session => session.Id).Take(limit)
            .Select(session => new WhatsAppFlowResendCandidate(session.Id, session.SentByUserId!.Value, session.ConversationId,
                session.SentAtUtc)).ToArrayAsync(ct);
    }

    public async Task<WhatsAppFlowSession?> GetByResponseMessageForUpdateAsync(Guid responseMessageId, CancellationToken ct)
    {
        context.RequireTransaction();
        if (responseMessageId == Guid.Empty) return null;
        var tenantId = tenantContext.RequiredTenantId;
        var rows = await context.Set<WhatsAppFlowSession>().FromSqlInterpolated($"""
            SELECT * FROM tenant."WhatsAppFlowSessions"
            WHERE "TenantId" = {tenantId} AND "ResponseMessageId" = {responseMessageId}
            FOR UPDATE
            """).ToArrayAsync(ct);
        return await ReloadSingleAsync(rows, ct);
    }

    // La función también atiende versiones anteriores. Descubrir todas las vencidas y decidir con la entrada vigente al limpiar.
    public async Task<IReadOnlyList<Guid>> ListOrganizationIdsWithExpiredOffersAsync(
        DateTime nowUtc,
        CancellationToken ct) =>
        await context.Database.SqlQuery<Guid>(
            $"""SELECT id AS "Value" FROM tenant.list_whatsapp_organizations_with_expired_flow_offers({nowUtc}, {nowUtc}) AS id""")
            .ToArrayAsync(ct);

    public async Task<WhatsAppFlowSession?> FindWaitingLocationAsync(Guid conversationId, Guid? sessionId, DateTime occurredAtUtc,
        DateTime nowUtc, CancellationToken ct)
    {
        context.RequireTransaction();
        var tenantId = tenantContext.RequiredTenantId;
        var target = sessionId ?? Guid.Empty;
        var waiting = await context.Set<WhatsAppFlowSession>().FromSqlInterpolated($"""
            SELECT * FROM tenant."WhatsAppFlowSessions"
            WHERE "TenantId" = {tenantId} AND "ConversationId" = {conversationId}
              AND ({target} = {Guid.Empty} OR "Id" = {target})
              AND "State" = 'Pending' AND "LocationState" = 'Requested' AND "ProtectedLocation" IS NOT NULL
              AND "ResponseMessageId" IS NULL AND "ReplacedBySessionId" IS NULL
              AND "SentAtUtc" <= {occurredAtUtc} AND "ExpiresAtUtc" >= {occurredAtUtc} AND "ExpiresAtUtc" > {nowUtc}
            ORDER BY "SentAtUtc", "Id"
            LIMIT 1 FOR UPDATE
            """).ToArrayAsync(ct);
        return await ReloadSingleAsync(waiting, ct);
    }

    public async Task<WhatsAppFlowSession?> FindLatestOfferedForUpdateAsync(Guid conversationId, DateTime nowUtc, CancellationToken ct)
    {
        context.RequireTransaction();
        var tenantId = tenantContext.RequiredTenantId;
        var latest = await context.Set<WhatsAppFlowSession>().FromSqlInterpolated($"""
            SELECT * FROM tenant."WhatsAppFlowSessions"
            WHERE "TenantId" = {tenantId} AND "ConversationId" = {conversationId}
              AND "State" = 'Pending' AND "LocationState" IS DISTINCT FROM 'Requested'
              AND "ResponseMessageId" IS NULL AND "ReplacedBySessionId" IS NULL
              AND "ExpiresAtUtc" > {nowUtc}
            ORDER BY "SentAtUtc" DESC, "Id" DESC
            LIMIT 1 FOR UPDATE
            """).ToArrayAsync(ct);
        return await ReloadSingleAsync(latest, ct);
    }

    public async Task<(IReadOnlyList<WhatsAppFlowSession> Sessions, RetentionCursor? Next)> LockExpiredOffersAsync(
        DateTime nowUtc, RetentionCursor? after, int limit, CancellationToken ct)
    {
        context.RequireTransaction();
        if (limit <= 0) return ([], null);
        var tenantId = tenantContext.RequiredTenantId;
        var expired = WhatsAppFlowSessionQueryFilters.ExpiredOffers(context, tenantId, nowUtc);
        if (after is not null)
            expired = expired.Where(s => s.ExpiresAtUtc > after.AtUtc
                || s.ExpiresAtUtc == after.AtUtc && s.Id.CompareTo(after.Id) > 0);
        var page = await expired.OrderBy(s => s.ExpiresAtUtc).ThenBy(s => s.Id)
            .Select(s => new { s.Id, s.ExpiresAtUtc }).Take(limit).ToArrayAsync(ct);
        if (page.Length == 0) return ([], null);

        // Avanzar por la última candidata aunque el lote entero esté ocupado. El próximo lote usa otra transacción.
        var next = page.Length < limit ? null : new RetentionCursor(page[^1].ExpiresAtUtc, page[^1].Id);
        var locked = await LockBatchAsync(tenantId, [.. page.Select(row => row.Id)], ct);
        if (locked.Length == 0) return ([], next);
        // Otra sentencia en READ COMMITTED ve también lo confirmado entre la selección y los locks.
        return (await expired.Where(s => locked.Contains(s.Id)).ToArrayAsync(ct), next);
    }

    private Task<Guid[]> LockBatchAsync(Guid tenantId, Guid[] ids, CancellationToken ct)
    {
        // El webhook toma ExternalPhone exclusivo antes de guardar. Las limpiezas de sesiones distintas del
        // mismo número pueden compartirlo. Nunca esperar ese lock con la sesión tomada.
        var prefix = AdvisoryLockKeys.ExternalPhone(string.Empty);
        return context.Database.SqlQuery<Guid>($"""
            SELECT batch."Id" AS "Value" FROM (
                SELECT s."Id", c."WaId"
                FROM tenant."WhatsAppFlowSessions" s
                JOIN tenant."WhatsAppChats" c ON c."TenantId" = s."TenantId" AND c."Id" = s."ConversationId"
                WHERE s."TenantId" = {tenantId} AND s."Id" = ANY({ids})
                ORDER BY s."Id"
                FOR UPDATE OF s SKIP LOCKED
            ) batch
            WHERE pg_try_advisory_xact_lock_shared(hashtextextended({prefix} || batch."WaId", 0))
            """).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<WhatsAppFlowSession>> ListInvolvingUserAsync(Guid userId, CancellationToken ct)
    {
        context.RequireTransaction();
        if (userId == Guid.Empty) return [];
        var tenantId = tenantContext.RequiredTenantId;
        return await context.Set<WhatsAppFlowSession>()
            .Where(session => session.TenantId == tenantId
                && (session.SentByUserId == userId || session.RecipientUserId == userId || session.LocationAccountId == userId))
            .ToArrayAsync(ct);
    }

    private async Task<WhatsAppFlowSession?> ReloadSingleAsync(WhatsAppFlowSession[] rows, CancellationToken ct)
    {
        var session = rows.SingleOrDefault();
        if (session is not null && context.Entry(session).State == EntityState.Unchanged)
        {
            await context.Entry(session).ReloadAsync(ct);
        }

        return session;
    }
}
