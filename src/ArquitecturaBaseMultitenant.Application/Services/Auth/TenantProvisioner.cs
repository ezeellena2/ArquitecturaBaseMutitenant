using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.Auth;

/// <summary>Prepara tenant, miembros iniciales, roles y configuración de forma idempotente, dentro de la transacción
/// del servicio que lo llama.</summary>
public sealed class TenantProvisioner(
    TenantSpaceProvisioner newTenantProvisioner,
    TenantProvisioningReplayVerifier replayVerifier,
    ITenantContext tenantContext)
{
    /// <summary>Prepara una organización para un Dueño activo o invitado, sin crear identidad ni Personal.</summary>
    public async Task<Result> StageBusinessOwnerAsync(Tenant tenant, TenantSettings settings, Member owner,
        CancellationToken cancellationToken, Guid? primaryCompanyId = null)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(owner);
        if (tenant.Kind != TenantKind.Business || tenantContext.TenantId != tenant.Id
            || tenant.Status is not (TenantStatus.Active or TenantStatus.PendingApproval)
            || owner.Status is not (MemberStatus.Invited or MemberStatus.Active)
            || (owner.TenantId != Guid.Empty && owner.TenantId != tenant.Id))
            return TenantErrors.ProvisioningConflict;
        if (primaryCompanyId == Guid.Empty) return TenantErrors.ProvisioningConflict;
        var existing = await replayVerifier.FindTenantAsync(tenant.Id, cancellationToken);
        if (existing is not null && (existing.Kind != tenant.Kind || existing.Name != tenant.Name
            || existing.Slug != tenant.Slug || existing.Status != tenant.Status))
            return TenantErrors.ProvisioningConflict;
        return await newTenantProvisioner.StageBusinessOwnerAsync(tenant, settings, owner,
            existing is null, primaryCompanyId, cancellationToken);
    }

    public async Task<Result> StageAsync(Tenant tenant, TenantSettings tenantSettings,
        IReadOnlyCollection<Guid> userIds, Guid? businessOwnerUserId, CancellationToken cancellationToken,
        Guid? primaryCompanyId = null)
    {
        TenantSpaceProvisioner.ThrowIfInvalidStage(tenant, tenantSettings, userIds, businessOwnerUserId, primaryCompanyId);
        if (tenantContext.TenantId != tenant.Id)
            return TenantErrors.ProvisioningConflict;

        var existing = await replayVerifier.FindTenantAsync(tenant.Id, cancellationToken);
        if (existing is null)
        {
            newTenantProvisioner.Stage(tenant, tenantSettings, userIds, businessOwnerUserId, primaryCompanyId);
            return Result.Success();
        }

        return await replayVerifier.VerifyReplayAsync(existing, tenant, tenantSettings, userIds,
            businessOwnerUserId, primaryCompanyId, cancellationToken);
    }
}
