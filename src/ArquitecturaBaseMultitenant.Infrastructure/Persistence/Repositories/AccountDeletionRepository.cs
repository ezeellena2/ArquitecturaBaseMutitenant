using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

/// <summary>Reclama una cuenta vencida con un lease durable y lo renueva en cada paso de la baja, que bloquea la cuenta. Coordina además la purga global dentro de transacciones; los participantes tratan cada tenant por separado.</summary>
internal sealed class AccountDeletionRepository(ApplicationDbContext context) : IAccountDeletionRepository
{
    public async Task<AccountDeletionReservation> ClaimAsync(Guid userId, Guid leaseId, DateTime nowUtc, DateTime leaseExpiresAtUtc,
        CancellationToken ct)
    {
        context.RequireTransaction();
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
        if (claimed.Length == 1) return new(new AccountDeletionClaim(userId, leaseId), null);
        var since = await context.Database.SqlQuery<DateTime>($"""
            SELECT GREATEST("DeletionScheduledForUtc", "DeletionLeaseExpiresAtUtc") AS "Value" FROM identity."AspNetUsers"
            WHERE "Id" = {userId} AND "DeletionScheduledForUtc" IS NOT NULL AND "Status" IN ('PendingDeletion', 'Suspended')
            """).ToArrayAsync(ct);
        return new(null, since.Length == 0 ? null : since[0]);
    }

    public async Task<IReadOnlyList<ScheduledAccountDeletionRow>> ListScheduledAsync(CancellationToken ct) =>
        await context.Users.AsNoTracking()
            .Where(user => user.DeletionScheduledForUtc != null && (user.Status == UserStatus.PendingDeletion || user.Status == UserStatus.Suspended))
            .OrderBy(user => user.DeletionScheduledForUtc).ThenBy(user => user.Id)
            .Select(user => new ScheduledAccountDeletionRow(user.Id, user.DeletionScheduledForUtc!.Value)).ToArrayAsync(ct);

    public async Task<bool> RenewLeaseAsync(Guid userId, Guid leaseId, DateTime nowUtc, DateTime leaseExpiresAtUtc, CancellationToken ct)
    {
        context.RequireTransaction();
        var renewed = await context.Database.SqlQuery<Guid>($"""
            UPDATE identity."AspNetUsers" SET "DeletionLeaseExpiresAtUtc" = {leaseExpiresAtUtc}
            WHERE "Id" = {userId} AND "DeletionLeaseId" = {leaseId}
                AND "DeletionLeaseExpiresAtUtc" > {nowUtc} AND "DeletionScheduledForUtc" <= {nowUtc}
                AND "Status" IN ('PendingDeletion', 'Suspended') RETURNING "Id" AS "Value"
            """).ToArrayAsync(ct);
        return renewed.Length == 1;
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
