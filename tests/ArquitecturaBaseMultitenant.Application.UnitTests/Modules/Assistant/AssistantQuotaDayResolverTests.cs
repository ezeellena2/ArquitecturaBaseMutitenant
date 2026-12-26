using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Time;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

/// <summary>271: el cupo diario de la IA corta a la medianoche de la organización, y fuera de una, a la del perfil.</summary>
public sealed class AssistantQuotaDayResolverTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string BuenosAires = "America/Argentina/Buenos_Aires";
    private const string Madrid = "Europe/Madrid";
    private const string Kiritimati = "Pacific/Kiritimati";

    [Fact]
    public void The_same_instant_is_another_day_and_another_midnight_in_each_zone()
    {
        var resolver = Resolver(null);
        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();
        var nowUtc = new DateTime(2026, 10, 11, 2, 0, 0, DateTimeKind.Utc);
        var inBuenosAires = resolver.Of(first, nowUtc, BuenosAires);
        var inMadrid = resolver.Of(second, nowUtc, Madrid);
        Assert.Equal(new AssistantQuotaDay(first, new DateOnly(2026, 10, 10), new DateTime(2026, 10, 11, 3, 0, 0, DateTimeKind.Utc), BuenosAires), inBuenosAires);
        Assert.Equal(new AssistantQuotaDay(second, new DateOnly(2026, 10, 11), new DateTime(2026, 10, 11, 22, 0, 0, DateTimeKind.Utc), Madrid), inMadrid);
        // Una hora después Buenos Aires ya cambió de día y Madrid no: los dos cupos de la misma persona cortan por separado.
        var later = nowUtc.AddHours(1.5);
        Assert.Equal(new DateOnly(2026, 10, 11), resolver.Of(first, later, BuenosAires).Day);
        Assert.Equal(new DateOnly(2026, 10, 11), resolver.Of(second, later, Madrid).Day);
        Assert.Throws<ArgumentException>(() => resolver.Of(first, DateTime.SpecifyKind(nowUtc, DateTimeKind.Local), Madrid));
    }

    [Fact]
    public void The_quota_belongs_to_the_organization_only_in_the_business_access()
    {
        var tenant = Guid.CreateVersion7();
        Assert.Equal(tenant, AssistantQuotaDayResolver.OrganizationOf(Access.Business, tenant));
        Assert.Null(AssistantQuotaDayResolver.OrganizationOf(Access.Consumer, tenant));
        Assert.Null(AssistantQuotaDayResolver.OrganizationOf(Access.Platform, null));
    }

    [Fact]
    public async Task The_organization_zone_cuts_the_business_day_and_the_profile_zone_cuts_the_rest()
    {
        var resolver = Resolver(new TenantSettingsRow(Guid.CreateVersion7(), "es-AR", Madrid, "ARS"));
        Assert.Equal(Madrid, await resolver.ZoneAsync(Access.Business, BuenosAires, Ct));
        Assert.Equal(BuenosAires, await resolver.ZoneAsync(Access.Consumer, BuenosAires, Ct));
        Assert.Equal(BuenosAires, await resolver.ZoneAsync(Access.Platform, BuenosAires, Ct));
        // Sin configuración de la organización, el día es el mismo para todos sus miembros: UTC, nunca el perfil de quien pide.
        Assert.Equal(TimeZoneInfo.Utc.Id, await Resolver(null).ZoneAsync(Access.Business, BuenosAires, Ct));
    }

    [Fact]
    public void A_full_day_reopens_at_its_midnight_and_one_with_room_only_says_when_it_renews()
    {
        var resolver = Resolver(null);
        var nowUtc = new DateTime(2026, 10, 10, 12, 0, 0, DateTimeKind.Utc);
        var today = resolver.Of(null, nowUtc, BuenosAires);
        AssistantDailyQuotaUsageRow[] rows = [new(today.Day, 2, 1, today.ResetAtUtc)];

        Assert.Equal(new AssistantQuotaTally(2, 1, today.ResetAtUtc), resolver.Tally(today, rows, 3, nowUtc));
        Assert.Equal(new AssistantQuotaTally(2, 1, today.ResetAtUtc), resolver.Tally(today, rows, 4, nowUtc));
        Assert.Equal(new AssistantQuotaTally(0, 0, today.ResetAtUtc), resolver.Tally(today, [], 3, nowUtc));
        // Sin un tope válido no hay hora que buscar.
        Assert.Equal(new AssistantQuotaTally(2, 1, today.ResetAtUtc), resolver.Tally(today, rows, 0, nowUtc));
    }

    [Fact]
    public void Moving_to_a_zone_ahead_keeps_counting_the_day_that_has_not_ended_and_reopens_when_it_does()
    {
        var resolver = Resolver(null);
        var nowUtc = new DateTime(2026, 10, 10, 12, 0, 0, DateTimeKind.Utc);
        var before = resolver.Of(null, nowUtc, BuenosAires);
        var after = resolver.Of(null, nowUtc, Kiritimati);
        Assert.Equal(before.Day.AddDays(1), after.Day);
        AssistantDailyQuotaUsageRow[] rows = [new(before.Day, 2, 0, before.ResetAtUtc), new(after.Day, 1, 0, after.ResetAtUtc)];

        // Vuelve a haber lugar cuando termina el día de Buenos Aires, no recién a la medianoche de Kiritimati.
        Assert.Equal(new AssistantQuotaTally(3, 0, before.ResetAtUtc), resolver.Tally(after, rows, 3, nowUtc));
        Assert.True(before.ResetAtUtc < after.ResetAtUtc);
        Assert.Equal(new AssistantQuotaTally(1, 0, after.ResetAtUtc), resolver.Tally(after, rows, 3, before.ResetAtUtc));
    }

    [Fact]
    public void Moving_to_a_zone_behind_never_promises_a_midnight_where_the_quota_is_still_full()
    {
        var resolver = Resolver(null);
        var nowUtc = new DateTime(2026, 10, 10, 12, 0, 0, DateTimeKind.Utc);
        var before = resolver.Of(null, nowUtc, Kiritimati);
        var today = resolver.Of(null, nowUtc, BuenosAires);
        AssistantDailyQuotaUsageRow[] rows = [new(before.Day, 3, 0, before.ResetAtUtc)];

        // A la medianoche de Buenos Aires empieza la misma fecha que ya se gastó en Kiritimati: el lugar vuelve un día después.
        var reopens = resolver.Of(null, today.ResetAtUtc, BuenosAires).ResetAtUtc;
        Assert.Equal(new AssistantQuotaTally(3, 0, reopens), resolver.Tally(today, rows, 3, nowUtc));
        // Tampoco si se pregunta entre el fin de esa fecha allá y su comienzo acá.
        var far = resolver.Of(null, before.ResetAtUtc, "Etc/GMT+12");
        Assert.Equal(before.Day.AddDays(-1), far.Day);
        Assert.Equal(new AssistantQuotaTally(0, 0, far.ResetAtUtc), resolver.Tally(far, rows, 3, before.ResetAtUtc));
    }

    [Fact]
    public void A_row_that_only_the_previous_version_wrote_counts_on_its_own_date_and_on_no_other()
    {
        var resolver = Resolver(null);
        var nowUtc = new DateTime(2026, 10, 10, 12, 0, 0, DateTimeKind.Utc);
        var today = resolver.Of(null, nowUtc, BuenosAires);
        Assert.Equal(new AssistantQuotaTally(3, 0, today.ResetAtUtc), resolver.Tally(today, [new(today.Day, 3, 0, null)], 3, nowUtc));
        Assert.Equal(new AssistantQuotaTally(0, 0, today.ResetAtUtc), resolver.Tally(today, [new(today.Day.AddDays(-1), 3, 0, null)], 3, nowUtc));
    }

    private static AssistantQuotaDayResolver Resolver(TenantSettingsRow? settings) =>
        new(null!, new FixedSettings(settings), new TimeZoneService(TimeProvider.System));

    private sealed class FixedSettings(TenantSettingsRow? row) : ITenantSettingsReader
    {
        public Task<TenantSettingsRow?> FindCurrentAsync(CancellationToken cancellationToken) => Task.FromResult(row);
    }
}
