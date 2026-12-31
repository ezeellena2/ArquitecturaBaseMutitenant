using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>D1, D5 y X3. Una adhesión conserva el acceso al cierre y el visto personal solo durante esa membresía.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskFollowerInboxTests(ApiFactory factory)
{
    private const string Base = "/api/organization/helpdesk/";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_follower_sees_the_resolution_once_and_acknowledges_only_their_own_notification()
    {
        using var host = HelpdeskTestHost.Installed(factory);
        using var owner = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var author = await AccountJourney.RegisterAsync(host, owner, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, owner, author, "Seguimiento");
        using var registration = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(host, registration, Ct);
        using var follower = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await MembershipInvitation.InviteAsync(factory, owner, tenant, account.Email.Value, [], Ct);
        await MembershipInvitation.AcceptByLoginAsync(factory, follower, account.Email.Value, Ct);
        await AccountJourney.AuthorizeAsync(follower, "business", Ct, tenant);

        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
        var members = services.GetRequiredService<IMemberReader>();
        var authorPeriod = (await members.FindByUserIdAsync(author.UserId, Ct))!.PeriodId!.Value;
        var period = (await members.FindByUserIdAsync(account.UserId, Ct))!.PeriodId!.Value;
        var actor = new HelpdeskMemberAccess(tenant, account.UserId, period, true, false);
        var origin = new HelpdeskMemberAccess(tenant, author.UserId, authorPeriod, true, true);
        var (shared, hidden, own) = await SeedAsync(services, origin, actor);
        var notices = services.GetRequiredService<IHelpdeskNoticeReader>();
        Assert.Equal(shared.Id, Assert.Single(await notices.ListUnseenAsync(actor, 10, Ct)).RequestId);
        Assert.Empty(await notices.ListUnseenAsync(actor with { PeriodId = Guid.CreateVersion7() }, 10, Ct));
        await CheckRecipientsAsync(services, shared, hidden, own, actor);
        await CheckPagingAsync(follower, shared.Id, own.Id);

        var only = Base + "own-requests?onlyUnseen=true";
        var inbox = await follower.GetFromJsonAsync<JsonElement>(only, Ct);
        Assert.Equal(1, inbox.GetProperty("unseen").GetInt32());
        Assert.Equal(1, inbox.GetProperty("totalCount").GetInt32());
        Assert.Equal(shared.Id, Assert.Single(inbox.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        using var denied = await follower.GetAsync($"{Base}requests/{hidden.Id}/messages", Ct);
        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
        await ReadAsync(follower, shared.Id);
        Assert.Empty(await notices.ListUnseenAsync(actor, 10, Ct));
        Assert.Contains(await notices.ListUnseenAsync(origin, 10, Ct), row => row.RequestId == shared.Id);
        var cleared = await follower.GetFromJsonAsync<JsonElement>(only, Ct);
        Assert.Equal(0, cleared.GetProperty("unseen").GetInt32());
        Assert.Empty(cleared.GetProperty("items").EnumerateArray());
    }

    private static async Task CheckPagingAsync(HttpClient follower, Guid shared, Guid own)
    {
        var url = Base + "own-requests?limit=1";
        var first = await follower.GetFromJsonAsync<JsonElement>(url, Ct);
        Assert.Equal(2, first.GetProperty("totalCount").GetInt32());
        Assert.Equal(1, first.GetProperty("unseen").GetInt32());
        Assert.Equal(own, Assert.Single(first.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        var cursor = Uri.EscapeDataString(first.GetProperty("nextCursor").GetString()!);
        var second = await follower.GetFromJsonAsync<JsonElement>($"{url}&after={cursor}", Ct);
        Assert.Equal(shared, Assert.Single(second.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.False(second.GetProperty("hasMore").GetBoolean());
    }

    private static async Task ReadAsync(HttpClient follower, Guid id)
    {
        var url = $"{Base}requests/{id}";
        var detail = await follower.GetFromJsonAsync<JsonElement>(url, Ct);
        var can = detail.GetProperty("can");
        Assert.True(can.GetProperty("reply").GetBoolean());
        Assert.False(can.GetProperty("confirm").GetBoolean());
        Assert.False(can.GetProperty("delete").GetBoolean());
        var page = await follower.GetFromJsonAsync<JsonElement>($"{url}/messages", Ct);
        var receipt = page.GetProperty("receipt").GetString();
        Assert.False(string.IsNullOrWhiteSpace(receipt));
        var seenRevision = page.GetProperty("seenRevision").GetInt64();
        Assert.Equal(2, seenRevision);
        using var seen = await follower.PutAsJsonAsync($"{url}/seen", new { seenRevision, receipt }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, seen.StatusCode);
    }

    private static async Task<(HelpdeskRequest Shared, HelpdeskRequest Hidden, HelpdeskRequest Own)> SeedAsync(
        IServiceProvider services, HelpdeskMemberAccess author, HelpdeskMemberAccess follower)
    {
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var shared = Create(HelpdeskVisibility.Shared);
        var hidden = Create(HelpdeskVisibility.Private);
        var own = HelpdeskRequest.Create(follower.UserId, follower.PeriodId, HelpdeskRequestOrigin.Web,
            HelpdeskRequestType.Problem, "Pedido propio", "Segundo caso", HelpdeskVisibility.Shared, now).Value;
        var repository = services.GetRequiredService<IHelpdeskRequestRepository>();
        var db = services.GetRequiredService<ApplicationDbContext>();
        var unit = services.GetRequiredService<IUnitOfWork>();
        Assert.True((await unit.ExecuteInTransactionAsync(_ =>
        {
            repository.Add(shared, HelpdeskParticipant.ForAuthor(shared));
            repository.Add(hidden, HelpdeskParticipant.ForAuthor(hidden));
            // El dueño puede ver todos y a la vez seguir este pedido. Debe recibir una sola señal.
            repository.Add(own, HelpdeskParticipant.ForAuthor(own));
            db.Add(HelpdeskParticipant.ForFollower(own, author.UserId, author.PeriodId));
            db.Add(shared.RecordFact(HelpdeskFactKind.Reply, "comment:1", now.AddMinutes(-2)));
            var participant = HelpdeskParticipant.ForFollower(shared, follower.UserId, follower.PeriodId);
            Assert.Equal(1, participant.SeenRevision);
            db.Add(participant);
            db.Add(HelpdeskParticipant.ForFollower(shared, follower.UserId, Guid.CreateVersion7()));
            Assert.True(shared.LinkTicket("751", "SOP-751", now.AddMinutes(-1)));
            db.Add(shared.RecordFact(HelpdeskFactKind.Resolution, "status:2", now));
            Assert.True(shared.ApplyStatus(HelpdeskRequestStatus.Resolved, now));

            // Simula una participación incoherente para comprobar que nunca abre un privado ajeno.
            var foreign = HelpdeskParticipant.ForAuthor(hidden);
            db.Entry(foreign).CurrentValues.SetValues(new { follower.UserId, follower.PeriodId });
            db.Add(foreign);
            db.Add(hidden.RecordFact(HelpdeskFactKind.Reply, "comment:2", now));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        return (shared, hidden, own);

        HelpdeskRequest Create(HelpdeskVisibility visibility) => HelpdeskRequest.Create(author.UserId,
            author.PeriodId, HelpdeskRequestOrigin.Web, HelpdeskRequestType.Problem, "Seguimiento de un pedido",
            "Detalle de la incidencia", visibility, now.AddHours(-1)).Value;
    }

    private static async Task CheckRecipientsAsync(IServiceProvider services, HelpdeskRequest shared,
        HelpdeskRequest hidden, HelpdeskRequest own, HelpdeskMemberAccess follower)
    {
        var reader = services.GetRequiredService<IHelpdeskRequestReader>();
        var thread = services.GetRequiredService<IHelpdeskMessageReader>();
        var repository = services.GetRequiredService<IHelpdeskNoticeRepository>();
        var outbox = new Outbox();
        var issuer = new HelpdeskLiveNoticeIssuer(outbox, services.GetRequiredService<IMemberNoticeReader>(),
            services.GetRequiredService<ITenantContext>(), reader);
        var changed = follower with { PeriodId = Guid.CreateVersion7() };
        Assert.False((await reader.FindScopeAsync(shared.Id, Ct, changed))!.Participates);
        Assert.False((await thread.ScopeAsync(shared.Id, changed, Ct))!.Participates);
        Assert.False((await thread.ScopeAsync(hidden.Id, follower, Ct))!.Participates);
        Assert.Equal(follower.UserId, Assert.Single(await reader.ListFollowerIdsAsync(shared.Id, null, 10, Ct)));
        Assert.Empty(await reader.ListFollowerIdsAsync(shared.Id, follower.UserId, 10, Ct));
        Assert.Empty(await reader.ListFollowerIdsAsync(hidden.Id, null, 10, Ct));
        Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            Assert.Null(await repository.LockAsync(changed, shared.Id, token));
            Assert.Null(await repository.LockAsync(follower, hidden.Id, token));
            await issuer.ChangedAsync(shared, token);
            await issuer.ChangedAsync(hidden, token);
            await issuer.ChangedAsync(own, token);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        var targets = outbox.Deliveries.Where(row => row.Notice.Id == shared.Id).Select(row => row.Address.Id);
        Assert.Equal(new[] { shared.AuthorId!.Value, follower.UserId }.Order(), targets.Order());
        Assert.Equal(targets.Order(), outbox.Deliveries.Where(row => row.Notice.Id == own.Id).Select(row => row.Address.Id).Order());
        Assert.Equal(hidden.AuthorId!.Value, Assert.Single(outbox.Deliveries, row => row.Notice.Id == hidden.Id).Address.Id);
    }

    private sealed class Outbox : ILiveNoticeOutbox
    {
        public List<LiveNoticeDelivery> Deliveries { get; } = [];
        public void Add(LiveNoticeAddress address, LiveNotice notice) => Deliveries.Add(new(address, notice));
    }
}
