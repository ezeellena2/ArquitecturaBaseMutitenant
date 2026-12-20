using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Auth;

/// <summary>
/// Guarda una autorización OpenID Connect para la cuenta, acceso y cliente ya seleccionados; el controller se ocupa de
/// devolverla al protocolo. KAN-739: una sesión del navegador cerrada con «Salir» no crea otra, aunque su cookie siga viva
/// en otra pestaña; el lock de la sesión la ordena con el cierre (<see cref="Interfaces.Integrations.Identity.ITokenRevoker.RevokeSessionAsync"/>).
/// </summary>
internal sealed class ConnectAuthorizationService(
    IConnectAuthorizationStore store, IClosedBrowserSessionRepository closedSessions, ISecureTokenGenerator hashes,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider, ILogger<ConnectAuthorizationService> logger) : IConnectAuthorizationService
{
    public Task<Result<string>> CreateAsync(Guid userId, Access access, Guid? tenantId,
        string sessionId, string securityStamp, string clientId, IReadOnlyCollection<string> scopes,
        CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, timeProvider, "CreateConnectAuthorization", () =>
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
            ArgumentException.ThrowIfNullOrWhiteSpace(securityStamp);
            ArgumentException.ThrowIfNullOrWhiteSpace(clientId);
            var sessionIdHash = hashes.Hash(sessionId);
            return unitOfWork.ExecuteInTransactionAsync<Result<string>>(async ct =>
            {
                await closedSessions.LockAsync(sessionIdHash, ct);
                if (await closedSessions.IsClosedAsync(sessionIdHash, ct)) return UserErrors.NotFound;
                var status = await store.LockActiveSessionAsync(userId, tenantId, securityStamp, ct);
                if (status == ConnectAuthorizationValidation.InvalidSession) return UserErrors.NotFound;
                if (status == ConnectAuthorizationValidation.InactiveTenant) return TenantErrors.Suspended;
                return await store.CreateAsync(userId, access, tenantId, sessionId, clientId, scopes, ct);
            }, CommitPolicy.OnSuccess, cancellationToken);
        });
}
