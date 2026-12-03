using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Auth;

/// <summary>Guarda una autorización OpenID Connect para la cuenta, acceso y cliente ya seleccionados; el controller se ocupa de devolverla al protocolo.</summary>
internal sealed class ConnectAuthorizationService(
    IConnectAuthorizationStore store, IUnitOfWork unitOfWork,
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
            return unitOfWork.ExecuteInTransactionAsync<Result<string>>(async ct =>
            {
                var status = await store.LockActiveSessionAsync(userId, tenantId, securityStamp, ct);
                if (status == ConnectAuthorizationValidation.InvalidSession) return UserErrors.NotFound;
                if (status == ConnectAuthorizationValidation.InactiveTenant) return TenantErrors.Suspended;
                return await store.CreateAsync(userId, access, tenantId, sessionId, clientId, scopes, ct);
            }, CommitPolicy.OnSuccess, cancellationToken);
        });
}
