using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Invitations;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

/// <summary>Prepara invitaciones en la transacción vigente; los locks serializan aceptación y destinos compartidos.</summary>
internal sealed class InvitationRepository(ApplicationDbContext context, ITenantContext tenantContext) : IInvitationRepository
{
    public Task LockAsync(Guid invitationId, CancellationToken cancellationToken) =>
        context.AcquireAdvisoryLocksAsync([InvitationKey(tenantContext.RequiredTenantId, invitationId)], cancellationToken);

    public Task LockDestinationAsync(InvitationIdentity destination, CancellationToken cancellationToken) =>
        context.AcquireAdvisoryLocksAsync([AdvisoryLockKeys.LoginCode(destination)], cancellationToken);

    public Task<InvitationTargetRow?> FindTargetAsync(Guid id, CancellationToken cancellationToken)
    {
        context.RequireTransaction();
        _ = tenantContext.RequiredTenantId;
        return context.Invitations.AsNoTracking().Where(invitation => invitation.Id == id)
            .Select(invitation => new InvitationTargetRow(invitation.Destination, invitation.MemberId))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> ListPendingMemberIdsAsync(IReadOnlyCollection<InvitationIdentity> destinations,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destinations);
        context.RequireTransaction();
        _ = tenantContext.RequiredTenantId;
        if (destinations.Count == 0) return [];
        return await context.Invitations.AsNoTracking().Where(invitation => invitation.Status == InvitationStatus.Pending
            && destinations.Contains(invitation.Destination)).Select(invitation => invitation.MemberId).Distinct()
            .ToArrayAsync(cancellationToken);
    }

    public Task<Invitation?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        context.RequireTransaction();
        _ = tenantContext.RequiredTenantId;
        return context.Invitations.SingleOrDefaultAsync(invitation => invitation.Id == id, cancellationToken);
    }

    public Task<Invitation?> GetPendingByDestinationAsync(InvitationIdentity destination, CancellationToken cancellationToken)
    {
        context.RequireTransaction();
        _ = tenantContext.RequiredTenantId;
        return context.Invitations.SingleOrDefaultAsync(invitation => invitation.Destination == destination
            && invitation.Status == InvitationStatus.Pending, cancellationToken);
    }

    public async Task<IReadOnlyList<Invitation>> ListPendingByDestinationsAsync(
        IReadOnlyCollection<InvitationIdentity> destinations, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destinations);
        context.RequireTransaction();
        _ = tenantContext.RequiredTenantId;
        if (destinations.Count == 0) return [];
        return await context.Invitations.Where(invitation => invitation.Status == InvitationStatus.Pending
            && destinations.Contains(invitation.Destination)).ToArrayAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Invitation>> ListPendingForMemberAsync(Guid memberId,
        CancellationToken cancellationToken)
    {
        if (memberId == Guid.Empty) throw new ArgumentException("A member ID is required.", nameof(memberId));
        context.RequireTransaction();
        _ = tenantContext.RequiredTenantId;
        return await context.Invitations.Where(invitation => invitation.MemberId == memberId
            && invitation.Status == InvitationStatus.Pending).ToArrayAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Invitation>> ListUnrecordedExpiriesAsync(DateTime nowUtc, int limit,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        context.RequireTransaction();
        _ = tenantContext.RequiredTenantId;
        return await UnrecordedExpiries().Where(invitation => invitation.ExpiresAtUtc <= nowUtc)
            .OrderBy(invitation => invitation.ExpiresAtUtc).ThenBy(invitation => invitation.Id)
            .Take(limit).ToArrayAsync(cancellationToken);
    }

    public Task<bool> HasUnrecordedExpiryAsync(DateTime untilUtc, CancellationToken cancellationToken)
    {
        context.RequireTransaction();
        _ = tenantContext.RequiredTenantId;
        return UnrecordedExpiries().AnyAsync(invitation => invitation.ExpiresAtUtc <= untilUtc, cancellationToken);
    }

    public async Task<IReadOnlyList<DateTime>> ListUnrecordedExpiryDatesAsync(CancellationToken cancellationToken)
    {
        context.RequireTransaction();
        _ = tenantContext.RequiredTenantId;
        return await UnrecordedExpiries().Select(invitation => invitation.ExpiresAtUtc).Distinct().ToArrayAsync(cancellationToken);
    }

    // La regla de Invitation.HasUnrecordedExpiry sin la fecha, la misma de IX_Invitations_ExpiryToRecord: pendiente al vencer, aunque
    // después se la haya revocado.
    private IQueryable<Invitation> UnrecordedExpiries() => context.Invitations.Where(invitation => invitation.ExpiryRecordedAtUtc == null
        && (invitation.Status == InvitationStatus.Pending || invitation.Status == InvitationStatus.Revoked
            && invitation.RevokedAtUtc >= invitation.ExpiresAtUtc));

    public async Task<IReadOnlyList<Guid>> ClaimUnrecordedExpiriesAsync(IReadOnlyCollection<Guid> invitationIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(invitationIds);
        context.RequireTransaction();
        var tenantId = tenantContext.RequiredTenantId;
        Guid[] ids = [.. invitationIds.Distinct().Order()];
        string[] keys = [.. ids.Select(id => InvitationKey(tenantId, id))];
        // Primero el lock de la invitación, que tiene quien la está aceptando, revocando o registrando, y recién después la fila, solo de
        // las que consiguió: con la fila y sin el lock, quien lo tiene la saltearía y no la registraría nadie. El orden lo fija el CTE: con
        // el lock en el filtro de una subconsulta lo decidiría el optimizador. La fila hace releer lo último que se confirmó. Ninguno de
        // los dos espera: así no se cruza con quien ya tiene tomadas otras.
        return await context.Database.SqlQuery<Guid>($"""
            WITH attempts AS MATERIALIZED (
                SELECT wanted.id, pg_try_advisory_xact_lock(hashtextextended(wanted.key, 0)) AS locked
                FROM unnest({ids}, {keys}) WITH ORDINALITY AS wanted(id, key, position) ORDER BY wanted.position
            )
            SELECT invitation."Id" AS "Value" FROM tenant."Invitations" invitation
            JOIN attempts ON attempts.id = invitation."Id" AND attempts.locked
            WHERE invitation."TenantId" = {tenantId} AND invitation."ExpiryRecordedAtUtc" IS NULL
              AND (invitation."Status" = 'Pending' OR invitation."RevokedAtUtc" >= invitation."ExpiresAtUtc")
            ORDER BY invitation."Id" FOR UPDATE OF invitation SKIP LOCKED
            """).ToArrayAsync(cancellationToken);
    }

    public void Add(Invitation invitation)
    {
        ArgumentNullException.ThrowIfNull(invitation);
        context.RequireTransaction();
        _ = tenantContext.RequiredTenantId;
        context.Invitations.Add(invitation);
    }

    private static string InvitationKey(Guid tenantId, Guid invitationId) =>
        AdvisoryLockKeys.For(tenantId, "invitation", invitationId);
}
