using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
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
    public async Task Turning_support_off_in_one_organization_holds_its_delivery_and_leaves_the_other_working()
    {
        const string own = "/api/organization/helpdesk/own-requests";
        var jira = new HelpdeskDeliveryTests.LocalClient();
        using var installed = HelpdeskTestHost.Installed(factory);
        using var host = jira.Attach(installed);
        using var off = HelpdeskIncidentPersistenceTests.Client(host);
        using var on = HelpdeskIncidentPersistenceTests.Client(host);
        using var manager = HelpdeskIncidentPersistenceTests.Client(host);
        var op = await AccountJourney.RegisterAsync(host, manager, Ct);
        await PlatformOperators.GrantAsync(host.Services, op.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(manager, "platform", Ct);
        var first = await SubmitAsync(off, "Apagada");
        var second = await SubmitAsync(on, "Sigue");

        await ToggleAsync(first.Tenant, false);
        using var hidden = await off.GetAsync(own, Ct);
        Assert.False(hidden.IsSuccessStatusCode);
        using var rejected = await HelpdeskRequestPersistenceTests.SubmitAsync(off, Guid.NewGuid().ToString("N"), "Otro");
        Assert.False(rejected.IsSuccessStatusCode);
        await StepAsync(first);
        Assert.Empty(jira.Calls);

        using var visible = await on.GetAsync(own, Ct);
        Assert.Equal(HttpStatusCode.OK, visible.StatusCode);
        await StepAsync(second);
        Assert.Equal(["create"], jira.Calls);
        Assert.Equal(new(second.Tenant, second.Id), jira.Target);

        await ToggleAsync(first.Tenant, true);
        using var restored = await off.GetFromJsonAsync<JsonDocument>(own, Ct);
        Assert.Equal(first.Id, Assert.Single(restored!.RootElement.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        await StepAsync(first);
        Assert.Equal(["create", "create"], jira.Calls);
        Assert.Equal(new(first.Tenant, first.Id), jira.Target);

        async Task<(Guid Tenant, Guid Id)> SubmitAsync(HttpClient client, string name)
        {
            var account = await AccountJourney.RegisterAsync(host, client, Ct);
            var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, client, account, name);
            using var saved = await HelpdeskRequestPersistenceTests.SubmitAsync(client, Guid.NewGuid().ToString("N"), "Consulta");
            Assert.Equal(HttpStatusCode.Accepted, saved.StatusCode);
            return (tenant, (await saved.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid());
        }

        async Task ToggleAsync(Guid tenant, bool enabled)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var version = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().TenantFeatures.AsNoTracking()
                .Where(row => row.TenantId == tenant && row.FeatureKey == HelpdeskFeature.Key).Select(row => row.Version).SingleAsync(Ct);
            using var saved = await manager.PutAsJsonAsync($"/api/platform/tenants/{tenant:D}/features/{HelpdeskFeature.Key}",
                new { enabled, version, source = "Manual", reason = "Apagar Soporte en una sola organización" }, Ct);
            Assert.True(saved.IsSuccessStatusCode, saved.StatusCode.ToString());
        }

        async Task StepAsync((Guid Tenant, Guid Id) request)
        {
            await using var scope = HelpdeskPermissionChange.Open(host.Services, request.Tenant);
            foreach (var step in scope.ServiceProvider.GetServices<IHelpdeskSyncStep>())
                await step.ExecuteAsync(request.Id, Ct);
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
