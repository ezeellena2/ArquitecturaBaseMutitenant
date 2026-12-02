using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Persiste la autorización OpenID Connect que vincula sesión, cuenta, acceso, cliente y tenant para la emisión de tokens.</summary>
public interface IConnectAuthorizationStore
{
    Task<ConnectAuthorizationValidation> LockActiveSessionAsync(Guid userId, Guid? tenantId, string securityStamp,
        CancellationToken cancellationToken);

    Task<string> CreateAsync(Guid userId, Access access, Guid? tenantId,
        string sessionId, string clientId, IReadOnlyCollection<string> scopes,
        CancellationToken cancellationToken);
}

/// <summary>Resultado de validar y bloquear con FOR SHARE la cuenta y organización activas antes de crear una autorización OIDC.</summary>
public enum ConnectAuthorizationValidation
{
    Valid,
    InvalidSession,
    InactiveTenant,
}
