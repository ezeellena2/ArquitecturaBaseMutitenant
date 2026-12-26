using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence;

/// <summary>
/// Las filas de un cupo diario que cuentan desde un instante: la del día que corre, las de una fecha que viene y las de una anterior
/// que todavía no terminó donde se contó. Una sola condición para la admisión, para mirar una subida y para la pantalla de uso.
/// </summary>
internal static class AssistantQuotaDayQuery
{
    // Entre la zona más adelantada y la más atrasada nunca corren a la vez dos fechas separadas por más de dos días.
    private const int ReachDays = 2;

    internal static IQueryable<AssistantPlatformKeyDailyQuota> CountingFrom(this IQueryable<AssistantPlatformKeyDailyQuota> quotas,
        DateOnly day, DateTime nowUtc)
    {
        var oldest = day.AddDays(-ReachDays);
        return quotas.Where(row => row.DayUtc >= oldest && (row.DayUtc >= day || row.ExpiresAtUtc > nowUtc));
    }

    internal static async Task<IReadOnlyList<AssistantDailyQuotaUsageRow>> ListUsageAsync(this IQueryable<AssistantPlatformKeyDailyQuota> quotas,
        DateOnly day, DateTime nowUtc, CancellationToken ct) => await quotas.CountingFrom(day, nowUtc)
        .Select(row => new AssistantDailyQuotaUsageRow(row.DayUtc, row.ConsumedQueries, row.ReservedQueries, row.ExpiresAtUtc)).ToArrayAsync(ct);

    internal static async Task<IReadOnlyList<AssistantDailyQuotaUsageRow>> ListUsageAsync(this IQueryable<AssistantOwnKeyDailyQuota> quotas,
        DateOnly day, DateTime nowUtc, CancellationToken ct) => await quotas.CountingFrom(day, nowUtc)
        .Select(row => new AssistantDailyQuotaUsageRow(row.DayUtc, row.ConsumedQueries, row.ReservedQueries, row.ExpiresAtUtc)).ToArrayAsync(ct);

    internal static IQueryable<AssistantOwnKeyDailyQuota> CountingFrom(this IQueryable<AssistantOwnKeyDailyQuota> quotas,
        DateOnly day, DateTime nowUtc)
    {
        var oldest = day.AddDays(-ReachDays);
        return quotas.Where(row => row.DayUtc >= oldest && (row.DayUtc >= day || row.ExpiresAtUtc > nowUtc));
    }
}
