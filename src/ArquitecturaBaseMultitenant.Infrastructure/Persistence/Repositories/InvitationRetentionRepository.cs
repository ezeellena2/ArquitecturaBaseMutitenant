using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Invitations;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

/// <summary>
/// ADR 0062: borra por condición y en la transacción del llamador las invitaciones de la organización activa: las cerradas, en
/// lotes, y las que vencieron sin aceptarse, de a una. Corre en su alcance, con RLS, y además filtra por la organización. Sin cargar
/// las filas: no deja una entrada de auditoría por cada una. Los triggers de la tabla retiran su proyección de ingreso y el Dueño
/// pendiente.
/// </summary>
internal sealed class InvitationRetentionRepository(ApplicationDbContext context, ITenantContext tenantContext)
    : IInvitationRetentionRepository
{
    public async Task<IReadOnlyList<Guid>> ListOrganizationIdsWithUnrecordedExpiriesAsync(
        DateTime nowUtc, CancellationToken cancellationToken) =>
        await context.Database.SqlQuery<Guid>(
            $"""SELECT id AS "Value" FROM tenant.list_organizations_with_unrecorded_invitation_expiries({nowUtc}) AS id""")
            .ToArrayAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListOrganizationIdsWithExpiredClosedAsync(
        DateTime closedBeforeUtc, CancellationToken cancellationToken) =>
        await context.Database.SqlQuery<Guid>(
            $"""SELECT id AS "Value" FROM tenant.list_organizations_with_expired_closed_invitations({closedBeforeUtc}) AS id""")
            .ToArrayAsync(cancellationToken);

    /// <summary>
    /// Recorre las cerradas por la fecha en que se mandaron, que nunca es posterior a la de cierre, con el índice parcial
    /// sobre las cerradas, y toma la página con <c>FOR UPDATE SKIP LOCKED</c>: dos copias se la reparten. La página trae solo
    /// lo que se puede borrar, para que las que se conservan no frenen a las de atrás. Borra la que se cerró antes del plazo y tiene
    /// otra más nueva de la misma persona al mismo destino: así queda la última de cada destino y la última de cada persona, que
    /// nombra a quien no tiene nombre en la auditoría. Una revocada que ya estaba vencida espera a que su vencimiento quede en la
    /// auditoría (<c>InvitationExpiryService</c>).
    /// </summary>
    public async Task<RetentionBatch> DeleteClosedAsync(DateTime closedBeforeUtc, RetentionCursor? after, int limit,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        context.RequireTransaction();
        var tenantId = tenantContext.RequiredTenantId;
        var (afterAtUtc, afterId) = IdentityRetentionRepository.Start(after);
        var page = await context.Database.SqlQuery<RetentionKeyRow>($"""
            SELECT closed."Id", closed."IssuedAtUtc" AS "AtUtc" FROM tenant."Invitations" closed
            WHERE closed."TenantId" = {tenantId} AND closed."Status" <> 'Pending' AND closed."IssuedAtUtc" < {closedBeforeUtc}
              AND (closed."IssuedAtUtc", closed."Id") > ({afterAtUtc}, {afterId})
              AND LEAST(COALESCE(closed."AcceptedAtUtc", closed."RevokedAtUtc", closed."ExpiresAtUtc"),
                  closed."ExpiresAtUtc") < {closedBeforeUtc}
              AND NOT (closed."Status" = 'Revoked' AND closed."ExpiryRecordedAtUtc" IS NULL
                  AND closed."RevokedAtUtc" IS NOT NULL AND closed."RevokedAtUtc" >= closed."ExpiresAtUtc")
              AND EXISTS (
                  SELECT 1 FROM tenant."Invitations" newer
                  WHERE newer."TenantId" = closed."TenantId" AND newer."MemberId" = closed."MemberId"
                    AND newer."Destination" = closed."Destination"
                    AND (newer."IssuedAtUtc", newer."Id") > (closed."IssuedAtUtc", closed."Id"))
            ORDER BY closed."IssuedAtUtc", closed."Id" LIMIT {limit} FOR UPDATE SKIP LOCKED
            """).ToArrayAsync(cancellationToken);
        if (page.Length == 0) return new RetentionBatch(0, null);

        Guid[] ids = [.. page.Select(row => row.Id)];
        var removed = await context.Database.ExecuteSqlAsync($"""
            DELETE FROM tenant."Invitations" closed
            WHERE closed."TenantId" = {tenantId} AND closed."Id" = ANY({ids}) AND closed."Status" <> 'Pending'
              AND LEAST(COALESCE(closed."AcceptedAtUtc", closed."RevokedAtUtc", closed."ExpiresAtUtc"),
                  closed."ExpiresAtUtc") < {closedBeforeUtc}
              AND NOT (closed."Status" = 'Revoked' AND closed."ExpiryRecordedAtUtc" IS NULL
                  AND closed."RevokedAtUtc" IS NOT NULL AND closed."RevokedAtUtc" >= closed."ExpiresAtUtc")
              AND EXISTS (
                  SELECT 1 FROM tenant."Invitations" newer
                  WHERE newer."TenantId" = closed."TenantId" AND newer."MemberId" = closed."MemberId"
                    AND newer."Destination" = closed."Destination"
                    AND (newer."IssuedAtUtc", newer."Id") > (closed."IssuedAtUtc", closed."Id"))
            """, cancellationToken);
        return new RetentionBatch(removed, IdentityRetentionRepository.Next(page, limit));
    }

    /// <summary>
    /// Con el índice parcial sobre las que vencieron sin aceptarse, que solo tiene las que esperan su plazo y las que se conservan.
    /// </summary>
    public async Task<IReadOnlyList<ExpiredInvitationRow>> ListExpiredAsync(DateTime expiredBeforeUtc, RetentionCursor? after, int limit,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        var tenantId = tenantContext.RequiredTenantId;
        var (afterAtUtc, afterId) = IdentityRetentionRepository.Start(after);
        return await context.Invitations.AsNoTracking()
            .Where(invitation => invitation.TenantId == tenantId && invitation.Status == InvitationStatus.Pending
                && invitation.ExpiryRecordedAtUtc != null && invitation.ExpiresAtUtc < expiredBeforeUtc
                && EF.Functions.GreaterThan(ValueTuple.Create(invitation.ExpiresAtUtc, invitation.Id), ValueTuple.Create(afterAtUtc, afterId))
                && !context.PendingTenantOwners.Any(owner => owner.InvitationId == invitation.Id
                    && context.Tenants.Any(tenant => tenant.Id == owner.TenantId && tenant.Status != TenantStatus.Closed)))
            .OrderBy(invitation => invitation.ExpiresAtUtc).ThenBy(invitation => invitation.Id)
            .Select(invitation => new ExpiredInvitationRow(invitation.Id, invitation.MemberId, invitation.Destination,
                invitation.ExpiresAtUtc, context.Members.Any(member => member.TenantId == tenantId && member.Id == invitation.MemberId
                    && member.Status == MemberStatus.Invited)))
            .Take(limit)
            .ToArrayAsync(cancellationToken);
    }

    public async Task<bool> DeleteExpiredAsync(Guid invitationId, DateTime expiredBeforeUtc, CancellationToken cancellationToken)
    {
        context.RequireTransaction();
        var tenantId = tenantContext.RequiredTenantId;
        return await context.Database.ExecuteSqlAsync($"""
            DELETE FROM tenant."Invitations"
            WHERE "TenantId" = {tenantId} AND "Id" = {invitationId} AND "Status" = 'Pending' AND "ExpiryRecordedAtUtc" IS NOT NULL
              AND "ExpiresAtUtc" < {expiredBeforeUtc}
            """, cancellationToken) > 0;
    }
}
