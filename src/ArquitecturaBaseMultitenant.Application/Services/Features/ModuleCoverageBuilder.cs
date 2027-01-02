using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Models.Features;

namespace ArquitecturaBaseMultitenant.Application.Services.Features;

/// <summary>Une las lecturas acotadas del contrato y sus revisiones por identidad, nunca por el precio actual del catálogo.</summary>
internal static class ModuleCoverageBuilder
{
    internal static IReadOnlyList<OrganizationModuleLimitRow> Build(Guid organizationId, IReadOnlyCollection<string> keys,
        IReadOnlyList<ModuleCoverageRow> contracts, IReadOnlyList<ModulePriceRow> prices, IReadOnlyList<ModuleOverrideRow> overrides)
    {
        var rows = keys.ToDictionary(key => key, key => new OrganizationModuleLimitRow(organizationId, key, null, null),
            StringComparer.Ordinal);
        var revisions = prices.ToDictionary(price => price.Id);
        var covered = new HashSet<string>(StringComparer.Ordinal);
        foreach (var contract in contracts)
        {
            if (contract.OrganizationId != organizationId || !covered.Add(contract.FeatureKey)
                || !revisions.TryGetValue(contract.PriceId, out var price) || price.FeatureKey != contract.FeatureKey
                || contract.PaidThroughUtc.Kind != DateTimeKind.Utc || contract.GraceUntilUtc is { Kind: not DateTimeKind.Utc })
                throw Invariant.Broken("Missing or ambiguous covered module price.");

            foreach (var limit in price.Limits)
            {
                if (!rows.TryGetValue(limit.Key, out var row)) continue;
                if (row.Plan is not null || !ModuleLimitDefinition.BelongsTo(limit.Key, contract.FeatureKey))
                    throw Invariant.Broken("Inconsistent module price limits.");
                rows[limit.Key] = row with { Plan = (limit, contract.PaidThroughUtc, contract.GraceUntilUtc) };
            }
        }

        foreach (var item in overrides)
        {
            if (item.OrganizationId != organizationId || !rows.TryGetValue(item.Limit.Key, out var row)
                || row.Special is not null || item.ExpiresAtUtc is { Kind: not DateTimeKind.Utc })
                throw Invariant.Broken("Unexpected module limit override.");
            rows[row.Key] = row with { Special = (item.Limit, item.ExpiresAtUtc) };
        }
        return [.. rows.Values];
    }
}
