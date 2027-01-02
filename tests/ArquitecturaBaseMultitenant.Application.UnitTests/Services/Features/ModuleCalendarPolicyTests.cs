using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.ReferenceData;
using ArquitecturaBaseMultitenant.Infrastructure.Time;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Features;

/// <summary>El reloj fija las promesas comerciales con las reglas IANA del servidor y sin proveedores.</summary>
public sealed class ModuleCalendarPolicyTests
{
    private const string BuenosAires = "America/Argentina/Buenos_Aires";
    private static readonly DateTimeOffset NewYear = new(2027, 1, 1, 3, 0, 0, TimeSpan.Zero);
    private static readonly OrganizationModuleStateRow Offered = new(new("fixture", FeatureScope.Business, false),
        "Fixture", "", "", true, false, [], null, BuenosAires)
    { AllowsTrial = true };
    private readonly FakeTimeProvider clock = new(NewYear);

    private ModuleCalendarPolicy Calendar => new(new TimeZoneService(clock), new JsonReferenceDataCatalog(), clock);

    [Theory]
    [InlineData(0, 14)]
    [InlineData(18, 15)]
    public void Trial_starts_now_and_includes_fourteen_complete_local_days(int hour, int lastDay)
    {
        clock.Advance(TimeSpan.FromHours(hour));
        var calendar = Calendar;
        var preview = calendar.Preview(Offered, false, 14);
        Assert.NotNull(preview);
        Assert.Equal(new DateOnly(2027, 1, 1), preview.Today);
        var offer = preview.Offer;
        Assert.Equal(new ModuleTrialOffer(14, BuenosAires, new DateOnly(2027, 1, lastDay)), offer);
        var confirmed = calendar.Confirm(Offered, false, 14, offer);
        Assert.True(confirmed.IsSuccess);
        var period = confirmed.Value;
        Assert.Equal(new ModuleTrialPeriod(clock.GetUtcNow().UtcDateTime, 14, BuenosAires, offer.EndsOn,
            NewYear.AddDays(lastDay).UtcDateTime), period);
        Assert.Equal(DateTimeKind.Utc, period.EndsAtUtc.Kind);
    }

    [Theory]
    [InlineData(3, 28, 1, 23)]
    [InlineData(10, 31, 2, 25)]
    public void A_complete_day_can_be_shorter_or_longer_than_twenty_four_hours(int month, int day, int offset, int hours)
    {
        clock.SetUtcNow(new DateTimeOffset(2027, month, day, 0, 0, 0, TimeSpan.FromHours(offset)));
        var madrid = Offered with { TimeZoneId = "Europe/Madrid" };
        var calendar = Calendar;
        var offer = calendar.Preview(madrid, false, 1)?.Offer;

        Assert.NotNull(offer);
        Assert.Equal(new DateOnly(2027, month, day), offer.EndsOn);
        var confirmed = calendar.Confirm(madrid, false, 1, offer);
        Assert.True(confirmed.IsSuccess);
        Assert.Equal(TimeSpan.FromHours(hours), confirmed.Value.EndsAtUtc - confirmed.Value.StartedAtUtc);
    }

    [Fact]
    public void Confirmation_rechecks_duration_zone_included_date_eligibility_and_the_clock()
    {
        var calendar = Calendar;
        clock.Advance(TimeSpan.FromTicks(1));
        var offer = calendar.Preview(Offered, false, 2)?.Offer;
        Assert.NotNull(offer);
        Assert.Equal(new DateOnly(2027, 1, 3), offer.EndsOn);
        Assert.Equal(RequestErrors.ConcurrencyConflict, calendar.Confirm(Offered, false, 3, offer).Error);
        Assert.Equal(RequestErrors.ConcurrencyConflict, calendar.Confirm(Offered, false, 2, offer with { Days = 1 }).Error);
        Assert.Equal(RequestErrors.ConcurrencyConflict, calendar.Confirm(Offered with { TimeZoneId = "America/Montevideo" },
            false, 2, offer).Error);
        Assert.Equal(RequestErrors.ConcurrencyConflict, calendar.Confirm(Offered, false, 2, offer with { EndsOn = offer.EndsOn.AddDays(1) }).Error);
        Assert.Equal(RequestErrors.ConcurrencyConflict, calendar.Confirm(Offered, true, 2, offer).Error);
        Assert.Null(calendar.Preview(Offered with { Offered = false }, false, 2));

        clock.Advance(TimeSpan.FromHours(1));
        var saved = calendar.Confirm(Offered, false, 2, offer);
        Assert.True(saved.IsSuccess);
        Assert.Equal(clock.GetUtcNow().UtcDateTime, saved.Value.StartedAtUtc);
        clock.Advance(TimeSpan.FromHours(23));
        Assert.Equal(RequestErrors.ConcurrencyConflict, calendar.Confirm(Offered, false, 2, offer).Error);
        Assert.Equal(offer.EndsOn, saved.Value.EndsOn);
        Assert.Equal(NewYear.AddDays(3).UtcDateTime, saved.Value.EndsAtUtc);
    }

    [Fact]
    public async Task The_notice_cutoff_accepts_midnight_but_one_tick_later_requires_the_next_day()
    {
        var ct = TestContext.Current.CancellationToken;
        var calendar = Calendar;
        var startsOn = new DateOnly(2027, 1, 8);
        var window = await calendar.PriceWindowAsync(7, ct);
        Assert.True(window.IsSuccess);
        Assert.Equal(new ModulePriceWindow(BuenosAires, 7, startsOn), window.Value);
        var sealedPrice = await calendar.ScheduleAsync(startsOn, 7, ct);
        Assert.True(sealedPrice.IsSuccess);
        Assert.Equal(new ModulePriceSchedule(startsOn, NewYear.AddDays(7).UtcDateTime, BuenosAires, 7,
            NewYear.UtcDateTime), sealedPrice.Value);

        clock.Advance(TimeSpan.FromTicks(1));
        Assert.Equal(startsOn.AddDays(1), (await calendar.PriceWindowAsync(7, ct)).Value.EarliestStartsOn);
        Assert.Equal(RequestErrors.InvalidRequest, (await calendar.ScheduleAsync(startsOn, 7, ct)).Error);
        Assert.Equal(RequestErrors.InvalidRequest, (await calendar.ScheduleAsync(DateOnly.MinValue, 7, ct)).Error);
        Assert.Equal(RequestErrors.InvalidRequest, (await calendar.ScheduleAsync(DateOnly.MaxValue, 7, ct)).Error);
        var shorter = await calendar.ScheduleAsync(startsOn, 6, ct);
        Assert.True(shorter.IsSuccess);
        Assert.Equal(NewYear.AddDays(1).UtcDateTime, shorter.Value.NoticeDueAtUtc);
        Assert.Equal(NewYear.UtcDateTime, sealedPrice.Value.NoticeDueAtUtc);
    }

    [Fact]
    public async Task A_price_notice_and_a_trial_keep_their_original_clocks_when_settings_change()
    {
        var calendar = Calendar;
        var origin = Offered with { TimeZoneId = "Pacific/Honolulu" };
        var reviewed = calendar.Preview(origin, false, 5)!.Offer;
        var period = calendar.Confirm(origin, false, 5, reviewed).Value;
        var trial = (TrialId: Guid.NewGuid(), period.EndsOn, period.TimeZoneId, period.EndsAtUtc);
        var startsOn = new DateOnly(2027, 1, 13);
        var schedule = (await calendar.ScheduleAsync(startsOn, 7, TestContext.Current.CancellationToken)).Value;
        var price = (PriceId: Guid.NewGuid(), SubscriptionId: Guid.NewGuid(),
            Amount: new Money(10m, CurrencyCode.Create("ARS").Value), schedule.StartsOn, schedule.TimeZoneId,
            schedule.StartsAtUtc, schedule.NoticeDays, schedule.NoticeDueAtUtc);

        // El aviso vence a las 00:00 de Buenos Aires. En Honolulu todavía no terminó el último día.
        var moved = origin with { TimeZoneId = "Asia/Tokyo" };
        var revised = (await calendar.ScheduleAsync(startsOn, 4, TestContext.Current.CancellationToken)).Value;
        clock.SetUtcNow(new DateTimeOffset(2027, 1, 6, 3, 0, 0, TimeSpan.Zero));
        ModuleNoticePolicy Manager() => new(TenantStatus.Active, MemberStatus.Active, [Permissions.Modules.Manage],
            clock.GetUtcNow().UtcDateTime);
        Assert.True(Manager().PriceChanging(price, price));
        Assert.False(Manager().PriceChanging(price, price with
        {
            NoticeDays = revised.NoticeDays,
            NoticeDueAtUtc = revised.NoticeDueAtUtc,
        }));
        Assert.False(Manager().TrialEnded(moved.Module, [], trial, trial, false));

        clock.Advance(TimeSpan.FromHours(7));
        Assert.Equal(new DateOnly(2027, 1, 5), trial.EndsOn);
        Assert.True(Manager().TrialEnded(moved.Module, [], trial, trial, false));
        Assert.False(Manager().TrialEnded(moved.Module, [], trial, trial with { TimeZoneId = moved.TimeZoneId }, false));
    }

    [Fact]
    public async Task A_disabled_billing_zone_cannot_be_replaced_by_the_server_zone()
    {
        var calendar = new ModuleCalendarPolicy(new TimeZoneService(clock), new DisabledCatalog(), clock);
        var result = await calendar.ScheduleAsync(new DateOnly(2027, 1, 8), 7, TestContext.Current.CancellationToken);
        Assert.Equal(RequestErrors.InvalidRequest, result.Error);
    }

    private sealed class DisabledCatalog : ITimeZoneCatalog
    {
        public Task<IReadOnlyList<TimeZoneCatalogEntry>> ListAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<TimeZoneCatalogEntry?> FindAsync(string id, CancellationToken cancellationToken)
        {
            Assert.Equal(BuenosAires, id);
            return Task.FromResult<TimeZoneCatalogEntry?>(new(id, [], false, null, []));
        }
    }

    [Theory]
    [InlineData("America/New_York", 7)]
    [InlineData("Asia/Tokyo", 8)]
    public async Task Price_changes_at_a_single_global_instant_and_keeps_paid_limits(string zone, int localDay)
    {
        var scheduled = await Calendar.ScheduleAsync(new DateOnly(2027, 1, 8), 7, TestContext.Current.CancellationToken);
        Assert.True(scheduled.IsSuccess);
        var schedule = scheduled.Value;
        var currency = CurrencyCode.Create("ARS").Value;
        var limit = new ModuleLimitDefinition("fixture.days", ModuleLimitKind.Count, 10, 1);
        var paid = new ModuleLimitCeiling(limit.Key, 4, null);
        var price = new ModulePriceRow(Guid.NewGuid(), Offered.Module.Key, new Money(10m, currency), schedule.StartsOn,
            schedule.StartsAtUtc, [new ModuleLimitCeiling(limit.Key, 8, null)]);
        clock.SetUtcNow(NewYear.AddDays(7).AddTicks(-1));
        Assert.Null(ModulePricePolicy.Select(price.FeatureKey, [price], currency, clock.GetUtcNow().UtcDateTime).Current);
        clock.Advance(TimeSpan.FromTicks(1));
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        Assert.Equal(localDay, new TimeZoneService(clock).ConvertToLocal(nowUtc, zone).Day);
        Assert.Same(price, ModulePricePolicy.Select(price.FeatureKey, [price], currency, nowUtc).Current);
        clock.Advance(TimeSpan.FromTicks(1));
        var afterUtc = clock.GetUtcNow().UtcDateTime;
        Assert.Same(price, ModulePricePolicy.Select(price.FeatureKey, [price], currency, afterUtc).Current);
        Assert.Equal(4, ModuleLimitPolicy.Resolve(limit, new ModuleLimitCeiling(limit.Key, 20, null),
            (paid, nowUtc.AddDays(1), null), null, afterUtc).Count);
    }
}
