using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Services.Features;

/// <summary>Elige las versiones mensuales del catálogo sin recalcular la vigencia civil ni el precio de una cuota.</summary>
internal static class ModulePricePolicy
{
    // El lector acota las candidatas alrededor de nowUtc y aporta la moneda de publicación del catálogo.
    internal static (ModulePriceRow? Current, ModulePriceRow? Next) Select(string featureKey,
        IReadOnlyList<ModulePriceRow> candidates, CurrencyCode billingCurrency, DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc)
            throw Invariant.Broken("The price selection instant must be UTC.");

        ModulePriceRow? current = null;
        ModulePriceRow? next = null;
        foreach (var row in candidates)
        {
            if (row.FeatureKey != featureKey) continue;
            if (row.StartsAtUtc.Kind != DateTimeKind.Utc || !row.Amount.Currency.Equals(billingCurrency))
                throw Invariant.Broken("Inconsistent published module price.");

            if (row.StartsAtUtc <= nowUtc)
            {
                if (current is null || current.StartsAtUtc < row.StartsAtUtc) current = row;
            }
            else if (next is null || next.StartsAtUtc > row.StartsAtUtc)
                next = row;
        }
        return (current, next);
    }
}
