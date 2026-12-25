using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Models.Quotas;

namespace ArquitecturaBaseMultitenant.Application.Common.Quotas;

/// <summary>Resuelve las fronteras de los cubos. El día civil conserva su identidad cuando cambia la zona de la organización.</summary>
public sealed class WindowQuotaWindowResolver(ITimeZoneService timeZones, TimeProvider timeProvider)
{
    private const string CivilPrefix = "civil:";

    /// <summary>
    /// Las otras claves de día civil que pueden seguir abiertas en <paramref name="nowUtc"/>: según la zona, el día local se
    /// corre respecto del día UTC. Una ventana que no es civil no depende de la zona y no tiene ninguna.
    /// </summary>
    public static IReadOnlyList<string> OtherCivilDays(string windowKey, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(windowKey);
        if (!windowKey.StartsWith(CivilPrefix, StringComparison.Ordinal)) return [];
        var today = DateOnly.FromDateTime(nowUtc);
        return [.. Enumerable.Range(-2, 5).Select(offset => CivilKey(today.AddDays(offset))).Where(key => key != windowKey)];
    }

    public WindowQuotaWindow CurrentCivilDay(string timeZoneId)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var day = DateOnly.FromDateTime(timeZones.ConvertToLocal(nowUtc, timeZoneId));
        var (startUtc, endUtc) = timeZones.GetDayRangeUtc(day, timeZoneId);
        return new WindowQuotaWindow(CivilKey(day), startUtc, endUtc);
    }

    public WindowQuotaWindow CurrentUtcSecond() => CurrentUtcWindow("utc-second", TimeSpan.TicksPerSecond);

    public WindowQuotaWindow CurrentUtcMinute() => CurrentUtcWindow("utc-minute", TimeSpan.TicksPerMinute);

    private static string CivilKey(DateOnly day) => FormattableString.Invariant($"{CivilPrefix}{day:yyyy-MM-dd}");

    private WindowQuotaWindow CurrentUtcWindow(string kind, long length)
    {
        var ticks = timeProvider.GetUtcNow().UtcTicks;
        var start = ticks / length * length;
        return new WindowQuotaWindow(FormattableString.Invariant($"{kind}:{start}"),
            new DateTime(start, DateTimeKind.Utc), new DateTime(start + length, DateTimeKind.Utc));
    }
}
