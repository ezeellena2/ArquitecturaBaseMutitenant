using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>El catálogo de la organización usa una consulta por conjunto. El último pedido nunca trae el motivo privado.</summary>
internal sealed class OrganizationModuleStateReader(ApplicationDbContext context, ITenantContext tenant, IFeatureCatalog catalog,
    ITenantFeatureReader features, ITenantSettingsReader settings, ModuleTexts texts, IFeatureEmergencySwitch emergency,
    ITimeZoneService timeZones, IModulePriceReader priceReader, TimeProvider clock) : IOrganizationModuleStateReader
{
    public Task<string?> FindRequestKeyAsync(Guid id, CancellationToken ct) =>
        context.ModuleRequests.AsNoTracking().Where(row => row.TenantId == tenant.RequiredTenantId && row.Id == id)
            .Select(row => row.FeatureKey).SingleOrDefaultAsync(ct);

    public DateOnly LocalDate(DateTime instantUtc, string timeZoneId) =>
        DateOnly.FromDateTime(timeZones.ConvertToLocal(instantUtc, timeZoneId));

    public async Task<IReadOnlyList<OrganizationModuleStateRow>> ListAsync(CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var installed = catalog.All.Where(module => module.Supports(TenantKind.Business)).ToArray();
        if (installed.Length == 0) return [];
        var keys = installed.Select(module => module.Key).ToArray();
        var offers = await context.ModuleOffers.AsNoTracking()
            .Where(row => keys.Contains(row.FeatureKey))
            .Select(row => new { row.FeatureKey, row.IsOffered, row.AllowsRequest, row.AllowsTrial })
            .ToDictionaryAsync(row => row.FeatureKey, ct);
        var trials = await context.ModuleTrials.AsNoTracking()
            .Where(row => row.TenantId == tenantId && keys.Contains(row.FeatureKey))
            .Select(row => new { row.FeatureKey, Trial = new ModuleTrialResponse(row.Id, row.StartedAtUtc, row.Days, row.TimeZoneId, row.EndsOn, row.EndsAtUtc) })
            .ToDictionaryAsync(row => row.FeatureKey, row => row.Trial, ct);
        var (terms, prices) = await priceReader.ListAsync(keys, clock.GetUtcNow().UtcDateTime, ct);
        var grants = (await features.ListAsync(tenantId, ct)).ToLookup(row => row.Key, StringComparer.Ordinal);
        var requests = await context.ModuleRequests.AsNoTracking()
            .Where(row => row.TenantId == tenantId && keys.Contains(row.FeatureKey))
            .GroupBy(row => row.FeatureKey)
            .Select(group => group.OrderByDescending(row => row.RequestedAtUtc).ThenByDescending(row => row.Id)
                .Select(row => new
                {
                    row.FeatureKey,
                    Request = new OrganizationModuleRequestResponse(row.Id, row.State, row.RequestedAtUtc,
                        row.DecidedAtUtc, row.PublicReason, row.Version),
                }).First())
            .ToDictionaryAsync(row => row.FeatureKey, row => row.Request, ct);
        var preferences = await settings.FindCurrentAsync(ct);
        if (preferences is null) return [];
        var culture = CultureInfo.CurrentUICulture;
        return installed.Select(module => new OrganizationModuleStateRow(module, texts.Name(module.Key, culture),
            texts.Description(module.Key, culture), texts.WhenOff(module.Key, culture), offers.GetValueOrDefault(module.Key)?.IsOffered ?? false,
            emergency.IsDisabled(module.Key), grants[module.Key].ToArray(), requests.GetValueOrDefault(module.Key),
            preferences.DefaultTimeZoneId)
        {
            AllowsRequest = offers.GetValueOrDefault(module.Key)?.AllowsRequest ?? true,
            AllowsTrial = offers.GetValueOrDefault(module.Key)?.AllowsTrial ?? false,
            TrialDays = terms.TrialDays,
            Trial = trials.GetValueOrDefault(module.Key),
            CurrentPrice = prices.GetValueOrDefault(module.Key).Current,
            NextPrice = prices.GetValueOrDefault(module.Key).Next,
        }).ToArray();
    }
}
