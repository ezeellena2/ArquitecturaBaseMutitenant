using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.Services.Messaging;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

/// <summary>La pantalla recibe indicadores y nunca los datos privados del destino.</summary>
public sealed class WhatsAppServiceNoticeAvailabilityTests
{
    [Fact]
    public async Task The_exact_method_and_platform_window_are_checked_at_each_read()
    {
        var ct = TestContext.Current.CancellationToken;
        var userId = Guid.NewGuid();
        var clock = new FakeTimeProvider();
        var routes = new Routes(new(userId, "platform", "+5493515550123", Guid.NewGuid(),
            clock.GetUtcNow().UtcDateTime, false, "en", new("https://example.org")));
        var reader = new WhatsAppServiceNoticeAvailability(routes, clock);
        Assert.Equal(new ServiceNoticeAvailability(true, true, true, false), await reader.ReadAsync(userId, ct));
        clock.Advance(TimeSpan.FromHours(24));
        routes.Route = routes.Route with { TemplateAvailable = true };
        Assert.Equal(new ServiceNoticeAvailability(true, true, false, true), await reader.ReadAsync(userId, ct));
        routes.Route = routes.Route with { PhoneNumberId = null };
        Assert.Equal(new ServiceNoticeAvailability(true, false, false, false), await reader.ReadAsync(userId, ct));
        routes.Route = routes.Route with { VerifiedPhoneMethodId = null };
        Assert.Equal(new ServiceNoticeAvailability(false, false, false, false), await reader.ReadAsync(userId, ct));
        Assert.Equal(new ServiceNoticeAvailability(false, false, false, false), await reader.ReadAsync(Guid.NewGuid(), ct));
        Assert.Equal(new ServiceNoticeAvailability(false, false, false, false),
            await new UnavailableServiceNoticeSender().ReadAsync(userId, ct));
    }

    private sealed class Routes(WhatsAppServiceNoticeRouteRow initial) : IWhatsAppServiceNoticeReader
    {
        internal WhatsAppServiceNoticeRouteRow Route { get; set; } = initial;
        public Task<WhatsAppServiceNoticeRouteRow?> ReadAsync(Guid userId, CancellationToken ct) =>
            Task.FromResult<WhatsAppServiceNoticeRouteRow?>(Route);
    }
}
