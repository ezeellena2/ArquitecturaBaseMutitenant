using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>X1 y X5. La clave de una respuesta no concede acceso y un acuse perdido se concilia entre copias.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskConversationDeliveryTests(ApiFactory factory)
{
    private const string ReplyText = "Aclaración privada del pedido";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Rejoining_does_not_replay_a_private_reply_from_the_previous_membership()
    {
        var jira = new HelpdeskDeliveryTests.LocalClient();
        using var installed = HelpdeskTestHost.Installed(factory);
        using var host = jira.Attach(installed);
        using var replica = jira.Attach(installed);
        using var owner = Client(host);
        var admin = await AccountJourney.RegisterAsync(host, owner, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, owner, admin, "Cambio de período");
        using var registration = Client(host);
        var account = await AccountJourney.RegisterAsync(host, registration, Ct);
        using var first = Client(host);
        var memberId = await JoinAsync(first);
        var request = await SeedAsync(host.Services, tenant, account.UserId, withReply: false);
        var key = Guid.NewGuid().ToString("N");
        using (var accepted = await ReplyAsync(first))
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        var original = await OnlyMessageAsync(replica.Services, tenant, request.Id);
        Assert.Equal(request.AuthorPeriodId, original.AuthorPeriodId);

        var member = await owner.GetFromJsonAsync<JsonElement>($"/api/users/{memberId}", Ct);
        using var removed = await owner.DeleteAsync($"/api/users/{memberId}?version={member.GetProperty("version").GetUInt32()}", Ct);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        using var returning = Client(replica);
        Assert.Equal(memberId, await JoinAsync(returning));
        Assert.NotEqual(request.AuthorPeriodId, await PeriodAsync(replica.Services, tenant, account.UserId));

        using var denied = await ReplyAsync(returning);
        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
        var body = await denied.Content.ReadAsStringAsync(Ct);
        Assert.DoesNotContain(request.Title, body);
        Assert.DoesNotContain(ReplyText, body);
        Assert.DoesNotContain(original.Id.ToString(), body, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(original.Id, (await OnlyMessageAsync(host.Services, tenant, request.Id)).Id);
        Assert.Empty(jira.Calls);
        Assert.Equal(0, jira.Posts);

        async Task<Guid> JoinAsync(HttpClient client)
        {
            var (_, id) = await MembershipInvitation.InviteAsync(factory, owner, tenant, account.Email.Value, [], Ct);
            await MembershipInvitation.AcceptByLoginAsync(factory, client, account.Email.Value, Ct);
            await AccountJourney.AuthorizeAsync(client, "business", Ct, tenant);
            return id;
        }

        async Task<HttpResponseMessage> ReplyAsync(HttpClient client)
        {
            using var post = new HttpRequestMessage(HttpMethod.Post, $"/api/organization/helpdesk/requests/{request.Id}/replies");
            post.Headers.Add("Idempotency-Key", key);
            post.Content = JsonContent.Create(new { text = ReplyText });
            return await client.SendAsync(post, Ct);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_lost_acknowledgement_is_reconciled_from_storage_without_reposting_or_creating_a_support_reply(bool interrupted)
    {
        var jira = new HelpdeskDeliveryTests.LocalClient();
        var notices = new HelpdeskNoticeRecorder();
        using var installed = HelpdeskTestHost.Installed(factory);
        using var recorded = notices.Attach(installed);
        using var host = jira.Attach(recorded);
        using var replica = jira.Attach(recorded);
        using var client = Client(host);
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, client, owner, "Acuse de respuesta");
        var request = await SeedAsync(host.Services, tenant, owner.UserId, withReply: true);
        var pending = await OnlyMessageAsync(replica.Services, tenant, request.Id);
        Assert.Equal(HelpdeskDeliveryState.Pending, pending.DeliveryState);
        jira.ExpectReply(tenant, request.Id, pending.Id, ReplyText, async () =>
        {
            var inFlight = await OnlyMessageAsync(replica.Services, tenant, request.Id);
            Assert.Equal(HelpdeskDeliveryState.Uncertain, inFlight.DeliveryState);
            Assert.Null(inFlight.CommentId);
        });

        await DeliverAsync(host.Services);
        var uncertain = await OnlyMessageAsync(replica.Services, tenant, request.Id);
        Assert.Equal(HelpdeskDeliveryState.Uncertain, uncertain.DeliveryState);
        Assert.Null(uncertain.CommentId);
        var before = notices.Count(request.Id, owner.UserId);
        if (interrupted)
        {
            jira.Inaccessible = true;
            await DeliverAsync(replica.Services);
            await using var scope = OpenScope(host.Services, tenant);
            var reader = scope.ServiceProvider.GetRequiredService<IHelpdeskInboxRepository>();
            Assert.Equal(HelpdeskDeliveryState.Stopped, (await reader.ReadRequestAsync(request.Id, Ct))!.DeliveryState);
            Assert.Equal(HelpdeskDeliveryState.Uncertain, (await OnlyMessageAsync(replica.Services, tenant, request.Id)).DeliveryState);
            // El freno también se avisa. Desde acá se cuenta solo la entrega.
            before = notices.Count(request.Id, owner.UserId);
            jira.Inaccessible = false;
            using var refresh = new HttpRequestMessage(HttpMethod.Post, $"/api/organization/helpdesk/requests/{request.Id}/refresh");
            refresh.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
            using var answer = await client.SendAsync(refresh, Ct);
            Assert.Equal(HttpStatusCode.Accepted, answer.StatusCode);
            await DeliverAsync(host.Services);
        }
        await DeliverAsync(replica.Services);
        var reconciled = await OnlyMessageAsync(host.Services, tenant, request.Id);
        Assert.Equal(HelpdeskDeliveryState.Delivered, reconciled.DeliveryState);
        Assert.Equal("901", reconciled.CommentId);
        // Sin este aviso la respuesta sigue como pendiente en la ficha abierta y no se puede escribir otra.
        Assert.Equal(before + 1, notices.Count(request.Id, owner.UserId));
        await DeliverAsync(host.Services);

        var saved = await OnlyMessageAsync(replica.Services, tenant, request.Id);
        Assert.Equal(pending.Id, saved.Id);
        Assert.Equal("901", saved.CommentId);
        Assert.Equal(HelpdeskDeliveryState.Delivered, saved.DeliveryState);
        Assert.Equal(owner.UserId, saved.AuthorId);
        Assert.Equal(request.AuthorPeriodId, saved.AuthorPeriodId);
        Assert.False(saved.FromSupport);
        Assert.Equal(ReplyText, saved.Text);
        Assert.Equal(1, jira.Posts);

        async Task DeliverAsync(IServiceProvider provider)
        {
            await using var scope = OpenScope(provider, tenant);
            foreach (var step in scope.ServiceProvider.GetServices<IHelpdeskSyncStep>())
                Assert.True((await step.ExecuteAsync(request.Id, Ct)).IsSuccess);
        }
    }

    [Theory]
    [InlineData(HelpdeskVisibility.Shared)]
    [InlineData(HelpdeskVisibility.Private)]
    public async Task A_confirmed_reply_is_announced_once_to_everyone_who_can_see_the_request(HelpdeskVisibility visibility)
    {
        var jira = new HelpdeskDeliveryTests.LocalClient();
        var notices = new HelpdeskNoticeRecorder();
        using var installed = HelpdeskTestHost.Installed(factory);
        using var recorded = notices.Attach(installed);
        using var host = jira.Attach(recorded);
        using var client = Client(host);
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, client, owner, "Respuesta a la vista");
        var author = await MemberAsync("Lucía");
        var follower = await MemberAsync("Bruno");
        var outsider = await MemberAsync("Carla");
        var request = await SeedAsync(host.Services, tenant, author, withReply: true, visibility,
            visibility == HelpdeskVisibility.Shared ? follower : null);
        var pending = await OnlyMessageAsync(host.Services, tenant, request.Id);
        jira.ExpectReply(tenant, request.Id, pending.Id, ReplyText, () => Task.CompletedTask);
        await DeliverAsync();
        Assert.Equal(HelpdeskDeliveryState.Uncertain, (await OnlyMessageAsync(host.Services, tenant, request.Id)).DeliveryState);
        Guid[] people = [author, owner.UserId, follower, outsider];
        var before = people.Select(user => notices.Count(request.Id, user)).ToArray();

        await DeliverAsync();

        Assert.Equal(HelpdeskDeliveryState.Delivered, (await OnlyMessageAsync(host.Services, tenant, request.Id)).DeliveryState);
        Assert.Equal([1, 1, visibility == HelpdeskVisibility.Shared ? 1 : 0, 0],
            people.Select((user, index) => notices.Count(request.Id, user) - before[index]));

        async Task<Guid> MemberAsync(string name)
        {
            var member = await OrganizationJourney.AddNamedMemberAsync(factory, tenant, name, Ct);
            await using var scope = OpenScope(host.Services, tenant);
            return (await scope.ServiceProvider.GetRequiredService<IMemberReader>().FindUserIdAsync(member, Ct))!.Value;
        }

        async Task DeliverAsync()
        {
            await using var scope = OpenScope(host.Services, tenant);
            foreach (var step in scope.ServiceProvider.GetServices<IHelpdeskSyncStep>())
                Assert.True((await step.ExecuteAsync(request.Id, Ct)).IsSuccess);
        }
    }

    private static HttpClient Client(WebApplicationFactory<Program> host) =>
        host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private static AsyncServiceScope OpenScope(IServiceProvider provider, Guid tenant)
    {
        var scope = provider.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
        return scope;
    }

    private static async Task<Guid> PeriodAsync(IServiceProvider provider, Guid tenant, Guid user)
    {
        await using var scope = OpenScope(provider, tenant);
        var member = await scope.ServiceProvider.GetRequiredService<IMemberReader>().FindByUserIdAsync(user, Ct);
        return member!.PeriodId!.Value;
    }

    private static async Task<HelpdeskRequest> SeedAsync(IServiceProvider provider, Guid tenant, Guid user, bool withReply,
        HelpdeskVisibility visibility = HelpdeskVisibility.Private, Guid? follower = null)
    {
        var period = await PeriodAsync(provider, tenant, user);
        var followerPeriod = follower is { } joined ? await PeriodAsync(provider, tenant, joined) : Guid.Empty;
        await using var scope = OpenScope(provider, tenant);
        var services = scope.ServiceProvider;
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var request = HelpdeskRequest.Create(user, period, HelpdeskRequestOrigin.Web, HelpdeskRequestType.Problem,
            "Pedido reservado", "Detalle privado", visibility, now).Value;
        Assert.True(request.LinkTicket("4123516", "SOP-216", now));
        Assert.True(request.ApplyStatus(HelpdeskRequestStatus.InProgress, now));
        var unit = services.GetRequiredService<IUnitOfWork>();
        var saved = await unit.ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<IHelpdeskRequestRepository>().Add(request, HelpdeskParticipant.ForAuthor(request));
            if (follower is { } other)
                services.GetRequiredService<ApplicationDbContext>().Add(HelpdeskParticipant.ForFollower(request, other, followerPeriod));
            if (withReply)
                services.GetRequiredService<ApplicationDbContext>().Add(HelpdeskMessage.Reply(request, user, period, ReplyText, now).Value);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
        return request;
    }

    private static async Task<HelpdeskMessage> OnlyMessageAsync(IServiceProvider provider, Guid tenant, Guid requestId)
    {
        await using var scope = OpenScope(provider, tenant);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.Set<HelpdeskMessage>().AsNoTracking().SingleAsync(row => row.RequestId == requestId, Ct);
    }
}
