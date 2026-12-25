using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Messaging;

/// <summary>
/// Elige, bloquea y borra con la misma fecha y las mismas condiciones, que repiten <c>platform.purge_outbox_messages</c> y el
/// índice <c>IX_OutboxMessages_ClosedRetention</c>: la fecha sale de <c>closed</c> y cambia en los cuatro lugares a la vez.
/// </summary>
internal sealed class OutboxRetentionRepository(ApplicationDbContext context) : IOutboxRetentionRepository
{
    public async Task<IReadOnlyList<OutboxRetentionItem>> ListExpiredBatchAsync(DateTime cutoffUtc, RetentionCursor? after, int limit,
        CancellationToken cancellationToken)
    {
        var (afterAtUtc, afterId) = IdentityRetentionRepository.Start(after);
        var rows = await context.Database.SqlQuery<OutboxRetentionRow>($"""
            SELECT o."Id", o."Channel", o."Status", o."LastErrorCode", o."TenantId", closed."AtUtc" AS "ClosedAtUtc"
            FROM platform."OutboxMessages" o
            CROSS JOIN LATERAL (SELECT COALESCE(o."ClosedAtUtc", o."SentAtUtc", GREATEST(o."CreatedAtUtc", o."DiscardAfterUtc")) AS "AtUtc") closed
            WHERE (o."Status" IN ('Sent', 'Cancelled', 'Uncertain') OR (o."Status" = 'Failed' AND o."NextAttemptAtUtc" IS NULL))
              AND o."LeaseId" IS NULL
              AND closed."AtUtc" < {cutoffUtc} AND (closed."AtUtc", o."Id") > ({afterAtUtc}, {afterId})
              AND NOT EXISTS (
                  SELECT 1 FROM identity."LoginInvitations" li
                  WHERE li."OutboxMessageId" = o."Id"
              )
              AND NOT EXISTS (
                  SELECT 1 FROM identity."AspNetUsers" u
                  WHERE u."OperatorInvitationOutboxMessageId" = o."Id"
                    AND u."Status" = 'Active'
                    AND u."OperatorInvitationExpiresAtUtc" IS NOT NULL
              )
            ORDER BY closed."AtUtc", o."Id"
            LIMIT {limit}
            """).ToArrayAsync(cancellationToken);
        return [.. rows.Select(Map)];
    }

    public async Task<IReadOnlyList<OutboxRetentionItem>> LockExpiredBatchByIdsAsync(IReadOnlyCollection<Guid> ids, DateTime cutoffUtc,
        CancellationToken cancellationToken)
    {
        context.RequireTransaction();
        if (ids.Count == 0) return [];
        var idArray = ids.ToArray();
        var rows = await context.Database.SqlQuery<OutboxRetentionRow>($"""
            SELECT o."Id", o."Channel", o."Status", o."LastErrorCode", o."TenantId", closed."AtUtc" AS "ClosedAtUtc"
            FROM platform."OutboxMessages" o
            CROSS JOIN LATERAL (SELECT COALESCE(o."ClosedAtUtc", o."SentAtUtc", GREATEST(o."CreatedAtUtc", o."DiscardAfterUtc")) AS "AtUtc") closed
            WHERE o."Id" = ANY({idArray})
              AND (o."Status" IN ('Sent', 'Cancelled', 'Uncertain') OR (o."Status" = 'Failed' AND o."NextAttemptAtUtc" IS NULL))
              AND o."LeaseId" IS NULL
              AND closed."AtUtc" < {cutoffUtc}
              AND NOT EXISTS (
                  SELECT 1 FROM identity."LoginInvitations" li
                  WHERE li."OutboxMessageId" = o."Id"
              )
              AND NOT EXISTS (
                  SELECT 1 FROM identity."AspNetUsers" u
                  WHERE u."OperatorInvitationOutboxMessageId" = o."Id"
                    AND u."Status" = 'Active'
                    AND u."OperatorInvitationExpiresAtUtc" IS NOT NULL
              )
            ORDER BY o."Id"
            FOR UPDATE OF o SKIP LOCKED
            """).ToArrayAsync(cancellationToken);
        return [.. rows.Select(Map)];
    }

    // mt_app no tiene DELETE sobre la cola: borra con la función de la retención, que vuelve a pedir que cada fila sea elegible.
    public async Task<int> DeleteByIdsAsync(IReadOnlyCollection<Guid> ids, DateTime cutoffUtc, CancellationToken cancellationToken)
    {
        context.RequireTransaction();
        if (ids.Count == 0) return 0;
        var idArray = ids.ToArray();
        return await context.Database.SqlQuery<int>($"""
            SELECT platform.purge_outbox_messages({idArray}, {cutoffUtc}) AS "Value"
            """).SingleAsync(cancellationToken);
    }

    private static OutboxRetentionItem Map(OutboxRetentionRow row) =>
        new(row.Id, row.Channel, Enum.Parse<OutboxStatus>(row.Status), row.LastErrorCode, row.TenantId, row.ClosedAtUtc);

    private sealed record OutboxRetentionRow(
        Guid Id,
        string Channel,
        string Status,
        string? LastErrorCode,
        Guid? TenantId,
        DateTime ClosedAtUtc);
}
