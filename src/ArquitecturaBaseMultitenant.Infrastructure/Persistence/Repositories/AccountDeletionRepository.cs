using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

/// <summary>Reclama cuentas vencidas con un lease durable y lo renueva en cada paso de la baja, que bloquea la cuenta. Coordina además la purga global dentro de transacciones; los participantes tratan cada tenant por separado.</summary>
internal sealed class AccountDeletionRepository(ApplicationDbContext context) : IAccountDeletionRepository
{
    public async Task<Guid?> ClaimAsync(Guid leaseId, DateTime nowUtc, DateTime leaseExpiresAtUtc, CancellationToken ct)
    {
        context.RequireTransaction();
        var claimed = await context.Database.SqlQuery<Guid>($"""
            WITH candidate AS (
                SELECT "Id" FROM identity."AspNetUsers"
                WHERE "DeletionScheduledForUtc" <= {nowUtc}
                  AND "Status" IN ('PendingDeletion', 'Suspended')
                  AND ("DeletionLeaseExpiresAtUtc" IS NULL OR "DeletionLeaseExpiresAtUtc" <= {nowUtc})
                ORDER BY "DeletionScheduledForUtc", "Id"
                FOR UPDATE SKIP LOCKED LIMIT 1)
            UPDATE identity."AspNetUsers" u
            SET "DeletionLeaseId" = {leaseId}, "DeletionLeaseExpiresAtUtc" = {leaseExpiresAtUtc}
            FROM candidate c WHERE u."Id" = c."Id" RETURNING u."Id" AS "Value"
            """).ToArrayAsync(ct);
        return claimed.Length == 0 ? null : claimed[0];
    }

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
