using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Models.Quotas;

namespace ArquitecturaBaseMultitenant.Application.Common.Quotas;

/// <summary>Resuelve las fronteras de los cubos. El día civil conserva su identidad cuando cambia la zona de la organización.</summary>
public sealed class WindowQuotaWindowResolver(ITimeZoneService timeZones, TimeProvider timeProvider)
{
    public WindowQuotaWindow CurrentCivilDay(string timeZoneId)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var day = DateOnly.FromDateTime(timeZones.ConvertToLocal(nowUtc, timeZoneId));
        var (startUtc, endUtc) = timeZones.GetDayRangeUtc(day, timeZoneId);
        return new WindowQuotaWindow(FormattableString.Invariant($"civil:{day:yyyy-MM-dd}"), startUtc, endUtc);
    }

    public WindowQuotaWindow CurrentUtcSecond() => CurrentUtcWindow("utc-second", TimeSpan.TicksPerSecond);

    public WindowQuotaWindow CurrentUtcMinute() => CurrentUtcWindow("utc-minute", TimeSpan.TicksPerMinute);

    private WindowQuotaWindow CurrentUtcWindow(string kind, long length)
    {
        var ticks = timeProvider.GetUtcNow().UtcTicks;
        var start = ticks / length * length;
        return new WindowQuotaWindow(FormattableString.Invariant($"{kind}:{start}"),
            new DateTime(start, DateTimeKind.Utc), new DateTime(start + length, DateTimeKind.Utc));
    }
}
