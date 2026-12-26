using ArquitecturaBaseMultitenant.Application.Common.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Invitations;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Services.Invitations;

/// <summary>
/// Encola lo que deja una invitación: su mensaje por el canal disponible, con datos actuales y cultura y zona explícitas, y el aviso de su
/// vencimiento.
/// </summary>
internal sealed class InvitationDeliveryIssuer(IEnumerable<IInvitationChannel> channels, IUserRepository users,
    ILoginMethodReader methods, IPublicOrigin origin, IInvitationReader invitations, ILoginMethodRepository methodLocks,
    InvitationIdentityDefaultsResolver defaults, IMessageQueue queue)
{
    internal async ValueTask<bool> IsAvailableAsync(string key, CancellationToken ct)
    {
        var channel = channels.SingleOrDefault(value => value.Key == key);
        return channel is not null && await channel.IsAvailableAsync(ct);
    }

    /// <summary>Se decide después del lock de identidad y antes de agregar miembro, invitación u outbox.</summary>
    internal async Task<Result<InvitationDeliveryDestination>> ResolveAsync(string key, InvitationIdentity destination,
        Guid? recipientId, CancellationToken ct)
    {
        var channel = channels.SingleOrDefault(value => value.Key == key);
        if (channel is null || !await channel.IsAvailableAsync(ct)) return InvitationErrors.ChannelUnavailable;
        if (channel.SupportedMethodType == LoginMethodType.Email)
            return destination.Email is { } email ? InvitationDeliveryDestination.ForEmail(email) : InvitationErrors.ChannelUnavailable;
        // Una invitación por teléfono (decisión 11 de la E11) va a ese mismo teléfono: es lo que hay que probar.
        if (channel.SupportedMethodType == LoginMethodType.Phone && destination.Phone is { } invitedPhone)
            return InvitationDeliveryDestination.ForPhone(invitedPhone);
        if (channel.SupportedMethodType != LoginMethodType.Phone || recipientId is not { } id)
            return InvitationErrors.ChannelUnavailable;
        await methodLocks.LockUserAsync(id, ct);
        var account = await users.GetByIdAsync(id, ct);
        if (account is null || account.IsPlatformOperator || account.Status != UserStatus.Active)
            return InvitationErrors.ChannelUnavailable;
        var phone = SelectPhone(await methods.ListByUserIdAsync(id, ct));
        return phone is null ? InvitationErrors.ChannelUnavailable : InvitationDeliveryDestination.ForPhone(phone);
    }

    /// <summary>Vence por fecha, sin que nadie haga nada: si llega a esa hora sin aceptarse, este aviso la deja en la auditoría.</summary>
    internal Task ScheduleExpiryAsync(Guid tenantId, DateTime expiresAtUtc, DateTime nowUtc, CancellationToken ct)
    {
        var expiry = CheckInvitationExpiries.For(tenantId, expiresAtUtc);
        return queue.SendAtAsync(expiry, expiry.DueUtc, nowUtc, ct);
    }

    internal static PhoneNumber? SelectPhone(IReadOnlyList<Application.Models.Identity.LoginMethodRow> candidates)
    {
        foreach (var method in candidates.Where(value => value.Type == LoginMethodType.Phone && value.VerifiedAtUtc is not null)
            .OrderByDescending(value => value.IsPrimary).ThenBy(value => value.VerifiedAtUtc).ThenBy(value => value.Id))
        {
            var phone = PhoneNumber.Create(method.Value);
            if (phone.IsSuccess) return phone.Value;
        }
        return null;
    }

    /// <summary>Encola la invitación por su canal y devuelve el id del mensaje de la cola, o null si no salió nada.</summary>
    internal async Task<Guid?> EnqueueAsync(Invitation invitation, TenantRow organization, string token,
        Guid? recipientId, InvitationDeliveryDestination destination, CancellationToken ct,
        TenantSettings? preparedSettings = null, InvitationGrantRow? grant = null)
    {
        var channel = channels.Single(value => value.Key == invitation.Channel);
        var inviter = invitation.InviterUserId is { } inviterId
            ? await users.GetByIdAsync(inviterId, ct) ?? throw new InvalidOperationException("The inviter must exist.")
            : null;
        var (profile, timeZoneId) = await defaults.ReadDeliveryAsync(preparedSettings, inviter?.Culture, inviter?.TimeZoneId, ct);
        _ = origin.Value ?? throw new InvalidOperationException("The public origin is required for invitation links.");
        var url = origin.Absolute(ReturnUrls.InvitationPath) + "#" + token;
        var inviterName = inviter?.Status == UserStatus.Deleted
            ? FormattingTexts.DeletedAccount : inviter?.DisplayName ?? organization.Name;
        var usesEmailCode = recipientId is { } userId && (await methods.ListByUserIdAsync(userId, ct))
            .Any(method => method.Type == LoginMethodType.Email && method.VerifiedAtUtc is not null
                && method.Value == invitation.Destination.Value);
        // Al invitar, la empresa y los roles todavía no están guardados y llegan del llamador; al reenviar, se leen.
        grant ??= await invitations.FindGrantAsync(invitation.MemberId, null, ct);
        return await channel.EnqueueAsync(destination, new InvitationNotice(organization.Name, inviterName,
            invitation.ExpiresAtUtc, timeZoneId, url, usesEmailCode, grant.Companies, grant.Roles), profile, recipientId, ct);
    }
}
