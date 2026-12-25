using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Domain.Invitations;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Proyección de alcances de eliminación, sin datos privados ni perfiles de ingreso.</summary>
public interface IAccountDeletionTenantReader
{
    /// <summary>
    /// Une los accesos de la cuenta, también los de una membresía quitada, con las organizaciones que invitaron a uno de sus
    /// <paramref name="destinations"/> y con las <paramref name="organizationIds"/> declaradas. Un espacio personal sale solo de sus accesos.
    /// </summary>
    Task<IReadOnlyList<AccountDeletionTenantRow>> ListAsync(Guid userId, IReadOnlyCollection<InvitationIdentity> destinations,
        IReadOnlyCollection<Guid> organizationIds, CancellationToken ct);
}
