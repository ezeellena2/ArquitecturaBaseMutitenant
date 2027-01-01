using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Publication = ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk.JiraTicketClientTests.Publication;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>X2. La página incompleta retira lo explícito aun si el aviso ya espera despacho.</summary>
public sealed partial class HelpdeskNoticeSettingsHttpTests
{
    [Fact]
    public async Task Withdrawal_cancels_the_pending_notice_even_when_the_next_page_fails_and_recovery_is_replayed()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        var probe = new PhoneProbe();
        using var host = isolated.WithWebHostBuilder(builder =>
        {
            HelpdeskTestHost.Configure(builder, syncWorker: false);
            builder.ConfigureTestServices(probe.Install);
        });
        using var client = Client(host);
        var author = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, client, author, "Retiro de respuesta");
        await using var scope = HelpdeskPermissionChange.Open(host.Services, tenant);
        var services = scope.ServiceProvider;
        var outsider = await OrganizationJourney.AddNamedMemberAsync(isolated, tenant, "Sin adhesión", Ct);
        var members = services.GetRequiredService<IMemberReader>();
        var other = (await members.FindUserIdAsync(outsider, Ct))!.Value;
        var id = await PrepareDeliveryAsync(services, probe, author.UserId, [], other, "123");
        var period = (await members.FindByUserIdAsync(author.UserId, Ct))!.PeriodId!.Value;
        var access = new HelpdeskMemberAccess(tenant, author.UserId, period, true, false);

        await RefreshAsync(services, id, Publication.Original, pending: true);
        var kept = await CheckVisibleAsync(services, id, access, 1, "Se conserva");
        await DispatchNoticesAsync(host.Services, 1);
        var original = Assert.Single(probe.Sent);
        await RefreshAsync(services, id, Publication.Published, pending: false);
        await CheckVisibleAsync(services, id, access, 2, "Se conserva", "Temporal");
        var pending = await PendingNoticeAsync(services, tenant);

        await RefreshAsync(services, id, Publication.Gap, pending: false);
        Assert.Equal(kept, await CheckVisibleAsync(services, id, access, 1, "Se conserva"));
        await DispatchNoticesAsync(host.Services, 1);
        Assert.Equal(original, Assert.Single(probe.Sent));

        await RefreshAsync(services, id, Publication.Recovered, pending: true);
        var next = await PendingNoticeAsync(services, tenant);
        Assert.NotEqual(pending, next);
        await RefreshAsync(services, id, Publication.Recovered, pending: false);
        Assert.Equal(kept, await CheckVisibleAsync(services, id, access, 3, "Se conserva", "Siguiente"));
        Assert.Equal(next, await PendingNoticeAsync(services, tenant));
        await DispatchNoticesAsync(host.Services, 1);
        Assert.Equal([original.Id, next], probe.Sent.Select(row => row.Id));
    }

    [Fact]
    public async Task A_withdrawal_retries_the_failed_page_automatically_without_a_second_signal_or_duplicate_notice()
    {
        await using var isolated = new ApiFactory { BackgroundJobs = false };
        await isolated.InitializeAsync();
        var probe = new PhoneProbe();
        var jira = new HelpdeskAutomaticRecoveryTests.WithdrawalJira();
        await using var host = isolated.WithWebHostBuilder(builder =>
        {
            HelpdeskTestHost.Configure(builder, syncWorker: true);
            builder.ConfigureTestServices(probe.Install);
            builder.ConfigureTestServices(jira.Install);
        });
        using var client = Client(host);
        var author = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, client, author, "Retiro automático");
        using var otherClient = Client(host);
        var other = await AccountJourney.RegisterAsync(host, otherClient, Ct);
        await OrganizationJourney.AddActiveMemberAsync(host, tenant, other.UserId, Ct);
        await using var scope = HelpdeskPermissionChange.Open(host.Services, tenant);
        var services = scope.ServiceProvider;
        var members = services.GetRequiredService<IMemberReader>();
        var id = await PrepareDeliveryAsync(services, probe, author.UserId, [], other.UserId, "123");
        var period = (await members.FindByUserIdAsync(author.UserId, Ct))!.PeriodId!.Value;
        var access = new HelpdeskMemberAccess(tenant, author.UserId, period, true, false);

        // Antes de la señal ya se entregó un aviso y hay otro pendiente para la respuesta que se retira.
        await RefreshAsync(services, id, Publication.Original, pending: true);
        var kept = await CheckVisibleAsync(services, id, access, 1, "Se conserva");
        await DispatchNoticesAsync(host.Services, 1);
        var original = Assert.Single(probe.Sent);
        await RefreshAsync(services, id, Publication.Published, pending: false);
        await CheckVisibleAsync(services, id, access, 2, "Se conserva", "Temporal");
        var pending = await PendingNoticeAsync(services, tenant);
        Assert.True((await services.GetRequiredService<IHelpdeskInboxService>().PublishAsync(id, Ct)).IsSuccess);

        var retry = await jira.SignalAndWaitForRetryAsync(host.Services, isolated, new(tenant, id));
        var requests = services.GetRequiredService<ApplicationDbContext>().Set<HelpdeskRequest>().AsNoTracking();
        var interrupted = await requests.SingleAsync(row => row.Id == id, Ct);
        Assert.NotNull(interrupted.RefreshPendingSinceUtc);
        var due = Assert.IsType<DateTime>(interrupted.NextAttemptAtUtc);
        Assert.True(due > jira.GetUtcNow().UtcDateTime);
        Assert.Equal(kept, await CheckVisibleAsync(services, id, access, 1, "Se conserva"));
        await DispatchNoticesAsync(host.Services, 1);
        Assert.Equal(original, Assert.Single(probe.Sent));

        await jira.AdvanceToRetryAsync(isolated, tenant, retry, due);
        var next = await PendingNoticeAsync(services, tenant);
        Assert.NotEqual(pending, next);
        Assert.Equal(kept, await CheckVisibleAsync(services, id, access, 3, "Se conserva", "Siguiente"));
        await DispatchNoticesAsync(host.Services, 1);
        Assert.Equal([original.Id, next], probe.Sent.Select(row => row.Id));
        var request = await requests.SingleAsync(row => row.Id == id, Ct);
        Assert.Null(request.RefreshPendingSinceUtc);
        Assert.Null(request.NextAttemptAtUtc);
    }

    private static async Task<Guid> PendingNoticeAsync(IServiceProvider services, Guid tenant) =>
        await services.GetRequiredService<ApplicationDbContext>().OutboxMessages.AsNoTracking()
            .Where(row => row.TenantId == tenant && row.Channel == IHelpdeskNoticeDeliveryRepository.Channel
                && row.Status == Domain.Messaging.OutboxStatus.Pending)
            .Select(row => row.Id).SingleAsync(Ct);

    private static async Task RefreshAsync(IServiceProvider services, Guid id, Publication phase, bool pending)
    {
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        if (!pending)
        {
            var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
            {
                var request = await services.GetRequiredService<IHelpdeskSyncRepository>().LockAsync(id, token);
                Assert.NotNull(request);
                Assert.True(request.RequestRefresh(now));
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(saved.IsSuccess);
        }
        var delivery = services.GetRequiredService<IHelpdeskDeliveryService>();
        var work = Assert.IsType<HelpdeskDispatch>((await delivery.PrepareAsync(id, Ct)).Value);
        Assert.True(work.Refresh);
        var page = await JiraTicketClientTests.ReadPublicationAsync(work, phase);
        var reply = new HelpdeskTicketResult(HelpdeskTicketOutcome.Linked, work.JiraId,
            UpdatedAtUtc: now, Status: HelpdeskRequestStatus.Received)
        { Conversation = page };
        Assert.True((await delivery.RecordAsync(work, reply, Ct)).IsSuccess);
    }

    private static async Task<Guid> CheckVisibleAsync(IServiceProvider services, Guid id, HelpdeskMemberAccess access,
        long latest, params string[] expected)
    {
        var reader = services.GetRequiredService<IHelpdeskMessageReader>();
        var thread = await reader.ScopeAsync(id, access, Ct);
        Assert.NotNull(thread);
        var page = await reader.PageAsync(id, null, 10, thread.Revision, Ct);
        var replies = await services.GetRequiredService<IHelpdeskReplyReader>().LatestAsync(id, 5, Ct);
        Assert.Equal(expected.Order(), page.Items.Select(row => row.Item.Text).Order());
        Assert.Equal(page.Items.Select(row => row.Item.Id).Order(), replies.Select(row => row.Item.Id).Order());
        var notices = await services.GetRequiredService<IHelpdeskNoticeReader>().ListUnseenAsync(access, 10, Ct);
        Assert.Equal(latest, Assert.Single(notices).Revision);
        return Assert.Single(page.Items, row => row.Item.Text == "Se conserva").Item.Id;
    }
}
