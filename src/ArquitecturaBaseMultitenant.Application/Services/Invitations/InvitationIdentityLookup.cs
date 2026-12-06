using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Invitations;

namespace ArquitecturaBaseMultitenant.Application.Services.Invitations;

/// <summary>
/// Lo que cambia entre una invitación por correo y una por teléfono al buscar a su dueño y al tomar el lock de identidad.
/// Un teléfono verificado es de una sola cuenta; un correo puede estar en más de una (y entonces nadie elige).
/// </summary>
internal static class InvitationIdentityLookup
{
    internal static async Task<IReadOnlyList<Guid>> FindOwnersAsync(this IUserLookup lookup, InvitationIdentity destination, CancellationToken ct) =>
        destination.Email is { } email ? await lookup.FindVerifiedUsersByEmailAsync(email, ct)
            : await lookup.FindVerifiedUserIdAsync(LoginMethodType.Phone, destination.Value, ct) is { } owner ? [owner] : [];

    /// <summary>
    /// Los dueños que deciden quién acepta una invitación. Con un correo verificado en varias cuentas, las que ya empezaron
    /// su baja no cuentan, como al emitirla (KAN-301): así emitir y aceptar eligen la misma cuenta y la que queda no espera
    /// a que la baja de la otra termine (KAN-397). Solo desempata: con un único dueño, o si todos están en baja, la lista
    /// queda igual, y la aceptación responde por el estado de esa cuenta sin ofrecer otra con un correo que todavía es suyo.
    /// </summary>
    internal static async Task<IReadOnlyList<Guid>> FindAcceptingOwnersAsync(this IUserLookup lookup, IUserStatusReader accounts,
        InvitationIdentity destination, CancellationToken ct)
    {
        var owners = await lookup.FindOwnersAsync(destination, ct);
        if (owners.Count < 2) return owners;
        var remaining = await accounts.WithoutDeletionStartedAsync(owners, ct);
        return remaining.Count == 0 ? owners : remaining;
    }

    /// <summary>Las cuentas que no empezaron su baja; una que falta cuenta como baja empezada.</summary>
    internal static async Task<IReadOnlyList<Guid>> WithoutDeletionStartedAsync(this IUserStatusReader accounts,
        IReadOnlyList<Guid> owners, CancellationToken ct)
    {
        if (owners.Count == 0) return owners;
        var states = await accounts.ListDeletionStatesAsync(owners, ct);
        if (states.IsFailure) throw new InvalidOperationException("The deletion state of the destination owners could not be read.");
        var deleting = states.Value.Where(state => state.HasDeletionStarted).Select(state => state.UserId).ToHashSet();
        return [.. owners.Where(owner => !deleting.Contains(owner))];
    }

    internal static Task LockIdentityAsync(this IExternalLoginLock locks, InvitationIdentity destination, CancellationToken ct) =>
        destination.Email is { } email ? locks.LockEmailAsync(email, ct) : locks.LockPhoneAsync(destination.Phone!, ct);
}
