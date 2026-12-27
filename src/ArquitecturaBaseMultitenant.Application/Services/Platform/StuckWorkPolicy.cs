using ArquitecturaBaseMultitenant.Application.Models.Platform;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>Una reserva recién vencida y un archivo recién liberado todavía tienen tiempo de procesarse.</summary>
internal static class StuckWorkPolicy
{
    public static StuckWorkWindow Window(DateTime nowUtc) => new(nowUtc, nowUtc.AddDays(-30), WorkStatePolicy.Limit,
        PublishBeforeUtc: nowUtc.AddMinutes(-2), ClaimBeforeUtc: nowUtc.AddMinutes(-5), ExpiredBeforeUtc: nowUtc.AddMinutes(-2),
        ReleasedBeforeUtc: nowUtc.AddHours(-1), WaitingBeforeUtc: nowUtc.AddMinutes(-10), ExpiredSinceUtc: nowUtc.AddDays(-1));

    public static int Cap(long items) => (int)Math.Min(items, WorkStatePolicy.Limit);

    public static int? Known(int? count) => count is { } value ? Cap(value) : null;
}
