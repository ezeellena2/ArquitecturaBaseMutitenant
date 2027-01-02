using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.OrganizationSettings;

/// <summary>Serializa el pedido y su cancelación con el cierre, la ficha y la decisión de Plataforma.</summary>
internal sealed class OrganizationModuleWriter(IOrganizationModuleRequestRepository requests, ITenantFeatureRepository features,
    ITenantContext tenant, ITenantReader tenants, OrganizationModuleResolver resolver, TimeProvider clock, IAuditLog audit,
    ILiveNoticeOutbox liveNotices, IDurableIdempotencyWriter idempotency)
{
    internal async Task<Result<ModuleRequestedResponse>> RequestAsync(string key, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        await features.LockForChangeAsync(tenantId, key, ct);
        await requests.LockOfferAsync(key, ct);
        var (manager, rows) = await resolver.ResolveAsync(ct);
        if (manager is not { } actor) return AccessErrors.Wrong;
        var current = rows.SingleOrDefault(item => item.Key == key);
        if (current is null) return TenantFeatureErrors.NotFound;
        if (await tenants.FindByIdAsync(tenantId, ct) is not { Kind: TenantKind.Business, Status: TenantStatus.Active })
            return ModuleRequestErrors.OrganizationUnavailable;
        if (OrganizationModuleStatePolicy.RequestError(current) is { } error) return error;
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (current.Request is { State: ModuleRequestState.Canceled } previous)
        {
            var existing = await requests.FindForUpdateAsync(previous.Id, ct);
            if (existing is null) return ModuleRequestErrors.NotFound;
            var reopened = existing.Reopen(actor, nowUtc);
            if (reopened.IsFailure) return reopened.Error;
            requests.MarkUpdated(existing, previous.Version);
            Record(existing, AuditAction.Updated);
            idempotency.BindReceipt(ActionWriteReceipts.ModuleRequest, existing.Id);
            return new ModuleRequestedResponse(existing.Id);
        }

        var row = ModuleRequest.Create(tenantId, key, actor, nowUtc);
        requests.Add(row);
        Record(row, AuditAction.Created);
        idempotency.BindReceipt(ActionWriteReceipts.ModuleRequest, row.Id);
        liveNotices.Add(LiveNoticeAddress.Platform, new LiveNotice(LiveNoticeKind.PlatformModuleRequest, row.Id));
        return new ModuleRequestedResponse(row.Id);
    }

    internal async Task<Result> CancelAsync(Guid id, string key, uint version, CancellationToken ct)
    {
        await features.LockForChangeAsync(tenant.RequiredTenantId, key, ct);
        if (await resolver.CurrentManagerAsync(ct) is null) return Result.Failure(AccessErrors.Wrong);
        var row = await requests.FindForUpdateAsync(id, ct);
        if (row is null) return Result.Failure(ModuleRequestErrors.NotFound);
        if (row.Version != version) throw new ConcurrencyConflictException();
        var canceled = row.Cancel();
        if (canceled.IsFailure) return canceled;
        requests.MarkUpdated(row, version);
        Record(row, AuditAction.Updated);
        return Result.Success();
    }

    private void Record(ModuleRequest row, AuditAction action) =>
        audit.Record(action, nameof(ModuleRequest), row.Id, new Dictionary<string, object?>
        {
            ["featureKey"] = row.FeatureKey,
            ["state"] = row.State.ToString(),
        });
}
