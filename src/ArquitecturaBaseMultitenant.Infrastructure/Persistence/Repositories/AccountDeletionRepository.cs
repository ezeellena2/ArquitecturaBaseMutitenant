using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

/// <summary>Reclama una cuenta vencida con un lease durable y lo renueva en cada paso de la baja, que bloquea la cuenta. Coordina además la purga global dentro de transacciones; los participantes tratan cada tenant por separado.</summary>
internal sealed class AccountDeletionRepository(ApplicationDbContext context) : IAccountDeletionRepository
{
    public async Task<bool> ClaimAsync(Guid userId, Guid leaseId, DateTime nowUtc, DateTime leaseExpiresAtUtc, CancellationToken ct)
    {
        context.RequireTransaction();
        // Bloquea una sola fila, por su Id: no hay un orden que cuidar.
        var claimed = await context.Database.SqlQuery<Guid>($"""
            WITH candidate AS (
                SELECT "Id" FROM identity."AspNetUsers"
                WHERE "Id" = {userId} AND "DeletionScheduledForUtc" <= {nowUtc}
                  AND "Status" IN ('PendingDeletion', 'Suspended')
                  AND ("DeletionLeaseExpiresAtUtc" IS NULL OR "DeletionLeaseExpiresAtUtc" <= {nowUtc})
                FOR UPDATE SKIP LOCKED)
            UPDATE identity."AspNetUsers" u
            SET "DeletionLeaseId" = {leaseId}, "DeletionLeaseExpiresAtUtc" = {leaseExpiresAtUtc}
            FROM candidate c WHERE u."Id" = c."Id" RETURNING u."Id" AS "Value"
            """).ToArrayAsync(ct);
        return claimed.Length == 1;
    }

    public Task<bool> IsDueAsync(Guid userId, DateTime nowUtc, CancellationToken ct) => context.Users.AnyAsync(user => user.Id == userId
        && user.DeletionScheduledForUtc <= nowUtc && (user.Status == UserStatus.PendingDeletion || user.Status == UserStatus.Suspended)
        && (user.DeletionLeaseExpiresAtUtc == null || user.DeletionLeaseExpiresAtUtc <= nowUtc), ct);

    public async Task<IReadOnlyList<ScheduledAccountDeletionRow>> ListScheduledAsync(RetentionCursor? after, int limit, CancellationToken ct)
    {
        var scheduled = context.Users.AsNoTracking().Where(user => user.DeletionScheduledForUtc != null
            && (user.Status == UserStatus.PendingDeletion || user.Status == UserStatus.Suspended));
        if (after is not null)
            scheduled = scheduled.Where(user => user.DeletionScheduledForUtc > after.AtUtc
                || user.DeletionScheduledForUtc == after.AtUtc && user.Id.CompareTo(after.Id) > 0);
        return await scheduled.OrderBy(user => user.DeletionScheduledForUtc).ThenBy(user => user.Id).Take(limit)
            .Select(user => new ScheduledAccountDeletionRow(user.Id, user.DeletionScheduledForUtc!.Value, user.DeletionLeaseExpiresAtUtc))
            .ToArrayAsync(ct);
    }

    public async Task<AccountDeletionLease> RenewLeaseAsync(Guid userId, Guid leaseId, DateTime nowUtc, DateTime renewBeforeUtc,
        DateTime leaseExpiresAtUtc, CancellationToken ct)
    {
        context.RequireTransaction();
        // También una sola fila.
        var moved = await context.Database.SqlQuery<bool>($"""
            WITH held AS (
                SELECT "Id", "DeletionLeaseExpiresAtUtc" < {renewBeforeUtc} AS short FROM identity."AspNetUsers"
                WHERE "Id" = {userId} AND "DeletionLeaseId" = {leaseId}
                    AND "DeletionLeaseExpiresAtUtc" > {nowUtc} AND "DeletionScheduledForUtc" <= {nowUtc}
                    AND "Status" IN ('PendingDeletion', 'Suspended')
                FOR UPDATE)
            UPDATE identity."AspNetUsers" u
            SET "DeletionLeaseExpiresAtUtc" = CASE WHEN held.short THEN {leaseExpiresAtUtc} ELSE u."DeletionLeaseExpiresAtUtc" END
            FROM held WHERE u."Id" = held."Id" RETURNING held.short AS "Value"
            """).ToArrayAsync(ct);
        return moved.Length == 0 ? AccountDeletionLease.Lost : moved[0] ? AccountDeletionLease.Moved : AccountDeletionLease.Kept;
    }

    /// <summary>
    /// Los códigos, los comprobantes y las sesiones de OpenIddict también los borra la purga diaria (<c>IdentityRetentionJob</c>): van por
    /// condición, así el que se lleva a la vez se saltea. Cargarlos para borrarlos al guardar chocaría con el que ya no está y la baja
    /// perdería este paso. Lo demás lo borra solo la baja, con el seguimiento de cambios.
    /// </summary>
    public async Task PurgeCredentialsAsync(Guid userId, CancellationToken ct)
    {
        context.RequireTransaction();
        var destinations = await context.LoginMethods.Where(row => row.UserId == userId
            && (row.Type == LoginMethodType.Email || row.Type == LoginMethodType.Phone))
            .Select(row => row.Value).ToArrayAsync(ct);
        var subject = userId.ToString("D");
        await context.Database.ExecuteSqlAsync($"""
            DELETE FROM identity."LoginCodes" WHERE "RequestedByUserId" = {userId} OR "Destination" = ANY({destinations})
            """, ct);
        await context.Database.ExecuteSqlAsync($"""
            DELETE FROM identity."AccountDeletionCancelTickets" WHERE "UserId" = {userId}
            """, ct);
        // Los tokens van primero: apuntan a su autorización.
        await context.Database.ExecuteSqlAsync($"""
            DELETE FROM platform."OpenIddictTokens" WHERE "Subject" = {subject}
            """, ct);
        await context.Database.ExecuteSqlAsync($"""
            DELETE FROM platform."OpenIddictAuthorizations" WHERE "Subject" = {subject}
            """, ct);
        context.LoginMethods.RemoveRange(await context.LoginMethods.Where(row => row.UserId == userId).ToArrayAsync(ct));
        context.UserClaims.RemoveRange(await context.UserClaims.Where(row => row.UserId == userId).ToArrayAsync(ct));
        context.UserLogins.RemoveRange(await context.UserLogins.Where(row => row.UserId == userId).ToArrayAsync(ct));
        context.UserTokens.RemoveRange(await context.UserTokens.Where(row => row.UserId == userId).ToArrayAsync(ct));
    }
}
