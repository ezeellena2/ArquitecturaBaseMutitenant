using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Consumo y reservas de clasificación de Plataforma en un día UTC y su mes. Informa, no reserva.</summary>
public interface IPlatformClassificationBalanceReader
{
    /// <summary>Null si algún período tiene otra moneda: el saldo no se puede comparar.</summary>
    Task<(Money Daily, Money Monthly)?> ReadAsync(DateOnly dayUtc, CurrencyCode currency, CancellationToken ct);
}
