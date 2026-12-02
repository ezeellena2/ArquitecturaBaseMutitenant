using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Services.OrganizationSettings;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>
/// Quita, dentro de la transacción de <see cref="PlatformOperatorService"/>, lo que depende de que la cuenta sea operadora:
/// deja de serlo; sus métodos verificados de un dominio ya verificado pasan a estar administrados por esa organización, como
/// los de cualquier cuenta (KAN-46); lo que tenía tomado en los módulos queda libre (KAN-82), y se cierran sus sesiones.
/// </summary>
internal sealed class PlatformOperatorAccessRemover(IUserRepository users, LoginMethodDomainLinker emailDomains,
    PlatformAccessNotifier access, ISignInService sessions)
{
    internal async Task RemoveAsync(Guid accountId, CancellationToken ct)
    {
        await users.SetPlatformOperatorAsync(accountId, false, ct);
        // Primero los locks de cada dominio, en orden, como OrganizationDomainVerifier; después, los de cada módulo al soltar.
        await emailDomains.AssignAccountAsync(accountId, ct);
        await access.OperatorAccessChangedAsync(accountId, [], ct);
        await sessions.RevokeSessionsAsync(accountId, ct);
    }
}
