using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Services.Platform;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.Features;

/// <summary>Dentro de la transacción del servicio, modifica una vía y avisa según la vigencia de todas juntas.</summary>
internal sealed class TenantFeatureWriter(ITenantReader tenants, ITenantFeatureRepository features,
    IFeatureCatalog catalog, PlatformAuditWriter audit, ITenantSettingsRepository settings, ITimeZoneService timeZones,
    IEnumerable<IModuleActivationObserver> activationObservers, IPlatformModuleRequestRepository requests, TimeProvider clock)
{
    internal async Task<Result<TenantFeature>> WriteAsync(Guid tenantId, string key, bool enabled, TenantFeatureSource source,
        DateOnly? expiresOn, uint expectedVersion, string reason, (uint? Approved, uint? SelfTrial) seen, CancellationToken ct)
    {
        var definition = catalog.All.SingleOrDefault(row => row.Key == key);
        if (definition is not null) await features.LockForChangeAsync(tenantId, definition.Key, ct);
        var tenant = await tenants.FindByIdAsync(tenantId, ct);
        if (tenant is not { Kind: TenantKind.Business }) return TenantErrors.NotFound;
        if (definition is null) return TenantFeatureErrors.NotFound;
        if (!definition.Supports(tenant.Kind)) return TenantFeatureErrors.InvalidScope;

        if (enabled && tenant.Status != TenantStatus.Active) return ModuleRequestErrors.OrganizationUnavailable;

        // Plan, Manual y Trial comparten la fila editable de la ficha. Cada otra vía tiene la suya.
        var rows = await features.ListForUpdateAsync(tenantId, key, ct);
        var feature = source.IsPlatformManaged()
            ? rows.FirstOrDefault(row => row.Source.IsPlatformManaged())
            : rows.FirstOrDefault(row => row.Source == source);
        if (feature is null && expectedVersion != 0) return TenantFeatureErrors.NotFound;
        if (feature is not null && feature.Version != expectedVersion) throw new ConcurrencyConflictException();

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        // La ficha que apaga o fija una fecha termina también la aprobación y la prueba gratis vigentes, con la versión que vio el operador.
        var ends = new List<TenantFeature>();
        if (source.IsPlatformManaged() && (!enabled || expiresOn.HasValue))
            foreach (var (other, version) in new[] { (TenantFeatureSource.Approved, seen.Approved), (TenantFeatureSource.SelfTrial, seen.SelfTrial) })
            {
                var row = rows.SingleOrDefault(item => item.Source == other && item.IsEnabledAt(nowUtc));
                if (row?.Version != version) throw new ConcurrencyConflictException();
                if (row is not null) ends.Add(row);
            }

        var expiry = await ResolveExpiryAsync(enabled, expiresOn, nowUtc, ct);
        if (expiry.IsFailure) return expiry.Error;

        var wasEnabled = TenantFeatureRow.IsModuleEnabled(rows.Select(TenantFeatureRow.From), key, definition.DefaultEnabled, nowUtc);
        var changes = new SecurityEventChanges();
        var result = Change(tenantId, definition, feature, ends, enabled, source, expiresOn, expiry.Value, nowUtc, expectedVersion, changes);
        if (result.IsFailure) return result.Error;
        if (source.IsPlatformManaged()) await requests.TouchPendingAsync(tenantId, key, ct);
        audit.RecordFeatures(tenantId, reason, changes);
        // Si ninguna vía estaba vigente, solo la que acabamos de escribir puede activar el módulo.
        var activated = !wasEnabled && result.Value.IsEnabledAt(nowUtc);
        await NotifyObserversAsync(tenantId, definition.Key, activated, ct);
        return result;
    }

    /// <summary>
    /// La prueba gratis que empezó la organización, con su propia fila. Quien llama ya tiene los bloqueos y comprobó que el módulo estaba
    /// apagado, así que siempre activa.
    /// </summary>
    internal async Task<Result> GrantTrialAsync(ModuleTrial trial, CancellationToken ct)
    {
        if (await tenants.FindByIdAsync(trial.TenantId, ct) is not { Kind: TenantKind.Business, Status: TenantStatus.Active })
            return ModuleRequestErrors.OrganizationUnavailable;
        var granted = TenantFeature.Create(trial.TenantId, trial.FeatureKey, true, TenantFeatureSource.SelfTrial,
            trial.EndsAtUtc, trial.EndsOn, trial.StartedAtUtc);
        if (granted.IsFailure) return granted.Error;
        features.Add(granted.Value);
        await NotifyObserversAsync(trial.TenantId, trial.FeatureKey, activated: true, ct);
        return Result.Success();
    }

    private async Task<Result<DateTime?>> ResolveExpiryAsync(bool enabled, DateOnly? expiresOn, DateTime nowUtc, CancellationToken ct)
    {
        if (expiresOn is not { } lastDay) return Result.Success<DateTime?>(null);
        var preferences = await settings.GetCurrentAsync(ct);
        if (preferences is null) return SettingsErrors.TenantNotFound;
        // Hoy todavía sirve. Una fecha ya vencida no puede cortar una aprobación ni modificar el pedido pendiente.
        var endUtc = timeZones.GetDayRangeUtc(lastDay, preferences.DefaultTimeZoneId).EndUtc;
        if (enabled && endUtc <= nowUtc) return ModuleRequestErrors.ExpiryInPast;
        return Result.Success<DateTime?>(endUtc);
    }

    private async Task NotifyObserversAsync(Guid tenantId, string key, bool activated, CancellationToken ct)
    {
        foreach (var observer in activationObservers)
        {
            await observer.OnModuleChangedAsync(tenantId, key, ct);
            if (activated) await observer.OnModuleActivatedAsync(tenantId, key, ct);
        }
    }

    private Result<TenantFeature> Change(Guid tenantId, FeatureDefinition definition, TenantFeature? feature,
        List<TenantFeature> ends, bool enabled, TenantFeatureSource source, DateOnly? expiresOn, DateTime? expiresAtUtc,
        DateTime nowUtc, uint expectedVersion, SecurityEventChanges changes)
    {
        var key = definition.Key;
        var previousEnabled = feature?.Enabled ?? definition.DefaultEnabled;
        var previousSource = feature?.Source;
        var previousExpiry = feature?.ExpiresAtUtc;
        if (feature is null)
        {
            var created = TenantFeature.Create(tenantId, key, enabled, source, expiresAtUtc, expiresOn, nowUtc);
            if (created.IsFailure) return created.Error;
            feature = created.Value;
            features.Add(feature);
        }
        else
        {
            var update = feature.Update(enabled, source, expiresAtUtc, expiresOn, nowUtc);
            if (update.IsFailure) return update.Error;
            features.MarkUpdated(feature, expectedVersion);
        }

        var prefix = "features." + definition.Key + ".";
        changes.AddBoolean(prefix + "enabled", previousEnabled, feature.Enabled);
        changes.AddEnum<TenantFeatureSource>(prefix + "source", previousSource, feature.Source);
        changes.AddUtc(prefix + "expiresAtUtc", previousExpiry, feature.ExpiresAtUtc);
        foreach (var other in ends)
        {
            var end = other.Update(false, other.Source, null, null, nowUtc);
            if (end.IsFailure) return end.Error;
            features.MarkUpdated(other, other.Version);
            changes.AddBoolean(prefix + (other.Source == TenantFeatureSource.Approved ? "approved.enabled" : "selfTrial.enabled"), true, false);
        }
        return feature;
    }
}
