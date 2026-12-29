using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>SP-05 y SP-08. El umbral se aplica a la entrega inicial, sin confundirla con la lectura posterior.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskDeliveryNotificationTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Only_unlinked_requests_older_than_the_cutoff_are_returned_in_a_bounded_query()
    {
        using var host = HelpdeskTestHost.Installed(factory);
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, client, account, "Demoras");
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
        var member = await services.GetRequiredService<IMemberReader>().FindByUserIdAsync(account.UserId, Ct);
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var rows = Enumerable.Range(0, 6).Select(index => HelpdeskRequest.Create(account.UserId, member!.PeriodId!.Value,
            HelpdeskRequestOrigin.Web, HelpdeskRequestType.Problem, "Detalle privado", "Texto privado",
            HelpdeskVisibility.Private, now.AddHours(-1).AddSeconds(1 - index)).Value).ToArray();
        Assert.True(rows[3].BeginDelivery(now));
        rows[4].StopDelivery();
        Assert.True(rows[5].LinkTicket(Guid.CreateVersion7().ToString("N"), "SOP-11", now));
        rows[5].MarkInaccessible();

        var repository = services.GetRequiredService<IHelpdeskRequestRepository>();
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            foreach (var row in rows) repository.Add(row, HelpdeskParticipant.ForAuthor(row));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess);
        var inbox = services.GetRequiredService<IHelpdeskInboxService>();
        foreach (var row in rows) Assert.True((await inbox.PublishAsync(row.Id, Ct)).IsSuccess);

        var reader = services.GetRequiredService<IPlatformHelpdeskReader>();
        var delayed = await reader.ListDelayedAsync(rows[1].CreatedAtUtc, NotificationListResponse.Limit, Ct);
        var ours = rows.Select(row => row.Id).ToHashSet();
        Assert.Equal([rows[2].Id, rows[3].Id, rows[4].Id], delayed.Select(item => item.Id).Where(ours.Contains).ToArray());
        Assert.Equal(delayed[0], Assert.Single(await reader.ListDelayedAsync(rows[1].CreatedAtUtc, 1, Ct)));
    }
}
