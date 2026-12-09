using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Phones;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Services.Auth;

/// <summary>Normaliza el contacto y resuelve su canal sin conocer módulos; la política de alta pertenece al canal.</summary>
internal sealed class LoginDestinationResolver(IPhoneNumberParser phones, IEnumerable<ILoginCodeChannel> channels)
{
    internal async Task<Result<LoginCodeDestination>> ResolveValidatedAsync<TRequest>(TRequest request,
        IRequestValidator validator, CancellationToken ct) where TRequest : class, ILoginCodeDestinationRequest
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
        return await ResolveAsync(request.Email, request.Phone, request.Channel, ct);
    }

    internal async Task<Result<LoginCodeDestination>> ResolveAsync(string? email, PhoneInputRequest? phone, string? channel, CancellationToken ct)
    {
        var hasEmail = !string.IsNullOrWhiteSpace(email);
        if (hasEmail == (phone is not null))
            return FieldErrors.Validation(("email", ValidationTexts.EmailOrPhone), ("phone", ValidationTexts.EmailOrPhone));
        if (phone is null)
        {
            var parsedEmail = EmailInput.Parse(email, "email");
            if (parsedEmail.IsFailure) return parsedEmail.Error;
            if (channel is not null && channel != LoginCodeChannel.Email) return LoginChannelErrors.Unavailable;
            return await FindAvailableAsync(LoginCodeChannel.Email, ct) is not null
                ? LoginCodeDestination.ForEmail(parsedEmail.Value) : LoginChannelErrors.Unavailable;
        }
        var phoneChannel = await FindAvailableAsync(channel, ct);
        if (phoneChannel?.SupportedMethodType != LoginMethodType.Phone) return LoginChannelErrors.Unavailable;
        var parsed = phones.Parse(phone.Country, phone.Number, PhoneUsage.Mobile);
        return parsed.IsSuccess ? LoginCodeDestination.ForPhone(parsed.Value, channel!) : FieldErrors.On(parsed.Error, "phone");
    }

    internal Task<Result<LoginCodeDestination>> FromMethodAsync(LoginMethod method, CancellationToken ct) =>
        FromContactAsync(method.Type, method.Value, ct);

    internal async Task<Result<LoginCodeDestination>> FromContactAsync(LoginMethodType type, string value, CancellationToken ct)
    {
        if (type == LoginMethodType.Email) return await ResolveAsync(value, null, null, ct);
        foreach (var channel in channels)
            if (channel.SupportedMethodType == type && await channel.IsAvailableAsync(ct))
                return LoginCodeDestination.ForPhone(PhoneNumber.Create(value).Value, channel.Key);
        return LoginChannelErrors.Unavailable;
    }

    private async ValueTask<ILoginCodeChannel?> FindAvailableAsync(string? key, CancellationToken ct)
    {
        var channel = channels.SingleOrDefault(value => value.Key == key);
        return channel is not null && await channel.IsAvailableAsync(ct) ? channel : null;
    }

    internal async Task<Result> ValidateNewAsync(LoginCodeDestination destination, CancellationToken ct)
    {
        var channel = await FindAvailableAsync(destination.Channel, ct);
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
