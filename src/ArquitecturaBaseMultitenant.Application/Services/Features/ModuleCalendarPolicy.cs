using System.Globalization;
using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Services.Features;

/// <summary>Cuenta días completos en la zona de la organización para pruebas y en la del catálogo para precios.</summary>
internal sealed class ModuleCalendarPolicy(ITimeZoneService zones, ITimeZoneCatalog catalog, TimeProvider clock)
{
    private static readonly ResourceManager PriceData = new(
        "ArquitecturaBaseMultitenant.Application.Models.Features.ModulePriceData", typeof(ModuleCalendarPolicy).Assembly);

    /// <summary>Solo mira si hoy se puede probar. Un corte técnico no deja gastar la única prueba.</summary>
    internal bool CanTry(OrganizationModuleStateRow current) =>
        ModuleTrialPolicy.IsCommerciallyAvailable(current, commercialTrialUsed: false, clock.GetUtcNow().UtcDateTime);

    internal ModuleTrialPreview? Preview(OrganizationModuleStateRow current, bool used, int days) =>
        PreviewAt(current, used, days, clock.GetUtcNow().UtcDateTime);

    // El escritor aporta la organización, el uso y el plazo releídos bajo bloqueo. La oferta recibida solo se compara.
    internal Result<ModuleTrialPeriod> Confirm(OrganizationModuleStateRow current, bool used, int days, ModuleTrialOffer reviewed)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var preview = PreviewAt(current, used, days, nowUtc);
        if (preview is null || preview.Offer != reviewed) return RequestErrors.ConcurrencyConflict;

        var offer = preview.Offer;
        var endUtc = zones.GetDayRangeUtc(offer.EndsOn, offer.TimeZoneId).EndUtc;
        return new ModuleTrialPeriod(nowUtc, offer.Days, offer.TimeZoneId, offer.EndsOn, endUtc);
    }

    private ModuleTrialPreview? PreviewAt(OrganizationModuleStateRow current, bool used, int days, DateTime nowUtc)
    {
        if (days < 1 || !ModuleTrialPolicy.IsCommerciallyAvailable(current, used, nowUtc)) return null;
        var (today, first) = FirstFullDay(nowUtc, current.TimeZoneId);
        var endsOn = first.AddDays(days - 1);
        return new ModuleTrialPreview(today, new ModuleTrialOffer(days, current.TimeZoneId, endsOn));
    }

    internal static string? BillingCurrency => PriceData.GetString("Currency", CultureInfo.InvariantCulture);

    internal Task<Result<ModulePriceWindow>> PriceWindowAsync(int noticeDays, CancellationToken ct) =>
        PriceWindowAtAsync(noticeDays, null, ct);

    internal async Task<Result<ModulePriceWindow>> PriceWindowAtAsync(int noticeDays, DateTime? nowUtc, CancellationToken ct)
    {
        var zoneId = PriceData.GetString("TimeZoneId", CultureInfo.InvariantCulture);
        if (noticeDays < 1 || zoneId is null || await catalog.FindAsync(zoneId, ct) is not { IsEnabled: true } zone)
            return RequestErrors.InvalidRequest;

        var (_, first) = FirstFullDay(nowUtc ?? clock.GetUtcNow().UtcDateTime, zone.Id);
        return new ModulePriceWindow(zone.Id, noticeDays, first.AddDays(noticeDays));
    }

    internal async Task<Result<ModulePriceSchedule>> ScheduleAsync(DateOnly startsOn, int noticeDays, CancellationToken ct)
    {
        var window = await PriceWindowAsync(noticeDays, ct);
        if (window.IsFailure) return window.Error;
        if (startsOn < window.Value.EarliestStartsOn || startsOn == DateOnly.MaxValue)
            return RequestErrors.InvalidRequest;

        var zone = window.Value.TimeZoneId;
        var startsAtUtc = zones.GetDayRangeUtc(startsOn, zone).StartUtc;
        var noticeDueAtUtc = zones.GetDayRangeUtc(startsOn.AddDays(-noticeDays), zone).StartUtc;
        return new ModulePriceSchedule(startsOn, startsAtUtc, zone, noticeDays, noticeDueAtUtc);
    }

    private (DateOnly Today, DateOnly First) FirstFullDay(DateTime nowUtc, string zone)
    {
        var today = DateOnly.FromDateTime(zones.ConvertToLocal(nowUtc, zone));
        var first = zones.GetDayRangeUtc(today, zone).StartUtc == nowUtc ? today : today.AddDays(1);
        return (today, first);
    }
}
