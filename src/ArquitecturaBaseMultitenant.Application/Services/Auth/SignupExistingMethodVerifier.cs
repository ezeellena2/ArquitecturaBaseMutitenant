using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

using ArquitecturaBaseMultitenant.Application.Services.Identity;

namespace ArquitecturaBaseMultitenant.Application.Services.Auth;

/// <summary>Valida la cuenta existente y confirma su método sin duplicar identidad.</summary>
internal sealed class SignupExistingMethodVerifier(IUserRepository users,
    ILoginMethodRepository methods, ILoginMethodReader methodReader, IUserLookup userLookup,
    LoginMethodLinker linker, LoginMethodAvailabilityPolicy availability)
{
    /// <summary>
    /// ADR 0033: el código va por el canal del destino, también al correo de contacto de un Google, y un método
    /// administrado sirve mientras dure la membresía. Pedir y confirmar miran esta misma regla: un código que se mandó
    /// sirve, aunque el ingreso con Google esté apagado, y uno que se retuvo no se confirma.
    /// </summary>
    internal async Task<bool> CanReceiveCodeAsync(LoginMethodLookup method, CancellationToken cancellationToken)
    {
        var tracked = await methods.GetByIdForUserAsync(method.UserId, method.MethodId, cancellationToken);
        return tracked is not null && await availability.CanReceiveCodeAsync(tracked, [], cancellationToken);
    }

    internal async Task<LoginMethodLookup?> LockAsync(LoginCodeDestination destination, CancellationToken ct)
    {
        await linker.LockDestinationAsync(destination, ct);
        var method = await FindAsync(destination, ct);
        if (method is not null) await methods.LockUserAsync(method.UserId, ct);
        return method;
    }

    /// <summary>
    /// El método verificado que ya tiene el destino: el de su tipo o, para un correo sin método Email verificado, el
    /// Google verificado que lo tiene de contacto (una cuenta solo con Google). Si no hay, el pendiente, si lo hay.
    /// </summary>
    internal async Task<LoginMethodLookup?> FindAsync(LoginCodeDestination destination,
        CancellationToken cancellationToken)
    {
        var type = LoginDestinationResolver.Type(destination);
        var direct = await userLookup.FindMethodAsync(type, destination.Value, cancellationToken);
        if (direct is { VerifiedAtUtc: not null } || type != LoginMethodType.Email) return direct;
        // Sin un Email verificado con ese valor, quien lo tiene verificado lo tiene de contacto de un Google. Un correo
        // verificado es de una sola cuenta (LoginMethodLinker): como SingleOrDefault, falla si la base no lo cumple, en
        // vez de elegir una cuenta, y no manda código ni abre sesión.
        var email = Email.Create(destination.Value).Value;
        var owners = await userLookup.FindVerifiedUsersByEmailAsync(email, cancellationToken);
        if (owners.Count > 1) throw new InvalidOperationException("A verified email belongs to more than one account.");
        if (owners.Count == 0) return direct;
        var google = (await methodReader.ListByUserIdAsync(owners[0], cancellationToken))
            .Where(method => method.Type == LoginMethodType.Google && method.VerifiedAtUtc is not null
                && method.ContactEmail == email)
            .OrderBy(method => method.Id).FirstOrDefault();
        return google is null ? direct : new LoginMethodLookup(google.Id, owners[0], google.VerifiedAtUtc);
    }

    internal async Task RemovePendingAsync(LoginMethodLookup method, CancellationToken cancellationToken)
    {
        if (method.VerifiedAtUtc is not null) return;
        var pending = await methods.GetByIdAsync(method.MethodId, cancellationToken);
        if (pending is not null && pending.VerifiedAtUtc is null) methods.Remove(pending);
    }

    internal async Task<Error?> CheckAccountAsync(Guid userId, CancellationToken cancellationToken)
    {
        var account = await users.GetByIdAsync(userId, cancellationToken);
        if (account is null || account.Status is UserStatus.Suspended or UserStatus.Deleted)
            return AccountErrors.Suspended;
        // ADR 0042: una cuenta de operador no entra por el registro de persona ni de empresa.
        if (account.IsPlatformOperator) return AccessErrors.PlatformOnly;
        return account.Status == UserStatus.PendingDeletion ? AccountErrors.PendingDeletion : null;
    }

    internal async Task<Guid> ConfirmAsync(LoginMethodLookup method, DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        var userId = method.UserId;
        if (method.VerifiedAtUtc is null)
        {
            var tracked = await methods.GetByIdAsync(method.MethodId, cancellationToken)
                ?? throw new InvalidOperationException("The login method disappeared during signup.");
            var linked = await linker.VerifyAsync(tracked, nowUtc, cancellationToken);
            if (linked.IsFailure) throw new InvalidOperationException("Signup ownership changed under the identity lock.");
        }

        return userId;
    }
}
