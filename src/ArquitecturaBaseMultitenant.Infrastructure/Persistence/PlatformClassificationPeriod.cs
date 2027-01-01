using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence;

/// <summary>Saldo técnico global de Plataforma por día o mes UTC. El límite vigente se lee del origen.</summary>
internal sealed class PlatformClassificationPeriod : IGrowsWithoutBound
{
    private PlatformClassificationPeriod() { }

    public DateOnly StartUtc { get; private set; }
    public bool Monthly { get; private set; }
    public string Currency { get; private set; } = null!;
    public decimal Spent { get; private set; }
    public decimal Held { get; private set; }

    internal static PlatformClassificationPeriod Create(DateOnly start, bool monthly, CurrencyCode currency) =>
        new() { StartUtc = start, Monthly = monthly, Currency = currency.Value };

    internal void Apply(Money spent, Money held)
    {
        if (spent.Currency.Value != Currency || held.Currency.Value != Currency || spent.Amount < 0 || held.Amount < 0)
            throw new InvalidOperationException("Invalid classification balance.");
        Spent = spent.Amount;
        Held = held.Amount;
    }
}
