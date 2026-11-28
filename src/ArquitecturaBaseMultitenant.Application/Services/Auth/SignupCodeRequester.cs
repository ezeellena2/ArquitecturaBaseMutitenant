using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Services.Auth;

/// <summary>Aplica la política de alta y encola el código en la transacción del llamador.</summary>
internal sealed class SignupCodeRequester(SignupPolicy policy, LoginCodeIssuer issuer,
    ILoginCodeRepository codes, UserCultureResolver userCultures, IEnumerable<ILoginCodeChannel> channels,
    IUserLookup users, LoginDestinationResolver destinations, SignupExistingMethodVerifier existing)
{
    internal Result<LoginCodeDestination> Resolve(string? email,
        PhoneInputRequest? phone, string? channel) => destinations.Resolve(email, phone, channel);

    internal async Task<Result<RequestLoginCodeResponse>> RequestAsync(SignupRequest request, LoginCodeDestination destination,
        CancellationToken cancellationToken)
    {
        var owner = await existing.LockAsync(destination, cancellationToken);
        await codes.LockDestinationAsync(destination, cancellationToken);
        var allowed = await policy.CanRegisterAsync(cancellationToken);
        if (allowed.IsFailure) return allowed.Error;
        var email = LoginDestinationResolver.Type(destination) == LoginMethodType.Email ? Email.Create(destination.Value).Value : null;
        if (owner is { VerifiedAtUtc: not null } || email is not null && (await users.FindVerifiedUsersByEmailAsync(email, cancellationToken)).Count > 0)
            return FieldErrors.On(email is null ? SignupErrors.PhoneTaken : SignupErrors.EmailTaken, LoginDestinationResolver.Field(destination));
        var validNew = await destinations.ValidateNewAsync(destination, cancellationToken);
        if (validNew.IsFailure) return validNew.Error;

        var issued = await issuer.IssueSignupCodeAsync(destination, cancellationToken);
        if (issued.IsFailure) return issued.Error;

        var culture = await userCultures.ResolveAsync(null, request.Culture, cancellationToken);
        var channel = channels.SingleOrDefault(value => value.Key == destination.Channel && value.IsAvailable);
        if (channel is null) return LoginChannelErrors.Unavailable;
        var admitted = await issuer.AdmitAsync(destination, issued.Value, cancellationToken);
        if (admitted.IsFailure) return admitted.Error;
        await channel.EnqueueSignupAsync(destination.Value, issued.Value.Code, issued.Value.LifetimeMinutes, culture,
            cancellationToken);
        issued.Value.LoginCode.MarkSent(issued.Value.IssuedAtUtc);
        return new RequestLoginCodeResponse(issued.Value.ResendCooldownSeconds);
    }

    internal async Task<Result<RequestLoginCodeResponse>> RequestBusinessSignupAsync(SignupRequest request, LoginCodeDestination destination,
        CancellationToken cancellationToken)
    {
        var owner = await existing.LockAsync(destination, cancellationToken);
        await codes.LockDestinationAsync(destination, cancellationToken);
        var allowed = await policy.CanRegisterBusinessAsync(cancellationToken);
        if (allowed.IsFailure) return allowed.Error;

        if (owner is not { VerifiedAtUtc: not null })
        {
            var validNew = await destinations.ValidateNewAsync(destination, cancellationToken);
            if (validNew.IsFailure) return validNew.Error;
        }
        var ownerId = LoginDestinationResolver.Type(destination) == LoginMethodType.Phone && owner is { VerifiedAtUtc: not null }
            ? (Guid?)owner.UserId : null;
        var issued = await issuer.IssueBusinessSignupCodeAsync(destination, ownerId, cancellationToken);
        if (issued.IsFailure) return issued.Error;

        var culture = await userCultures.ResolveAsync(null, request.Culture, cancellationToken);
        var channel = channels.SingleOrDefault(value => value.Key == destination.Channel && value.IsAvailable);
        if (channel is null) return LoginChannelErrors.Unavailable;
        // ADR 0033: un correo administrado cuya membresía terminó no recibe códigos de alta, sin revelar el motivo.
        if (owner is { VerifiedAtUtc: not null } && !await existing.CanReceiveCodeAsync(owner, cancellationToken))
        {
            var withheld = await issuer.WithholdAsync(destination, issued.Value, cancellationToken);
            if (withheld.IsFailure) return withheld.Error;
            return new RequestLoginCodeResponse(issued.Value.ResendCooldownSeconds);
        }
        var admitted = await issuer.AdmitAsync(destination, issued.Value, cancellationToken);
        if (admitted.IsFailure) return admitted.Error;
        await channel.EnqueueSignupAsync(destination.Value, issued.Value.Code, issued.Value.LifetimeMinutes, culture,
            cancellationToken);
        issued.Value.LoginCode.MarkSent(issued.Value.IssuedAtUtc);
        return new RequestLoginCodeResponse(issued.Value.ResendCooldownSeconds);
    }
}
