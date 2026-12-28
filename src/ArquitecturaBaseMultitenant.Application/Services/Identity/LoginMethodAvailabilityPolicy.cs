using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Identity;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Services.Identity;

/// <summary>Decide qué métodos verificados pueden usarse para ingresar o respaldar otro método según canales configurados y membresías activas.</summary>
internal sealed class LoginMethodAvailabilityPolicy(IEnumerable<ILoginCodeChannel> channels,
    IGoogleAvailability google, ILoginMethodMembershipReader memberships)
{
    internal async Task<LoginMethodRow?> FindExportEmailAsync(Guid userId, IReadOnlyList<LoginMethodRow> methods,
        CancellationToken ct)
    {
        foreach (var method in methods.OrderByDescending(item => item.IsPrimary).ThenBy(item => item.Id))
            if (method.Type is LoginMethodType.Email or LoginMethodType.Google
                && await CanReceiveCodeAsync(userId, method, [], ct)) return method;
        return null;
    }

    internal static bool WasVerifiedBeforeSession(LoginMethod method, DateTime? sessionStartedAtUtc) =>
        sessionStartedAtUtc is { Kind: DateTimeKind.Utc } && method.VerifiedAtUtc is { } verifiedAtUtc
        && verifiedAtUtc <= sessionStartedAtUtc;

    public async Task<IReadOnlyList<LoginMethod>> AvailableAsync(IReadOnlyList<LoginMethod> methods, CancellationToken ct)
    {
        var result = new List<LoginMethod>();
        foreach (var method in methods)
            if (await IsAvailableAsync(method, ct)) result.Add(method);
        return result;
    }

    /// <summary>Tipos de método con canal configurado; Plataforma deriva NeedsRecovery en SQL con esta misma regla.</summary>
    public async Task<IReadOnlyCollection<LoginMethodType>> SignInTypesAsync(CancellationToken ct)
    {
        var available = new HashSet<LoginMethodType>();
        if (google.IsEnabled) available.Add(LoginMethodType.Google);
        foreach (var channel in channels)
            if (await channel.IsAvailableAsync(ct)) available.Add(channel.SupportedMethodType);
        return available;
    }

    internal async ValueTask<bool> HasCodeChannelAsync(LoginMethodType type, CancellationToken ct)
    {
        foreach (var channel in channels)
            if (channel.SupportedMethodType == type && await channel.IsAvailableAsync(ct)) return true;
        return false;
    }

    private ValueTask<bool> HasChannelAsync(LoginMethodType type, CancellationToken ct) =>
        type == LoginMethodType.Google ? ValueTask.FromResult(google.IsEnabled) : HasCodeChannelAsync(type, ct);

    /// <summary>El OTP usa el canal de correo; una reserva vigente sólo rehabilita su organización administradora.</summary>
    public async Task<bool> CanReceiveCodeAsync(Guid userId, LoginMethodRow method,
        IReadOnlyCollection<Guid> invitedTenantIds, CancellationToken ct) =>
        method.VerifiedAtUtc is not null && (method.Type != LoginMethodType.Google || method.ContactEmail is not null)
        && await HasCodeChannelAsync(method.Type == LoginMethodType.Google ? LoginMethodType.Email : method.Type, ct)
        && (method.ManagedByTenantId is not { } manager || invitedTenantIds.Contains(manager)
            || await memberships.IsActiveAsync(userId, manager, ct));

    public async Task<bool> CanReceiveCodeAsync(LoginMethod method,
        IReadOnlyCollection<Guid> invitedTenantIds, CancellationToken ct) =>
        method.VerifiedAtUtc is not null && LoginMethodNotifier.Contact(method) is not null
        && await HasCodeChannelAsync(method.Type == LoginMethodType.Google ? LoginMethodType.Email : method.Type, ct)
        && (method.ManagedByTenantId is not { } manager || invitedTenantIds.Contains(manager)
            || await memberships.IsActiveAsync(method.UserId, manager, ct));

    public async Task<bool> IsAvailableAsync(Guid userId, LoginMethodRow method, CancellationToken ct) =>
        method.VerifiedAtUtc is not null && await HasChannelAsync(method.Type, ct)
        && (method.ManagedByTenantId is not { } tenantId || await memberships.IsActiveAsync(userId, tenantId, ct));

    public async Task<bool> IsAvailableAsync(LoginMethod method, CancellationToken ct) =>
        await HasChannelAsync(method.Type, ct) && await IsManagedActiveAsync(method, ct);

    /// <summary>Comprueba verificación y membresía administradora (ADR 0033) cuando el canal ya está verificado por el flujo.</summary>
    public async Task<bool> IsManagedActiveAsync(LoginMethod method, CancellationToken ct)
    {
        var managedActive = method.ManagedByTenantId is not { } tenantId
            || await memberships.IsActiveAsync(method.UserId, tenantId, ct);
        return method.CanSignIn(channelAvailable: true, managedActive);
    }

    public async Task<bool> HasPersonalBackupAsync(Guid userId, IReadOnlyList<LoginMethodRow> methods, CancellationToken ct)
    {
        foreach (var method in methods)
            if (method.IsPersonalBackup && await IsAvailableAsync(userId, method, ct)) return true;
        return false;
    }

    public static Error? CheckRemoval(LoginMethod target, IReadOnlyList<LoginMethod> available)
    {
        var remaining = available.Where(method => method.Id != target.Id).ToArray();
        if (remaining.Length == 0) return LoginMethodErrors.LastMethod;
        return target.IsPersonalBackup && available.Any(method => method.Id == target.Id)
            && remaining.All(method => !method.IsPersonalBackup) ? LoginMethodErrors.LastPersonalMethod : null;
    }
}
