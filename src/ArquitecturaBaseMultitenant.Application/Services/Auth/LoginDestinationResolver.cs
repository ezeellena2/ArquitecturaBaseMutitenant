using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Phones;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Services.Auth;

/// <summary>Normaliza el contacto y resuelve su canal sin conocer módulos; la política de alta pertenece al canal.</summary>
internal sealed class LoginDestinationResolver(IPhoneNumberParser phones, IEnumerable<ILoginCodeChannel> channels)
{
    internal Result<LoginCodeDestination> Resolve(string? email, PhoneInputRequest? phone, string? channel)
    {
        var hasEmail = !string.IsNullOrWhiteSpace(email);
        if (hasEmail == (phone is not null))
            return FieldErrors.Validation(("email", ValidationTexts.EmailOrPhone), ("phone", ValidationTexts.EmailOrPhone));
        if (phone is null)
        {
            var parsedEmail = Email.Create(email);
            if (parsedEmail.IsFailure) return FieldErrors.Validation("email", ValidationTexts.EmailInvalid);
            if (channel is not null && channel != LoginCodeChannel.Email) return LoginChannelErrors.Unavailable;
            return channels.Any(value => value.Key == LoginCodeChannel.Email && value.IsAvailable)
                ? LoginCodeDestination.ForEmail(parsedEmail.Value) : LoginChannelErrors.Unavailable;
        }
        if (!channels.Any(value => value.Key == channel && value.SupportedMethodType == LoginMethodType.Phone && value.IsAvailable))
            return LoginChannelErrors.Unavailable;
        var parsed = phones.Parse(phone.Country, phone.Number, PhoneUsage.Mobile);
        return parsed.IsSuccess ? LoginCodeDestination.ForPhone(parsed.Value, channel!) : FieldErrors.On(parsed.Error, "phone");
    }

    internal Result<LoginCodeDestination> FromMethod(LoginMethod method) => FromContact(method.Type, method.Value);

    internal Result<LoginCodeDestination> FromContact(LoginMethodType type, string value)
    {
        if (type == LoginMethodType.Email) return Resolve(value, null, null);
        var channel = channels.FirstOrDefault(channel => channel.SupportedMethodType == type && channel.IsAvailable);
        return channel is null ? LoginChannelErrors.Unavailable
            : LoginCodeDestination.ForPhone(PhoneNumber.Create(value).Value, channel.Key);
    }

    internal async Task<Result> ValidateNewAsync(LoginCodeDestination destination, CancellationToken ct)
    {
        var channel = channels.SingleOrDefault(value => value.Key == destination.Channel && value.IsAvailable);
        if (channel is null) return LoginChannelErrors.Unavailable;
        var valid = await channel.ValidateNewDestinationAsync(destination, null, ct);
        return valid.IsFailure ? FieldErrors.On(valid.Error, Field(destination)) : Result.Success();
    }

    internal LoginAuditMethod AuditMethod(LoginCodeDestination destination) =>
        channels.Single(channel => channel.Key == destination.Channel).AuditMethod;

    internal static LoginMethodType Type(LoginCodeDestination destination) => destination.Channel == LoginCodeChannel.Email ? LoginMethodType.Email : LoginMethodType.Phone;
    /// <summary>El destino del código como identidad de una invitación: lo que la ADR 0047 acepta al probarlo.</summary>
    internal static ArquitecturaBaseMultitenant.Domain.Invitations.InvitationIdentity Identity(LoginCodeDestination destination) =>
        Type(destination) == LoginMethodType.Email
            ? ArquitecturaBaseMultitenant.Domain.Invitations.InvitationIdentity.ForEmail(Email.Create(destination.Value).Value)
            : ArquitecturaBaseMultitenant.Domain.Invitations.InvitationIdentity.ForPhone(PhoneNumber.Create(destination.Value).Value);
    internal static string Field(LoginCodeDestination destination) => Type(destination) == LoginMethodType.Email ? "email" : "phone";
    internal static LoginMethod Create(Guid userId, LoginCodeDestination destination) => Type(destination) == LoginMethodType.Email
        ? LoginMethod.CreateEmail(userId, Email.Create(destination.Value).Value)
        : LoginMethod.CreatePhone(userId, PhoneNumber.Create(destination.Value).Value);
}
