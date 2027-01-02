using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>Entra únicamente después del evento confirmado y restaura el alcance al salir.</summary>
internal sealed class PlatformActionGuard(IPlatformScopeAccessService access, ITenantScope tenantScope, ITenantReader tenants)
{
    /// <summary>
    /// Entra a una organización de empresa: un id que no existe, o un espacio personal, responde 404 sin registrar el evento.
    /// </summary>
    internal async Task<Result<Lease>> EnterBusinessAsync(Guid tenantId, string reason, CancellationToken cancellationToken,
        string permission = PlatformPermissions.Tenants.Manage, SecurityEventChanges? evidence = null)
    {
        var tenant = await tenants.FindByIdAsync(tenantId, cancellationToken);
        if (tenant is not { Kind: TenantKind.Business }) return TenantErrors.NotFound;
        var authorized = await access.AuthorizeAsync(tenantId, reason, cancellationToken, permission, evidence);
        if (authorized.IsFailure) return authorized.Error;
        // Ya se leyó que es una organización: sin la clase no se puede crear un dato público, como la página que se bloquea.
        return new Lease(authorized.Value, tenantScope.Enter(tenantId, TenantKind.Business));
    }

    internal async Task<Result<Lease>> EnterAsync(Guid tenantId, string reason, CancellationToken cancellationToken,
        string permission = PlatformPermissions.Tenants.Manage, SecurityEventChanges? evidence = null)
    {
        var authorized = await access.AuthorizeAsync(tenantId, reason, cancellationToken, permission, evidence);
        if (authorized.IsFailure) return authorized.Error;
        return new Lease(authorized.Value, tenantScope.Enter(tenantId));
    }

    internal sealed class Lease(Guid operatorId, IDisposable scope) : IDisposable
    {
        internal Guid OperatorId { get; } = operatorId;
        public void Dispose() => scope.Dispose();
    }
}
