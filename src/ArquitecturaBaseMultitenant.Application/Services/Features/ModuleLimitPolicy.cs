using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Models.Features;

namespace ArquitecturaBaseMultitenant.Application.Services.Features;

/// <summary>Calcula el tope con las lecturas de una misma organización. Conserva la elección propia en ModuleLimitCeiling.Effective.</summary>
internal static class ModuleLimitPolicy
{
    internal static ModuleLimitCeiling Resolve(ModuleLimitDefinition definition, ModuleLimitCeiling maximum,
        (ModuleLimitCeiling Limit, DateTime PaidThroughUtc, DateTime? GraceUntilUtc)? plan,
        (ModuleLimitCeiling Limit, DateTime? ExpiresAtUtc)? special, DateTime nowUtc)
    {
        var selected = maximum;
        if (special is { } active && (active.ExpiresAtUtc is null || nowUtc < active.ExpiresAtUtc))
            selected = active.Limit;
        else if (plan is { } subscription && (nowUtc < subscription.PaidThroughUtc || nowUtc < subscription.GraceUntilUtc))
            selected = subscription.Limit;

        // Una lectura incoherente es un error del lector. Nunca se sustituye por un tope más permisivo.
        if (definition.Key != maximum.Key || definition.Key != selected.Key)
            throw Invariant.Broken("Cannot compare limits for different keys.");

        if (definition.Kind == ModuleLimitKind.Count && definition.Minimum is { } minimum
            && maximum is { Count: { } cap, Amount: null } && selected is { Count: { } count, Amount: null }
            && cap >= minimum && count >= minimum)
            return maximum with { Count = Math.Min(cap, count) };

        if (definition.Kind == ModuleLimitKind.Amount && maximum is { Count: null, Amount: { } budget }
            && selected is { Count: null, Amount: { } amount } && budget.Currency.Equals(amount.Currency))
            return amount.Amount < budget.Amount ? maximum with { Amount = amount } : maximum;

        throw Invariant.Broken($"Inconsistent readings for module limit '{definition.Key}'.");
    }
}
