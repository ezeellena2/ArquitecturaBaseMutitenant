using System.Net;
using System.Net.Http.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

public sealed partial class HelpdeskAutomaticRecoveryTests
{
    [Fact]
    public async Task Reactivation_wakes_the_pending_request_once_after_restart_with_no_operator_session()
    {
        await using var database = new ApiFactory { BackgroundJobs = false };
        await database.InitializeAsync();
        var jira = new SimulatedJira();
        RequestKey key;
        Guid eventId;
        await using (var producer = jira.Start(database, worker: false))
        {
            using var client = Client(producer);
            key = await SubmitAsync(producer, client);
            await ToggleAndSignOutAsync(producer, key.Tenant, false);
            eventId = await PublishedHelpdeskEventAsync(database, key.Tenant, Ct);
        }

        await using (var disabled = jira.Start(database, worker: true))
        {
            _ = disabled.Services;
            await WaitForCompletedTurnAsync(database, key.Tenant, eventId);
            await WaitForRequestAsync(disabled, key, (row, _) =>
                row is { DeliveryState: HelpdeskDeliveryState.Pending, JiraId: null, NextAttemptAtUtc: not null });
            Assert.Equal(0, jira.Creates);
        }

        await using (var control = jira.Start(database, worker: false))
        {
            await ToggleAndSignOutAsync(control, key.Tenant, true);
            Assert.Equal(0, jira.Creates);
        }

        await using var restarted = jira.Start(database, worker: true);
        await WaitForRequestAsync(restarted, key, IsLinked);
        Assert.Equal(1, jira.Creates);
    }

    private static async Task ToggleAndSignOutAsync(WebApplicationFactory<Program> host, Guid tenant, bool enabled)
    {
        using var manager = Client(host);
        var op = await AccountJourney.RegisterAsync(host, manager, Ct);
        await PlatformOperators.GrantAsync(host.Services, op.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(manager, "platform", Ct);
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var version = await db.TenantFeatures.AsNoTracking().Where(row => row.TenantId == tenant && row.FeatureKey == HelpdeskFeature.Key)
            .Select(row => row.Version).SingleAsync(Ct);
        var path = $"/api/platform/tenants/{tenant:D}/features";
        using var saved = await manager.PutAsJsonAsync(path + "/" + HelpdeskFeature.Key,
            new { enabled, version, source = "Manual", reason = "Verificar recuperación de soporte" }, Ct);
        Assert.True(saved.IsSuccessStatusCode, saved.StatusCode.ToString());
        var revoked = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            await services.GetRequiredService<ISignInService>().RevokeSessionsAsync(op.UserId, token);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(revoked.IsSuccess);
        using var denied = await manager.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
    }

    private static async Task WaitForCompletedTurnAsync(ApiFactory database, Guid tenant, Guid eventId)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        stop.CancelAfter(TimeSpan.FromSeconds(40));
        await using var db = new NpgsqlConnection(database.AdminConnectionString);
        await db.OpenAsync(stop.Token);
        await using var command = new NpgsqlCommand("""
            SELECT status FROM dispatch.dispatch_effects WHERE origin='local' AND effect_key=$1 AND tenant_id=$2
            """, db);
        command.Parameters.AddWithValue(eventId);
        command.Parameters.AddWithValue(tenant);
        while (await command.ExecuteScalarAsync(stop.Token) is not "done") await Task.Delay(100, stop.Token);
    }
}
