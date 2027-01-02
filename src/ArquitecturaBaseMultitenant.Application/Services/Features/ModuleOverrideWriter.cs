using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Services.Features;

/// <summary>Relee el límite y la excepción bajo bloqueo, calcula el fin local exclusivo y registra el cambio.</summary>
internal sealed class ModuleOverrideWriter(ITenantLimitOverrideRepository overrides, ModuleLimitResolver resolver,
    ITenantSettingsRepository settings, ITenantReader tenants, ITimeZoneService zones, ISecurityEventRepository events,
    IRequestInfo request, TimeProvider clock)
{
    internal async Task<Result<TenantLimitOverride>> WriteAsync(Guid tenantId, string key, ModuleLimitValue? value, DateOnly? expiresOn,
        uint version, string reason, Guid operatorId, CancellationToken ct)
    {
        var definition = resolver.FindForModule(ModuleLimitDefinition.FeatureKeyOf(key), key);
        if (definition is null) return TenantFeatureErrors.NotFound;
        var row = await overrides.FindForUpdateAsync(tenantId, key, ct);
        if (await tenants.FindByIdAsync(tenantId, ct) is not { Kind: TenantKind.Business }) return TenantErrors.NotFound;
        if (row is not null && (row.TenantId != tenantId || row.LimitKey != key))
            throw Invariant.Broken("Unexpected limit override scope.");
        if ((row?.Version ?? 0) != version) return RequestErrors.ConcurrencyConflict;
        var before = row is { Currency: null } ? checked((int)row.Value) : (int?)null;
        // La moneda anterior es la que se guardó, incluso si cambió el máximo de Plataforma.
        var previousBudget = row?.Currency is { } currency ? new Money(row.Value, CurrencyCode.Create(currency).Value) : null;
        var previousEnd = row?.ExpiresAtUtc;
        DateTime? end = null;
        if (value is not null)
        {
            var max = await resolver.ResolveAsync(key, null, ct);
            var fits = value switch
            {
                { Count: { } count, Amount: null } => max.Count is { } cap && count >= definition.Minimum && count <= cap,
                { Count: null, Amount: { } amount } => max.Amount is { } budget
                    && amount.Currency.Equals(budget.Currency) && amount.Amount is >= 0 and < 100_000_000_000_000m
                    && amount.Round(4).Amount == amount.Amount && amount.Amount <= budget.Amount,
                _ => false,
            };
            if (!fits) return RequestErrors.InvalidRequest;
            if (expiresOn is { } day)
            {
                var preferences = await settings.GetCurrentAsync(ct);
                if (preferences is null) return SettingsErrors.TenantNotFound;
                end = zones.GetDayRangeUtc(day, preferences.DefaultTimeZoneId).EndUtc;
                if (end <= clock.GetUtcNow().UtcDateTime) return ModuleRequestErrors.ExpiryInPast;
            }
            if (row is null)
            {
                row = TenantLimitOverride.Create(tenantId, key, value.Count, value.Amount, expiresOn, end, reason);
                overrides.Add(row);
            }
            else
            {
                row.Update(value.Count, value.Amount, expiresOn, end, reason);
                overrides.MarkUpdated(row, version);
            }
        }
        else
        {
            if (row is null) return RequestErrors.ConcurrencyConflict;
            overrides.Remove(row, version);
        }

        var changes = new SecurityEventChanges();
        changes.AddSubject("limitOverride", row.Id);
        if (previousBudget is not null || value?.Amount is not null)
            changes.AddMoney("limits." + key, previousBudget, value?.Amount);
        else
            changes.AddCount("limits." + key, before, value?.Count);
        changes.AddUtc("expiresAtUtc", previousEnd, end);
        events.Add(SecurityEvent.ForTenantAdministration(SecurityEventType.TenantLimitOverrideChanged, operatorId,
            tenantId, reason, clock.GetUtcNow().UtcDateTime).WithEvidence(changes, request.IpAddress));
        return row;
    }
}
