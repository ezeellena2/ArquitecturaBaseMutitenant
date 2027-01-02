using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

internal sealed class PlatformScopeAccessService(ICurrentUser currentUser, IPlatformPermissionService permissions,
    ISecurityEventRepository events, IUnitOfWork unitOfWork, TimeProvider clock,
    IRequestInfo requestInfo, ILogger<PlatformScopeAccessService> logger) : IPlatformScopeAccessService
{
    public Task<Result<Guid>> AuthorizeAsync(Guid tenantId, string reason, CancellationToken cancellationToken,
        string permission = PlatformPermissions.Tenants.Manage, SecurityEventChanges? evidence = null) =>
        OperationLog.RunAsync<Guid>(logger, clock, "AuthorizePlatformTenantScope", async () =>
        {
            var verified = await ReadAsync(permission, cancellationToken);
            if (verified.IsFailure) return verified.Error;
            var actorId = verified.Value;
            if (tenantId == Guid.Empty) return TenantErrors.NotFound;
            if (string.IsNullOrWhiteSpace(reason)) return FieldErrors.Validation("reason", ValidationTexts.Required);
            if (reason.Length > TextLimits.Description) return FieldErrors.Validation("reason", ValidationTexts.MaxLength);
            return await unitOfWork.ExecuteInTransactionAsync(_ =>
            {
                events.Add(SecurityEvent.ForPlatformTenantAccess(actorId, tenantId, reason,
                    clock.GetUtcNow().UtcDateTime).WithEvidence(evidence ?? new SecurityEventChanges(), requestInfo.IpAddress));
                return Task.FromResult<Result<Guid>>(actorId);
            }, CommitPolicy.OnSuccess, cancellationToken);
        });

    public Task<Result<Guid>> VerifyAsync(string permission, CancellationToken cancellationToken) =>
        OperationLog.RunQuietAsync<Guid>(logger, clock, "VerifyPlatformTenantScope", () => ReadAsync(permission, cancellationToken));

    private async Task<Result<Guid>> ReadAsync(string permission, CancellationToken cancellationToken) =>
        currentUser.Access == Access.Platform && currentUser.UserId is { } actorId
            && await permissions.HasPermissionAsync(actorId, permission, cancellationToken) ? actorId : AccessErrors.Wrong;
}
