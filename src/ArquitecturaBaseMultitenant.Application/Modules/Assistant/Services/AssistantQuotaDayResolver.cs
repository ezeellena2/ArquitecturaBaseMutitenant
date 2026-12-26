using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>El día de un cupo diario de la IA: de quién es (la organización, o nadie fuera de una), cuál es y cuándo se renueva.</summary>
internal sealed record AssistantQuotaDay(Guid? OrganizationId, DateOnly Day, DateTime ResetAtUtc, string TimeZoneId);

/// <summary>Lo que cuenta ahora del cupo y cuándo se renueva: el fin del día o, si está lleno, cuando entra la próxima consulta.</summary>
internal sealed record AssistantQuotaTally(int ConsumedQueries, int ReservedQueries, DateTime ResetAtUtc);

/// <summary>
/// El corte de los cupos diarios de la IA (271, que enmienda la 0064 §3): en una organización, la medianoche de su zona, con un
/// cupo por persona en cada una, también con la clave de la plataforma; fuera de una (el acceso personal y Plataforma), la de
/// la zona del perfil. El tope mensual sigue el mes de la organización, con la misma zona.
/// </summary>
internal sealed class AssistantQuotaDayResolver(IExecutionActorFactory actors, ITenantSettingsReader settings, ITimeZoneService zones)
{
    /// <summary>La zona que corta el día: la de la organización (UTC si no tiene), o la del perfil fuera de una.</summary>
    internal async Task<string> ZoneAsync(Access access, string profileTimeZoneId, CancellationToken ct) => access == Access.Business
        ? (await settings.FindCurrentAsync(ct))?.DefaultTimeZoneId ?? TimeZoneInfo.Utc.Id
        : profileTimeZoneId;

    /// <summary>El día de quien pide ahora; null sin una sesión que se pueda leer.</summary>
    internal async Task<AssistantQuotaDay?> CurrentAsync(DateTime nowUtc, CancellationToken ct)
    {
        var actor = await actors.CaptureAsync(ct);
        if (actor.IsFailure) return null;
        return Of(OrganizationOf(actor.Value.Access, actor.Value.TenantId), nowUtc,
            await ZoneAsync(actor.Value.Access, actor.Value.TimeZoneId, ct));
    }

    internal AssistantQuotaDay Of(Guid? organizationId, DateTime nowUtc, string timeZoneId)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC is required.", nameof(nowUtc));
        var day = DateOnly.FromDateTime(zones.ConvertToLocal(nowUtc, timeZoneId));
        return new(organizationId, day, zones.GetDayRangeUtc(day, timeZoneId).EndUtc, timeZoneId);
    }

    /// <summary>
    /// Cambiar de zona abre otra fecha, no otro cupo: cuentan juntas la que corre y las que todavía no terminaron donde se contaron.
    /// Si no queda lugar, avanza de corte en corte hasta el primero en el que entra una consulta: es la hora que se le promete a la
    /// persona, y puede no ser la próxima medianoche.
    /// </summary>
    internal AssistantQuotaTally Tally(AssistantQuotaDay day, IReadOnlyCollection<AssistantDailyQuotaUsageRow> rows, int limit, DateTime nowUtc)
    {
        var (consumed, reserved) = Counting(rows, day.Day, nowUtc);
        if (limit < 1 || AssistantDailyQuotaRule.CanReserve(reserved, consumed, limit)) return new(consumed, reserved, day.ResetAtUtc);
        for (var current = day; ;)
        {
            var cutUtc = rows.Select(row => row.ExpiresAtUtc).OfType<DateTime>().Where(end => end > nowUtc).Append(current.ResetAtUtc).Min();
            current = Of(day.OrganizationId, cutUtc, day.TimeZoneId);
            var (used, held) = Counting(rows, current.Day, cutUtc);
            if (AssistantDailyQuotaRule.CanReserve(held, used, limit)) return new(consumed, reserved, cutUtc);
            nowUtc = cutUtc;
        }
    }

    private static (int Consumed, int Reserved) Counting(IEnumerable<AssistantDailyQuotaUsageRow> rows, DateOnly day, DateTime atUtc)
    {
        var counting = rows.Where(row => row.Day == day || row.ExpiresAtUtc > atUtc).ToArray();
        return (counting.Sum(row => row.ConsumedQueries), counting.Sum(row => row.ReservedQueries));
    }

    /// <summary>De quién es el cupo con la clave de la plataforma: la organización en el acceso de empresa; nadie fuera de una.</summary>
    internal static Guid? OrganizationOf(Access access, Guid? scopeTenantId) => access == Access.Business ? scopeTenantId : null;
}
