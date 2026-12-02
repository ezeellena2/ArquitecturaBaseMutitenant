using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Messaging;

internal sealed class OutboxRetentionRepository(ApplicationDbContext context) : IOutboxRetentionRepository
{
    public async Task<IReadOnlyList<OutboxRetentionItem>> ListExpiredBatchAsync(DateTime cutoffUtc, int limit, IReadOnlyCollection<Guid> excludedIds,
        CancellationToken cancellationToken)
    {
        var excluded = excludedIds.ToArray();
        var rows = await context.Database.SqlQuery<OutboxRetentionRow>($"""
            SELECT o."Id", o."Channel", o."Status", o."LastErrorCode", o."TenantId",
                   COALESCE(o."SentAtUtc", o."CreatedAtUtc") AS "SentOrCreatedAtUtc"
            FROM platform."OutboxMessages" o
            WHERE (o."Status" IN ('Sent', 'Cancelled', 'Uncertain') OR (o."Status" = 'Failed' AND o."NextAttemptAtUtc" IS NULL))
              AND o."LeaseId" IS NULL
              AND COALESCE(o."SentAtUtc", o."CreatedAtUtc") < {cutoffUtc}
              AND NOT (o."Id" = ANY({excluded}))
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
            ORDER BY COALESCE(o."SentAtUtc", o."CreatedAtUtc"), o."Id"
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
            SELECT o."Id", o."Channel", o."Status", o."LastErrorCode", o."TenantId",
                   COALESCE(o."SentAtUtc", o."CreatedAtUtc") AS "SentOrCreatedAtUtc"
            FROM platform."OutboxMessages" o
            WHERE o."Id" = ANY({idArray})
              AND (o."Status" IN ('Sent', 'Cancelled', 'Uncertain') OR (o."Status" = 'Failed' AND o."NextAttemptAtUtc" IS NULL))
              AND o."LeaseId" IS NULL
              AND COALESCE(o."SentAtUtc", o."CreatedAtUtc") < {cutoffUtc}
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
        new(row.Id, row.Channel, Enum.Parse<OutboxStatus>(row.Status), row.LastErrorCode, row.TenantId, row.SentOrCreatedAtUtc);

    private sealed record OutboxRetentionRow(
        Guid Id,
        string Channel,
        string Status,
        string? LastErrorCode,
        Guid? TenantId,
        DateTime SentOrCreatedAtUtc);
}
