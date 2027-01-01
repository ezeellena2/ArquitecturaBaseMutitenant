using System.Collections.Immutable;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Models.Features;

/// <summary>Precio mensual publicado, con su fecha civil, el instante fijado al publicarlo y los topes de esa versión.</summary>
internal sealed record ModulePriceRow(Guid Id, string FeatureKey, Money Amount, DateOnly StartsOn,
    DateTime StartsAtUtc, ImmutableArray<ModuleLimitCeiling> Limits);
