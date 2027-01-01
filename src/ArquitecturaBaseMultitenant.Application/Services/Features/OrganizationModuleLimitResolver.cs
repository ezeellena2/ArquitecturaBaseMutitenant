using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Features;

namespace ArquitecturaBaseMultitenant.Application.Services.Features;

/// <summary>Un lote por origen. Nunca sustituye el contrato por el precio vigente del catálogo.</summary>
internal sealed class OrganizationModuleLimitResolver(IModuleCoverageReader coverage, IModuleLimitDataReader data)
    : IOrganizationModuleLimitReader
{
    public async Task<IReadOnlyList<OrganizationModuleLimitRow>> ListAsync(Guid organizationId,
        IReadOnlyCollection<string> keys, CancellationToken ct)
    {
        if (organizationId == Guid.Empty) throw Invariant.Broken("A limit lookup requires an organization.");
        if (keys.Count == 0) return [];
        var modules = keys.Select(ModuleLimitDefinition.FeatureKeyOf).ToHashSet(StringComparer.Ordinal);
        if (modules.Contains(string.Empty)) throw Invariant.Broken("Invalid module limit key.");
        var contracts = await coverage.ListAsync(organizationId, modules, ct);
        if (contracts.Any(c => c.OrganizationId != organizationId || !modules.Contains(c.FeatureKey) || c.PriceId == Guid.Empty))
            throw Invariant.Broken("Unexpected contract scope.");
        var ids = contracts.Select(c => c.PriceId).Distinct().ToArray();
        IReadOnlyList<ModulePriceRow> prices = ids.Length == 0 ? [] : await data.ListPricesAsync(ids, ct);
        var exceptions = await data.ListOverridesAsync(organizationId, keys, ct);
        return ModuleCoverageBuilder.Build(organizationId, keys, contracts, prices, exceptions);
    }
}
