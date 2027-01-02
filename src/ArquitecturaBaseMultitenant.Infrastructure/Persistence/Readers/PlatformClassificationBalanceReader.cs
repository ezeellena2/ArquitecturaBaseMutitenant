using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>Suma lo consumido y lo reservado de los dos períodos. Un período sin movimientos está en cero.</summary>
internal sealed class PlatformClassificationBalanceReader(ApplicationDbContext db) : IPlatformClassificationBalanceReader
{
    public async Task<(Money Daily, Money Monthly)?> ReadAsync(DateOnly dayUtc, CurrencyCode currency, CancellationToken ct)
    {
        var month = new DateOnly(dayUtc.Year, dayUtc.Month, 1);
        var rows = await db.Set<PlatformClassificationPeriod>().AsNoTracking()
            .Where(row => row.Monthly && row.StartUtc == month || !row.Monthly && row.StartUtc == dayUtc)
            .ToListAsync(ct);
        if (rows.Any(row => row.Currency != currency.Value)) return null;
        Money Used(bool monthly) => new(rows.Where(row => row.Monthly == monthly).Sum(row => row.Spent + row.Held), currency);
        return (Used(false), Used(true));
    }
}
