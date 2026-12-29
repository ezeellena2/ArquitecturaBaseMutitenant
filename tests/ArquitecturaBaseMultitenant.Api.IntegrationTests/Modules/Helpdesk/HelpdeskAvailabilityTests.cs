using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Una instalación sin Jira no ofrece Soporte ni entra en las rutas de pedidos o señales.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskAvailabilityTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Changing_limits_requires_a_recent_proof_even_with_the_permission()
    {
        using var host = HelpdeskTestHost.Installed(factory);
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(host, client, Ct);
        await PlatformOperators.GrantAsync(host.Services, account.UserId, [PlatformPermissions.Settings.Manage], Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);

        await using var scope = host.Services.CreateAsyncScope();
        var nowUtc = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var expired = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().PlatformSessions
            .Where(session => session.UserId == account.UserId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(session => session.RecentProofUntilUtc, nowUtc.AddMinutes(-1)), Ct);
        Assert.Equal(1, expired);
        using var denied = await client.PutAsJsonAsync("/api/platform/helpdesk/settings", new
        {
            requestsPerHour = 20,
            maxCaptures = 2,
            maxCaptureMegabytes = 5,
            closedRetentionDays = 90,
            inactiveRetentionDays = 365,
            version = 0,
            reason = "Ajustar cupos",
        }, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var error = await denied.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        Assert.Equal(PlatformReauthenticationErrors.RequiredCode, error!.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task An_installed_module_reports_platform_availability_and_current_authority_in_me()
    {
        using var host = HelpdeskTestHost.Installed(factory);
        foreach (var configure in new[] { false, true })
        {
            using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
            var account = await AccountJourney.RegisterAsync(host, client, Ct);
            await PlatformOperators.GrantAsync(host.Services, account.UserId,
                [configure ? PlatformPermissions.Settings.Manage : PlatformPermissions.Helpdesk.Read], Ct);
            await AccountJourney.AuthorizeAsync(client, "platform", Ct);
            using var profile = await client.GetFromJsonAsync<JsonDocument>("/api/me", Ct);
            var capability = Assert.Single(profile!.RootElement.GetProperty("moduleCapabilities").EnumerateArray(),
                entry => entry.GetProperty("key").GetString() == HelpdeskFeature.Key);
            Assert.True(capability.GetProperty("available").GetBoolean());
            Assert.Equal(configure, capability.GetProperty("canConfigure").GetBoolean());
            Assert.False(capability.GetProperty("canReadUsage").GetBoolean());
        }
    }

    [Fact]
    public async Task Without_jira_the_catalog_omits_support_and_all_three_kinds_of_routes_are_hidden()
    {
        using var host = factory.WithWebHostBuilder(builder => builder.UseSetting("Helpdesk:Jira:BaseUrl", string.Empty));
        using var owner = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        Assert.DoesNotContain(host.Services.GetRequiredService<IFeatureCatalog>().All, item => item.Key == HelpdeskFeature.Key);

        using var signal = await owner.PostAsJsonAsync("/webhooks/helpdesk/jira", new { }, Ct);
        Assert.Equal(HttpStatusCode.NotFound, signal.StatusCode);
        using var anonymous = await owner.GetAsync("/api/organization/helpdesk/limits", Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        var account = await AccountJourney.RegisterAsync(host, owner, Ct);
        var tenantId = await OrganizationJourney.StageAsync(host, account, "Taller sin Soporte", Ct);
        await AccountJourney.AuthorizeAsync(owner, "business", Ct, tenantId);
        using var hidden = await owner.GetAsync("/api/organization/helpdesk/limits", Ct);
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        using var problem = await hidden.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        Assert.Equal("Http.NotFound", problem!.RootElement.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(problem.RootElement.GetProperty("traceId").GetString()));

        using var manager = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var op = await AccountJourney.RegisterAsync(host, manager, Ct);
        await PlatformOperators.GrantAsync(host.Services, op.UserId,
            [PlatformPermissions.Helpdesk.Read, PlatformPermissions.Settings.Manage, PlatformPermissions.Jobs.Read], Ct);
        await AccountJourney.AuthorizeAsync(manager, "platform", Ct);
        using var inbox = await manager.GetAsync("/api/platform/helpdesk/requests", Ct);
        using var settings = await manager.GetAsync("/api/platform/helpdesk/settings", Ct);
        using var update = await manager.PutAsJsonAsync("/api/platform/helpdesk/settings", new { }, Ct);
        Assert.Equal(HttpStatusCode.NotFound, inbox.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, settings.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, update.StatusCode);

        using var work = await manager.GetAsync("/api/platform/stuck-work", Ct);
        Assert.Equal(HttpStatusCode.OK, work.StatusCode);
    }
}
