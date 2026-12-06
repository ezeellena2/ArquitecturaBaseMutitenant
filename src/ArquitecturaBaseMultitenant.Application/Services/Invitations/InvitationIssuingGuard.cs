using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Invitations;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.Invitations;

/// <summary>Serializa destinos compartidos y comprueba organización y dueño sin crear identidades.</summary>
internal sealed class InvitationIssuingGuard(IUserLookup lookup, IExternalLoginLock loginLock,
    IInvitationRepository invitations, ITenantRepository tenants, ILoginMethodRepository accountLocks,
    IUserStatusReader accounts)
{
    internal async Task<Result<(TenantRow Organization, Guid? UserId)>> CheckAsync(
        Guid tenantId, IssueInvitationRequest request, CancellationToken ct)
    {
        var owners = await LockAsync(request.Destination, ct);
        var tenant = await tenants.GetByIdAsync(tenantId, ct);
        if (tenant is null || tenant.Kind != TenantKind.Business) return InvitationErrors.Invalid;
        if (tenant.Status != TenantStatus.Active) return tenant.Status switch
        {
            TenantStatus.Suspended => TenantErrors.Suspended,
            TenantStatus.PendingApproval => TenantErrors.PendingApproval,
            TenantStatus.Provisioning => TenantErrors.Provisioning,
            _ => TenantErrors.Closed,
        };
        if (owners.Count > 1) return InvitationErrors.WrongAccount;
        return (new TenantRow(tenant.Id, tenant.Kind, tenant.Status, tenant.Name, tenant.Slug), owners.Count == 0 ? null : owners[0]);
    }

    /// <summary>
    /// Serializa el destino y devuelve las cuentas que ya lo tienen y no empezaron su baja. Toma los locks en el orden de
    /// la aceptación y de la baja de una cuenta: la identidad externa, las cuentas dueñas y recién después las invitaciones
    /// del destino. Una cuenta con la baja ya empezada no se ata a la invitación, como si el destino no tuviera dueño: la baja
    /// pudo limpiar esta organización y seguir con otras, y al terminar la invitación apuntaría a una cuenta borrada
    /// (KAN-301). La que está en plazo de gracia todavía puede cancelarla, así que sigue contando como dueña.
    /// </summary>
    internal async Task<IReadOnlyList<Guid>> LockAsync(InvitationIdentity destination, CancellationToken ct)
    {
        await LockDestinationAsync(destination, ct);
        // Con el lock de identidad no aparece otro dueño, pero el cierre de una baja pudo borrar sus métodos antes de soltar
        // la cuenta: se vuelve a buscar. El lease de la baja se toma antes de limpiar cada organización con el lock de la
        // cuenta, así que leerlo con ese lock alcanza: si todavía no está, esta organización se limpia después del commit.
        var owners = await lookup.FindOwnersAsync(destination, ct);
        if (owners.Count == 0) return owners;
        var states = await accounts.ListDeletionStatesAsync(owners, ct);
        if (states.IsFailure) throw new InvalidOperationException("The deletion state of the destination owners could not be read.");
        var deleting = states.Value.Where(state => state.HasDeletionStarted).Select(state => state.UserId).ToHashSet();
        return [.. owners.Where(owner => !deleting.Contains(owner))];
    }

    /// <summary>
    /// Solo los locks de <see cref="LockAsync"/>, en su orden, sin decidir a qué cuenta se ata: para quien cambia una
    /// invitación del destino sin emitir otra, como revocarla, que no depende del estado de la baja de los dueños.
    /// </summary>
    internal async Task LockDestinationAsync(InvitationIdentity destination, CancellationToken ct)
    {
        await loginLock.LockIdentityAsync(destination, ct);
        foreach (var owner in (await lookup.FindOwnersAsync(destination, ct)).Order())
            await accountLocks.LockUserAsync(owner, ct);
        await invitations.LockDestinationAsync(destination, ct);
    }
}
