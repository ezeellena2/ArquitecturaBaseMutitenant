using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Identity;
using ArquitecturaBaseMultitenant.Application.Services.Auth;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Services.Identity;

/// <summary>Verifica el código de un destino nuevo y, si la cuenta no tiene principal, lo promueve antes de avisar el cambio.</summary>
internal sealed class LoginMethodVerifier(LoginMethodGuard guard, ILoginMethodRepository methods,
    ILoginCodeRepository codeRepository, LoginCodeVerifier codes, LoginMethodNotifier notifier,
    TimeProvider timeProvider, LoginMethodLinker linker, IUserLookup lookup, LoginDestinationResolver destinations)
{
    internal async Task<bool> IsPhoneAsync(Guid userId, Guid methodId, CancellationToken ct) =>
        (await methods.GetIdentityHintAsync(userId, methodId, ct))?.Type == LoginMethodType.Phone;

    public async Task<Result> VerifyAsync(Guid userId, VerifyLoginMethodRequest request, CancellationToken ct)
    {
        var hint = await methods.GetIdentityHintAsync(userId, request.MethodId, ct);
        if (hint is null || hint.Type is not (LoginMethodType.Email or LoginMethodType.Phone)) return LoginMethodErrors.NotFound;
        await linker.LockMethodAsync(hint, ct);
        var account = await guard.LockAccountAsync(userId, ct);
        if (account.IsFailure) return account.Error;
        var method = await methods.GetByIdForUserAsync(userId, request.MethodId, ct);
        if (method is null || method.Type is not (LoginMethodType.Email or LoginMethodType.Phone)) return LoginMethodErrors.NotFound;
        if (method.VerifiedAtUtc is not null) return LoginMethodErrors.AlreadyVerified;
        var resolved = await destinations.FromMethodAsync(method, ct);
        if (resolved.IsFailure) return resolved.Error;
        var destination = resolved.Value;
        var validNew = await destinations.ValidateNewAsync(destination, ct);
        if (validNew.IsFailure) return validNew.Error;
        await codeRepository.LockDestinationAsync(destination, ct);
        var currentCode = await codeRepository.GetLatestAsync(destination,
            LoginCodePurpose.VerifyDestination, userId, ct);
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        if (currentCode is null || !currentCode.IsActive(nowUtc))
        {
            methods.Remove(method);
            return currentCode is { FailedAttempts: var attempts, MaxAttempts: var maxAttempts }
                && attempts >= maxAttempts
                ? LoginCodeErrors.TooManyAttempts
                : currentCode is { ConsumedAtUtc: not null }
                    ? LoginCodeErrors.AlreadyUsed
                    : LoginCodeErrors.Expired;
        }
        // Revalidación de carrera: si el correo pasó a otra cuenta verificada, su prueba previa falla como inválida.
        var usable = method.Type == LoginMethodType.Email
            ? !(await lookup.FindVerifiedUsersByEmailAsync(Email.Create(method.Value).Value, ct)).Any(id => id != userId)
            : await lookup.FindVerifiedUserIdAsync(method.Type, method.Value, ct) is not { } ownerId || ownerId == userId;
        if (!usable && method.Type == LoginMethodType.Phone) return FieldErrors.On(LoginMethodErrors.PhoneAlreadyUsed, "phone");
        var verified = await codes.VerifyAsync(destination,
            LoginCodePurpose.VerifyDestination, userId, request.Code!, ct, usable);
        if (verified.IsFailure) return verified.Error;
        var linked = await linker.VerifyAsync(method, nowUtc, ct, assignDomain: !account.Value.IsPlatformOperator);
        if (linked.IsFailure) return linked.Error;
        var all = await methods.ListByUserIdAsync(userId, ct);
        await notifier.ChangedAsync(account.Value, all, method, LoginMethodChange.Added, ct);
        return Result.Success();
    }
}
