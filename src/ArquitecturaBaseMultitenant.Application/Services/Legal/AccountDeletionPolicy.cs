using ArquitecturaBaseMultitenant.Application.Models.Identity;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Legal;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Services.Legal;

/// <summary>Impide pedir la baja cuando la cuenta es operadora, ya está pendiente o no está activa, y dice qué destinos son suyos.</summary>
internal static class AccountDeletionPolicy
{
    internal static Error? CheckRequest(UserAccountRow account)
    {
        if (account.IsPlatformOperator) return AccountDeletionErrors.PlatformOperator;
        if (account.DeletionScheduledForUtc is not null || account.Status == UserStatus.PendingDeletion)
            return AccountDeletionErrors.AlreadyPending;
        return account.Status == UserStatus.Active ? null : AccountErrors.Suspended;
    }

    /// <summary>
    /// Los correos y teléfonos probados de la cuenta, en el orden de sus locks. La baja revoca las invitaciones pendientes a ellos,
    /// así que también dicen qué organizaciones la invitaron.
    /// </summary>
    internal static IReadOnlyList<InvitationIdentity> VerifiedDestinations(IReadOnlyList<LoginMethodRow> methods) =>
    [
        .. methods.Where(method => method.VerifiedAtUtc is not null).Select(Destination).OfType<InvitationIdentity>()
            .DistinctBy(destination => destination.Value).OrderBy(destination => destination.Value, StringComparer.Ordinal),
    ];

    private static InvitationIdentity? Destination(LoginMethodRow method) => method.Type switch
    {
        LoginMethodType.Email => InvitationIdentity.ForEmail(Email.Create(method.Value).Value),
        LoginMethodType.Google when method.ContactEmail is { } contact => InvitationIdentity.ForEmail(contact),
        LoginMethodType.Phone when PhoneNumber.Create(method.Value) is { IsSuccess: true } phone => InvitationIdentity.ForPhone(phone.Value),
        _ => null,
    };
}
