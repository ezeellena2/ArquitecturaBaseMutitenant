using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Platform;

/// <summary>Una entrega frenada ya no tiene turno: con la cola vacía, el panel decía que estaba al día.</summary>
public sealed partial class PlatformStuckWorkTests
{
    [Fact]
    public async Task A_stopped_support_delivery_stays_visible_until_it_is_resumed()
    {
        await using var database = new ApiFactory { BackgroundJobs = false };
        await database.InitializeAsync();
        using var host = HelpdeskTestHost.Installed(database);
        using var client = await OperatorAsync(host);
        var account = await AccountJourney.RegisterAsync(host, HelpdeskIncidentPersistenceTests.Client(host), Ct);
        var tenant = await OrganizationJourney.StageAsync(host, account, "Entregas", Ct);
        Assert.Equal(WorkState.UpToDate, Function(await SummaryAsync(client), "helpdesk.requests").State);

        await using var scope = HelpdeskPermissionChange.Open(host.Services, tenant);
        var services = scope.ServiceProvider;
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        HelpdeskRequest[] rows = [.. Enumerable.Range(0, 3).Select(_ => HelpdeskRequest.CreateForIntegration(
            Guid.NewGuid(), HelpdeskRequestType.Problem, "Título reservado", "Detalle", now.AddHours(-2)).Value)];
        rows[0].StopDelivery();
        rows[1].StopDelivery();
        await SaveAsync(services, db => db.AddRange(rows));
        await PublishAsync();

        var stopped = Function(await SummaryAsync(client), "helpdesk.requests");
        Assert.Equal((WorkState.Late, 2, 1), (stopped.State, stopped.Items, stopped.Organizations));
        Assert.True(stopped.NeedsAttention);
        Assert.NotNull(stopped.SinceUtc);

        await SaveAsync(services, _ => Assert.All(rows.Take(2), row => Assert.True(row.ResumeDelivery(now))));
        await PublishAsync();
        Assert.Equal(0, Function(await SummaryAsync(client), "helpdesk.requests").Items);

        async Task PublishAsync()
        {
            foreach (var row in rows)
                Assert.True((await services.GetRequiredService<IHelpdeskInboxService>().PublishAsync(row.Id, Ct)).IsSuccess);
        }
    }
}
