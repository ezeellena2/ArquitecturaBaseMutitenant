using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>La decisión, la vía aprobada y ambas auditorías se confirman juntas. La organización solo ve el motivo público.</summary>
internal sealed class ModuleRequestDecisionWriter(ITenantFeatureRepository features, IModuleOfferRepository offers,
    IPlatformModuleRequestRepository requests, ITenantReader tenants, ModuleRequestPeriodPolicy period,
    TenantFeatureWriter writer, PlatformAuditWriter audit, ModuleRequestNotifier notifier, TimeProvider clock)
{
    internal async Task<Result<ModuleRequest>> DecideAsync(Guid id, Guid tenantId, FeatureDefinition module, Guid operatorId,
        uint version, string reason, bool approve, DateOnly? expiresOn, CancellationToken ct)
    {
        await features.LockForChangeAsync(tenantId, module.Key, ct);
        var offer = approve ? await offers.FindForUpdateAsync(module.Key, ct) : null;
        var request = await requests.GetForDecisionAsync(id, tenantId, module.Key, ct);
        if (request is null) return ModuleRequestErrors.NotFound;
        if (request.Version != version) throw new ConcurrencyConflictException();
        if (request.State != ModuleRequestState.Pending) return ModuleRequestErrors.NotPending;
        var organization = await tenants.FindByIdAsync(tenantId, ct);
        if (organization is not { Kind: TenantKind.Business }) return TenantErrors.NotFound;
        if (organization.Status == TenantStatus.Closed || approve && organization.Status != TenantStatus.Active)
            return ModuleRequestErrors.OrganizationUnavailable;
        if (approve && offer is not { IsOffered: true }) return ModuleRequestErrors.NotAllowed;

        var rows = await features.ListForUpdateAsync(tenantId, module.Key, ct);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var (wasOn, end) = OrganizationModuleStatePolicy.Effective(module, rows.Select(TenantFeatureRow.From).ToArray(), nowUtc);
        var zone = await period.CheckEndAsync(expiresOn, wasOn, end, nowUtc, ct);
        if (zone.IsFailure) return zone.Error;
        if (approve)
        {
            var approved = rows.SingleOrDefault(row => row.Source == TenantFeatureSource.Approved);
            var saved = await writer.WriteAsync(tenantId, module.Key, true, TenantFeatureSource.Approved,
                expiresOn, approved?.Version ?? 0, reason, seen: default, ct);
            if (saved.IsFailure) return saved.Error;
        }
        var decision = approve
            ? request.Approve(operatorId, nowUtc, reason, expiresOn)
            : request.Reject(operatorId, nowUtc, reason);
        if (decision.IsFailure) return decision.Error;
        audit.RecordModuleDecision(request, reason);
        await notifier.NotifyAsync(request, organization, zone.Value, wasOn, ct);
        return request;
    }
}
