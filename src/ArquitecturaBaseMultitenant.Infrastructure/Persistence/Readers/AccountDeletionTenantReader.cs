using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>
/// Proyecta los espacios a los que entra una baja, sin leer datos privados. Los accesos son el reflejo de las membresías y conservan
/// las quitadas; las invitaciones pendientes, vencidas o no, tienen su índice por destino.
/// </summary>
internal sealed class AccountDeletionTenantReader(ApplicationDbContext context) : IAccountDeletionTenantReader
{
    public async Task<IReadOnlyList<AccountDeletionTenantRow>> ListAsync(Guid userId, IReadOnlyCollection<InvitationIdentity> destinations,
        IReadOnlyCollection<Guid> organizationIds, CancellationToken ct)
    {
        var own = await context.UserTenantAccesses.AsNoTracking().Where(access => access.UserId == userId)
            .Select(access => access.TenantId).ToArrayAsync(ct);
        var inviting = destinations.Count == 0 ? [] : await context.LoginInvitations.AsNoTracking()
            .Where(invitation => destinations.Contains(invitation.Destination))
            .Select(invitation => invitation.TenantId).Distinct().ToArrayAsync(ct);
        Guid[] candidates = [.. own.Union(inviting).Union(organizationIds)];
        // La baja cierra el espacio personal al que entra: el de otra persona no pasa aunque alguien lo declare.
        return await context.Tenants.AsNoTracking()
            .Where(tenant => candidates.Contains(tenant.Id) && (tenant.Kind == TenantKind.Business || own.Contains(tenant.Id)))
            .OrderBy(tenant => tenant.Kind).ThenBy(tenant => tenant.Id)
            .Select(tenant => new AccountDeletionTenantRow(tenant.Id, tenant.Kind)).ToArrayAsync(ct);
    }
}
