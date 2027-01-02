using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>Muestra de dónde sale cada tope con las mismas lecturas que lo aplican. No entra a la organización: lo comercial es central.</summary>
internal sealed class PlatformLimitListBuilder(ITenantReader tenants, IFeatureCatalog catalog, ModuleTexts texts, ModuleLimitResolver limits,
    IOrganizationModuleLimitReader reader, IModuleLimitDataReader data, TimeProvider clock)
{
    internal async Task<Result<IReadOnlyList<PlatformLimitResponse>>> ListAsync(Guid tenantId, CancellationToken ct)
    {
        if (await tenants.FindByIdAsync(tenantId, ct) is not { Kind: TenantKind.Business }) return TenantErrors.NotFound;
        var culture = CultureInfo.CurrentUICulture;
        var modules = catalog.All.Where(module => module.Supports(TenantKind.Business)).OrderBy(module => texts.Name(module.Key, culture), StringComparer.Create(culture, false));
        var keys = modules.SelectMany(module => limits.KeysOf(module.Key).Where(key => texts.LimitName(key, culture) is not null)
            .Select(key => (Module: module.Key, Key: key))).ToArray();
        string[] names = [.. keys.Select(item => item.Key)];
        var maximums = await limits.ResolveManyAsync(names, null, ct);
        var effective = await limits.ResolveManyAsync(names, tenantId, ct);
        var rows = (await reader.ListAsync(tenantId, names, ct)).ToDictionary(row => row.Key, StringComparer.Ordinal);
        var saved = (await data.ListOverrideDetailsAsync(tenantId, ct)).ToDictionary(row => row.Key, StringComparer.Ordinal);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        return Result.Success<IReadOnlyList<PlatformLimitResponse>>([.. keys.Select(item =>
        {
            var row = rows[item.Key];
            var detail = saved.GetValueOrDefault(item.Key);
            return new PlatformLimitResponse(item.Key, item.Module, texts.Name(item.Module, culture), texts.LimitName(item.Key, culture)!,
                texts.LimitUnit(item.Key, culture), limits.FindForModule(item.Module, item.Key)!.Minimum, Value(maximums[item.Key]),
                row.Plan is { } plan ? Value(plan.Limit) : null, row.Special is { } special ? Value(special.Limit) : null,
                detail?.ExpiresOn, detail?.Reason, Value(effective[item.Key]), ModuleLimitPolicy.SourceOf(row, nowUtc), detail?.Version ?? 0);
        })]);
    }

    private static ModuleLimitValue Value(ModuleLimitCeiling limit) => new(limit.Count, limit.Amount);
}
