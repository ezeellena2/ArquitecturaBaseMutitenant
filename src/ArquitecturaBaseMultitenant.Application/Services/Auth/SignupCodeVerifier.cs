using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Legal;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Services.Auth;

/// <summary>Bloquea, relee y verifica el código antes de registrar o confirmar una cuenta.</summary>
internal sealed class SignupCodeVerifier(LoginCodeAttemptVerifier verifier, SignupPolicy policy, SignupAccountRegistrar registrar,
    SignupExistingMethodVerifier existingMethods, ILoginAuditRepository audits,
    ISignInService signIn, TimeProvider timeProvider, LoginDestinationResolver destinations)
{
    internal Task<Result<LoginCodeDestination>> ResolveAsync(string? email,
        PhoneInputRequest? phone, string? channel, CancellationToken ct) => destinations.ResolveAsync(email, phone, channel, ct);

    internal async Task<Result<Guid>> VerifyAsync(VerifySignupRequest request, LoginCodeDestination destination, PersonalSpaceDraft draft,
        CancellationToken cancellationToken)
    {
        var attemptedMethod = await existingMethods.LockAsync(destination, cancellationToken);
        if (LoginDestinationResolver.Type(destination) == LoginMethodType.Phone && attemptedMethod is { VerifiedAtUtc: not null })
            return Fail(destination, attemptedMethod.UserId, FieldErrors.On(SignupErrors.PhoneTaken, "phone"));
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var verified = await verifier.VerifyAsync(destination, LoginCodePurpose.Signup,
            requestedByUserId: null, request.Code!, VerifiedOwner(attemptedMethod), cancellationToken);
        if (verified.IsFailure) return Fail(destination, attemptedMethod?.UserId, verified.Error);

        var method = await existingMethods.FindAsync(destination, cancellationToken);
        Guid userId;
        if (method is null || method.VerifiedAtUtc is null)
        {
            var validNew = await destinations.ValidateNewAsync(destination, cancellationToken);
            if (validNew.IsFailure) return Fail(destination, null, validNew.Error);
            var allowed = await policy.CanRegisterAsync(cancellationToken);
            if (allowed.IsFailure) return Fail(destination, null, allowed.Error);
            (LegalDocument Terms, LegalDocument Privacy) documents =
                await registrar.GetCurrentLegalAsync(nowUtc, cancellationToken);
            if (method is not null)
                await existingMethods.RemovePendingAsync(method, cancellationToken);
            userId = await registrar.RegisterAsync(destination, draft, nowUtc,
                documents.Terms, documents.Privacy, cancellationToken);
        }
        else
        {
            var confirmed = await ConfirmExistingAsync(destination, method, nowUtc, cancellationToken);
            if (confirmed.IsFailure) return confirmed;
            userId = confirmed.Value;
        }

        audits.Add(LoginAudit.Success(userId, destinations.AuditMethod(destination), nowUtc));
        return userId;
    }

    internal async Task<Result<Guid>> VerifyBusinessAsync(VerifySignupRequest request, LoginCodeDestination destination, PersonalSpaceDraft defaults,
        CancellationToken cancellationToken)
    {
        var attemptedMethod = await existingMethods.LockAsync(destination, cancellationToken);
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var allowed = await policy.CanRegisterBusinessAsync(cancellationToken);
        if (allowed.IsFailure) return Fail(destination, null, allowed.Error);

        var ownerId = LoginDestinationResolver.Type(destination) == LoginMethodType.Phone && attemptedMethod is { VerifiedAtUtc: not null }
            ? (Guid?)attemptedMethod.UserId : null;
        var verified = await verifier.VerifyAsync(destination, LoginCodePurpose.BusinessSignup,
            ownerId, request.Code!, VerifiedOwner(attemptedMethod), cancellationToken);
        if (verified.IsFailure) return Fail(destination, attemptedMethod?.UserId, verified.Error);

        var method = await existingMethods.FindAsync(destination, cancellationToken);
        Guid userId;
        if (method is null || method.VerifiedAtUtc is null)
        {
            var validNew = await destinations.ValidateNewAsync(destination, cancellationToken);
            if (validNew.IsFailure) return Fail(destination, null, validNew.Error);
            var documents = await registrar.GetCurrentLegalAsync(nowUtc, cancellationToken);
            if (method is not null) await existingMethods.RemovePendingAsync(method, cancellationToken);
            userId = await registrar.RegisterBusinessAsync(destination, defaults, nowUtc,
                documents.Terms, documents.Privacy, cancellationToken);
        }
        else
        {
            var confirmed = await ConfirmExistingAsync(destination, method, nowUtc, cancellationToken);
            if (confirmed.IsFailure) return confirmed;
            userId = confirmed.Value;
            var documents = await registrar.GetCurrentLegalAsync(nowUtc, cancellationToken);
            await registrar.AcceptCurrentLegalAsync(userId, documents.Terms, documents.Privacy,
                nowUtc, cancellationToken);
        }

        audits.Add(LoginAudit.Success(userId, destinations.AuditMethod(destination), nowUtc));
        return userId;
    }

    /// <summary>
    /// El destino ya verificado en una cuenta: el código la confirma si no está bloqueada, sigue activa y el método sigue
    /// libre, igual en el registro personal y en el de empresa.
    /// </summary>
    private async Task<Result<Guid>> ConfirmExistingAsync(LoginCodeDestination destination, LoginMethodLookup method,
        DateTime nowUtc, CancellationToken cancellationToken)
    {
        if (await signIn.IsLockedOutAsync(method.UserId, cancellationToken))
            return Fail(destination, method.UserId, AccountErrors.LockedOut);
        if (await existingMethods.CheckAccountAsync(method.UserId, cancellationToken) is { } accountError)
            return Fail(destination, method.UserId, accountError);
        if (!await existingMethods.CanReceiveCodeAsync(method, cancellationToken))
            return Fail(destination, method.UserId, LoginCodeErrors.Invalid(attemptsLeft: null));
        var userId = await existingMethods.ConfirmAsync(method, nowUtc, cancellationToken);
        await signIn.ResetFailedAttemptsAsync(userId, cancellationToken);
        return userId;
    }

    // B4: el bloqueo es de la cuenta que el código abriría. Con el destino solo pendiente en otra cuenta, el código crea
    // una nueva: ni sus fallos ni el bloqueo de esa otra cuenta cuentan.
    private static Guid? VerifiedOwner(LoginMethodLookup? method) =>
        method is { VerifiedAtUtc: not null } ? method.UserId : null;

    private Error Fail(LoginCodeDestination destination, Guid? userId, Error error)
    {
        audits.Add(LoginAudit.Failure(userId, destinations.AuditMethod(destination), error,
            timeProvider.GetUtcNow().UtcDateTime));
        return error;
    }
}
