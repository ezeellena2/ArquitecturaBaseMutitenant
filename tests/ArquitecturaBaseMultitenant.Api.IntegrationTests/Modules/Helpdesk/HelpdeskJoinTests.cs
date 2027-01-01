using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>B17. Una adhesión por período permite seguir el pedido compartido sin adquirir la voz del autor.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskJoinTests(ApiFactory factory)
{
    private const string Requests = "/api/organization/helpdesk/requests";
    private const string Own = "/api/organization/helpdesk/own-requests";
    private const string Note = "También me pasa al guardar";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Only_the_next_rollout_can_join_after_all_dispatchers_understand_the_receipt()
    {
        var jira = new HelpdeskDeliveryTests.LocalClient();
        using var installed = HelpdeskTestHost.Installed(factory);
        using var first = jira.Attach(installed);
        using var owner = Client(first);
        using var member = Client(first);
        var ticket = await PrepareAsync(first, owner, member);
        var detail = await member.GetFromJsonAsync<JsonElement>(ticket.Path, Ct);
        var version = detail.GetProperty("version").GetUInt32();
        var key = Guid.NewGuid().ToString("N");
        using var denied = await JoinAsync(member, ticket, version, key);
        Assert.Equal((false, HttpStatusCode.Conflict),
            (detail.GetProperty("can").GetProperty("join").GetBoolean(), denied.StatusCode));
        await AssertCountsAsync(first.Services, ticket, followers: 0, comments: 0);
        Assert.Equal(0, jira.Posts);

        using var next = first.WithWebHostBuilder(builder => builder.UseSetting("Helpdesk:JoinWritesEnabled", "true"));
        using var current = Client(next);
        current.DefaultRequestHeaders.Authorization = member.DefaultRequestHeaders.Authorization;
        Assert.Equal(version, await JoinVersionAsync(current, ticket));
        using var accepted = await JoinAsync(current, ticket, version, key);
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        var message = await accepted.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var id = message.GetProperty("id").GetGuid();
        var text = Assert.IsType<string>(message.GetProperty("text").GetString());
        jira.ExpectReply(ticket.Tenant, ticket.Id, id, text, () => Task.CompletedTask, join: true);
        // La versión lectora ya entiende la adhesión aunque todavía no permita crearla.
        await DeliverAsync(first.Services, ticket);
        await DeliverAsync(next.Services, ticket);
        Assert.Equal(1, jira.Posts);
        await AssertCountsAsync(first.Services, ticket, followers: 1, comments: 1);
        await AssertLocalIdentityAsync(first.Services, ticket, id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("También me pasa al guardar")]
    [InlineData("Al guardar\nAl volver a entrar")]
    public async Task Join_releases_only_the_reviewed_comment_to_the_simulated_transport(string? note)
    {
        var jira = new HelpdeskDeliveryTests.LocalClient();
        using var installed = JoiningEnabled();
        using var host = jira.Attach(installed);
        using var owner = Client(host);
        using var member = Client(host);
        var ticket = await PrepareAsync(host, owner, member);
        var version = await JoinVersionAsync(member, ticket);
        using var accepted = await JoinAsync(member, ticket, version, text: note);
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        var message = await accepted.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var id = message.GetProperty("id").GetGuid();
        var text = Assert.IsType<string>(message.GetProperty("text").GetString());
        var suffix = note is null ? string.Empty : "\n" + note;
        Assert.True(text == "A mí también me pasa." + suffix || text == "This happens to me too." + suffix,
            "El mensaje tiene contenido fuera del conjunto previsto para el contraste.");
        jira.ExpectReply(ticket.Tenant, ticket.Id, id, text,
            () => JiraTicketClientTests.CheckJoinPayloadAsync(id, text), join: true);
        await DeliverAsync(host.Services, ticket);
        await DeliverAsync(host.Services, ticket);
        Assert.Equal(1, jira.Posts);
        await AssertCountsAsync(host.Services, ticket, followers: 1, comments: 1);
        await AssertLocalIdentityAsync(host.Services, ticket, id);
    }

    internal static async Task AssertLocalIdentityAsync(IServiceProvider services, Ticket ticket, Guid id)
    {
        await using var scope = HelpdeskPermissionChange.Open(services, ticket.Tenant);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var author = await db.Set<HelpdeskParticipant>().SingleAsync(row =>
            row.RequestId == ticket.Id && row.UserId == ticket.Member.UserId, Ct);
        var saved = await db.Set<HelpdeskMessage>().SingleAsync(row => row.Id == id, Ct);
        Assert.True(saved.IsJoin);
        Assert.Equal(author.UserId, saved.AuthorId);
        Assert.Equal(author.PeriodId, saved.AuthorPeriodId);
        Assert.DoesNotContain(id, new[] { author.UserId, author.PeriodId, ticket.MemberId, ticket.Tenant, ticket.Id });
        Assert.Equal(HelpdeskDeliveryState.Delivered, saved.DeliveryState);
        Assert.Equal("901", saved.CommentId);
    }

    [Fact]
    public async Task Search_and_join_preserve_field_errors_and_accept_the_normalized_title_boundaries()
    {
        using var host = JoiningEnabled();
        using var owner = Client(host);
        using var member = Client(host);
        var ticket = await PrepareAsync(host, owner, member);
        const string search = Requests + "/similar/search";
        foreach (var body in new object[] { new { }, new { title = (string?)null }, new { title = " ab " }, new { title = new string('x', 121) } })
        {
            using var invalid = await member.PostAsJsonAsync(search, body, Ct);
            await AssertFieldErrorAsync(invalid, "title");
        }
        foreach (var title in new[] { " abc ", new string('x', 120) })
        {
            using var valid = await member.PostAsJsonAsync(search, new { title }, Ct);
            Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        }
        foreach (var body in new object[] { new { }, new { version = (uint?)null } })
        {
            using var invalid = await AccountJourney.PostAsync(member, ticket.Path + "/joins", body, Ct);
            await AssertFieldErrorAsync(invalid, "version");
        }
        await AssertCountsAsync(host.Services, ticket, followers: 0, comments: 0);
        var version = await JoinVersionAsync(member, ticket);
        using var accepted = await AccountJourney.PostAsync(member, ticket.Path + "/joins", new { version }, Ct);
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
    }

    private static async Task AssertFieldErrorAsync(HttpResponseMessage response, string field)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var error = Assert.Single(problem.GetProperty("errors").EnumerateObject());
        Assert.Equal(field, error.Name);
        Assert.False(string.IsNullOrWhiteSpace(Assert.Single(error.Value.EnumerateArray()).GetString()));
    }

    [Fact]
    public async Task Title_search_needs_no_key_and_returns_only_the_public_summary_of_an_open_shared_request()
    {
        using var host = JoiningEnabled();
        using var owner = Client(host);
        using var member = Client(host);
        var ticket = await PrepareAsync(host, owner, member);
        const string search = Requests + "/similar/search";
        using var invalid = await member.PostAsJsonAsync(search, new { title = "ab" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var result = await member.PostAsJsonAsync(search, new { title = "Guarda" }, Ct);
        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        Assert.True(result.Headers.CacheControl?.NoStore);
        var page = await result.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var item = Assert.Single(page.GetProperty("items").EnumerateArray());
        Assert.Equal(ticket.Id, item.GetProperty("id").GetGuid());
        Assert.Equal("Falla de guardado", item.GetProperty("title").GetString());
        Assert.Equal(["id", "number", "status", "title"],
            item.EnumerateObject().Select(field => field.Name).Order(StringComparer.Ordinal).ToArray());
        await AssertCountsAsync(host.Services, ticket, followers: 0, comments: 0);
    }

    [Fact]
    public async Task Concurrent_joins_and_replay_leave_one_follower_and_one_comment_even_after_a_lost_acknowledgment()
    {
        var jira = new HelpdeskDeliveryTests.LocalClient();
        var hold = new CommitHold(db => db.ChangeTracker.Entries<HelpdeskParticipant>().Any());
        using var installed = JoiningEnabled();
        using var replica = jira.Attach(installed);
        using var host = replica.WithWebHostBuilder(hold.Install);
        using var owner = Client(host);
        using var member = Client(host);
        var ticket = await PrepareAsync(host, owner, member);
        using var other = Client(replica);
        other.DefaultRequestHeaders.Authorization = member.DefaultRequestHeaders.Authorization;
        var version = await JoinVersionAsync(member, ticket);
        var key = Guid.NewGuid().ToString("N");
        var (first, second) = await hold.RaceAsync(host.Services,
            () => JoinAsync(member, ticket, version, key), () => JoinAsync(other, ticket, version), Ct);
        using var accepted = await first;
        using var denied = await second;
        Assert.True(hold.SecondWaited);
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, denied.StatusCode);
        var message = await accepted.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var id = message.GetProperty("id").GetGuid();
        var text = message.GetProperty("text").GetString();
        Assert.NotNull(text);
        Assert.Contains(Note, text, StringComparison.Ordinal);
        using var replay = await JoinAsync(other, ticket, version, key);
        Assert.Equal(HttpStatusCode.Accepted, replay.StatusCode);
        Assert.Equal(id, (await replay.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid());
        using var changed = await JoinAsync(other, ticket, version, key, "Otro detalle");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, changed.StatusCode);
        var joined = await member.GetFromJsonAsync<JsonElement>(ticket.Path, Ct);
        Assert.False(joined.GetProperty("can").GetProperty("join").GetBoolean());
        Assert.True(joined.GetProperty("can").GetProperty("reply").GetBoolean());
        using var anotherKey = await JoinAsync(member, ticket, joined.GetProperty("version").GetUInt32());
        Assert.Equal(HttpStatusCode.Conflict, anotherKey.StatusCode);
        await AssertCountsAsync(host.Services, ticket, followers: 1, comments: 1);

        jira.ExpectReply(ticket.Tenant, ticket.Id, id, text, () => Task.CompletedTask, join: true);
        await DeliverAsync(host.Services, ticket);
        await DeliverAsync(replica.Services, ticket);
        Assert.Equal(1, jira.Posts);
        await ResolveAsync(host.Services, ticket);
        await AssertClosedAccessAsync(owner, member, ticket, id);
    }

    [Fact]
    public async Task Closing_while_a_member_joins_rechecks_the_locked_request_without_leaving_a_comment_or_a_participant()
    {
        var hold = new CommitHold(db => db.ChangeTracker.Entries<HelpdeskFact>().Any());
        using var installed = JoiningEnabled();
        using var host = installed.WithWebHostBuilder(hold.Install);
        using var owner = Client(host);
        using var member = Client(installed);
        var ticket = await PrepareAsync(host, owner, member);
        var version = await JoinVersionAsync(member, ticket);
        var (closing, joining) = await hold.RaceAsync(host.Services, async () =>
        {
            await ResolveAsync(host.Services, ticket);
            return await owner.GetAsync(ticket.Path, Ct);
        }, () => JoinAsync(member, ticket, version), Ct);
        using var closed = await closing;
        using var refused = await joining;
        Assert.True(hold.SecondWaited);
        Assert.Equal("Resolved", (await closed.Content.ReadFromJsonAsync<JsonElement>(Ct))
            .GetProperty("request").GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        using var detail = await member.GetAsync(ticket.Path, Ct);
        using var thread = await member.GetAsync(ticket.Path + "/messages", Ct);
        Assert.Equal(HttpStatusCode.NotFound, detail.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, thread.StatusCode);
        await AssertCountsAsync(host.Services, ticket, followers: 0, comments: 0);
    }

    [Fact]
    public async Task A_private_request_is_indistinguishable_from_a_missing_one_even_with_the_current_version()
    {
        using var host = JoiningEnabled();
        using var owner = Client(host);
        using var member = Client(host);
        var ticket = await PrepareAsync(host, owner, member, HelpdeskVisibility.Private);
        var detail = await owner.GetFromJsonAsync<JsonElement>(ticket.Path, Ct);
        var version = detail.GetProperty("version").GetUInt32();
        using var anonymous = Client(host);
        using var unsigned = await JoinAsync(anonymous, ticket, version);
        Assert.Equal(HttpStatusCode.Unauthorized, unsigned.StatusCode);
        using var hidden = await JoinAsync(member, ticket, version);
        using var absent = await JoinAsync(member, ticket with { Id = Guid.CreateVersion7() }, version);
        Assert.Equal(HttpStatusCode.NotFound, absent.StatusCode);
        Assert.Equal(absent.StatusCode, hidden.StatusCode);
        var missing = await absent.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var denied = await hidden.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(missing.GetProperty("code").GetString(), denied.GetProperty("code").GetString());
        Assert.DoesNotContain("Falla de guardado", denied.GetRawText(), StringComparison.Ordinal);
        await AssertCountsAsync(host.Services, ticket, followers: 0, comments: 0);
    }

    [Fact]
    public async Task A_new_membership_cannot_replay_the_old_join_but_can_follow_the_open_request_again()
    {
        using var host = JoiningEnabled();
        using var owner = Client(host);
        using var member = Client(host);
        var ticket = await PrepareAsync(host, owner, member);
        var version = await JoinVersionAsync(member, ticket);
        var key = Guid.NewGuid().ToString("N");
        using var invalid = await JoinAsync(member, ticket, version, text: new string('a', 4001));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var stale = await JoinAsync(member, ticket, version == 1 ? 2u : version - 1);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using var first = await JoinAsync(member, ticket, version, key, null);
        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
        var original = await first.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.False(string.IsNullOrWhiteSpace(original.GetProperty("text").GetString()));
        var path = $"/api/users/{ticket.MemberId}";
        var membership = await owner.GetFromJsonAsync<JsonElement>(path, Ct);
        using var removed = await owner.DeleteAsync($"{path}?version={membership.GetProperty("version").GetUInt32()}", Ct);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        using var returning = Client(host);
        Assert.Equal(ticket.MemberId, await InviteAsync(owner, returning, ticket.Tenant, ticket.Member));
        var current = await JoinVersionAsync(returning, ticket);
        using var replay = await JoinAsync(returning, ticket, version, key, null);
        Assert.Equal(HttpStatusCode.NotFound, replay.StatusCode);
        using var next = await JoinAsync(returning, ticket, current);
        Assert.Equal(HttpStatusCode.Accepted, next.StatusCode);
        var another = await next.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.NotEqual(original.GetProperty("id").GetGuid(), another.GetProperty("id").GetGuid());
        Assert.Equal(ticket.Id, Assert.Single((await returning.GetFromJsonAsync<JsonElement>(Own, Ct))
            .GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
    }

    private static async Task AssertClosedAccessAsync(HttpClient owner, HttpClient member, Ticket ticket, Guid messageId)
    {
        var mine = await member.GetFromJsonAsync<JsonElement>(Own, Ct);
        var row = Assert.Single(mine.GetProperty("items").EnumerateArray());
        Assert.Equal(ticket.Id, row.GetProperty("id").GetGuid());
        Assert.Equal("Resolved", row.GetProperty("status").GetString());
        var detail = await member.GetFromJsonAsync<JsonElement>(ticket.Path, Ct);
        Assert.False(detail.GetProperty("can").GetProperty("join").GetBoolean());
        Assert.False(detail.GetProperty("can").GetProperty("confirm").GetBoolean());
        var thread = await member.GetFromJsonAsync<JsonElement>(ticket.Path + "/messages", Ct);
        Assert.False(string.IsNullOrWhiteSpace(thread.GetProperty("receipt").GetString()));
        var comment = Assert.Single(thread.GetProperty("items").EnumerateArray());
        Assert.Equal(messageId, comment.GetProperty("id").GetGuid());
        Assert.Equal("Delivered", comment.GetProperty("deliveryState").GetString());
        var author = await owner.GetFromJsonAsync<JsonElement>(ticket.Path, Ct);
        Assert.True(author.GetProperty("can").GetProperty("confirm").GetBoolean());
        var body = new { @fixed = true, resolution = author.GetProperty("resolution").GetGuid() };
        var path = ticket.Path + "/confirmation";
        using var forbidden = await AccountJourney.PostAsync(member, path, body, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        using var allowed = await AccountJourney.PostAsync(owner, path, body, Ct);
        Assert.Equal(HttpStatusCode.Accepted, allowed.StatusCode);
    }

    internal static async Task<uint> JoinVersionAsync(HttpClient member, Ticket ticket)
    {
        var mine = await member.GetFromJsonAsync<JsonElement>(Own, Ct);
        Assert.Empty(mine.GetProperty("items").EnumerateArray());
        var detail = await member.GetFromJsonAsync<JsonElement>(ticket.Path, Ct);
        Assert.True(detail.GetProperty("can").GetProperty("join").GetBoolean());
        Assert.False(detail.GetProperty("can").GetProperty("reply").GetBoolean());
        return detail.GetProperty("version").GetUInt32();
    }

    internal static async Task<HttpResponseMessage> JoinAsync(HttpClient member, Ticket ticket, uint version,
        string? key = null, string? text = Note)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, ticket.Path + "/joins");
        request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString("N"));
        request.Content = JsonContent.Create(new { text, version });
        return await member.SendAsync(request, Ct);
    }

    internal static async Task AssertCountsAsync(IServiceProvider root, Ticket ticket, int followers, int comments)
    {
        await using var scope = HelpdeskPermissionChange.Open(root, ticket.Tenant);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(followers, await db.Set<HelpdeskParticipant>()
            .CountAsync(row => row.RequestId == ticket.Id && row.UserId == ticket.Member.UserId, Ct));
        Assert.Equal(comments, await db.Set<HelpdeskMessage>().CountAsync(row => row.RequestId == ticket.Id, Ct));
    }

    private static async Task DeliverAsync(IServiceProvider root, Ticket ticket)
    {
        await using var scope = HelpdeskPermissionChange.Open(root, ticket.Tenant);
        foreach (var step in scope.ServiceProvider.GetServices<IHelpdeskSyncStep>())
            Assert.True((await step.ExecuteAsync(ticket.Id, Ct)).IsSuccess);
    }

    private static async Task ResolveAsync(IServiceProvider root, Ticket ticket)
    {
        await using var scope = HelpdeskPermissionChange.Open(root, ticket.Tenant);
        var services = scope.ServiceProvider;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            var row = await services.GetRequiredService<IHelpdeskSyncRepository>().LockAsync(ticket.Id, token);
            Assert.NotNull(row);
            var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            Assert.True(row.ApplyStatus(HelpdeskRequestStatus.Resolved, now));
            services.GetRequiredService<ApplicationDbContext>().Add(row.RecordFact(HelpdeskFactKind.Resolution, "status:1", now));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
    }

    internal async Task<Ticket> PrepareAsync(WebApplicationFactory<Program> host, HttpClient owner, HttpClient member,
        HelpdeskVisibility visibility = HelpdeskVisibility.Shared)
    {
        var author = await AccountJourney.RegisterAsync(host, owner, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, owner, author, "Adhesiones");
        using var registration = Client(host);
        var account = await AccountJourney.RegisterAsync(host, registration, Ct);
        var memberId = await InviteAsync(owner, member, tenant, account);
        await using var scope = HelpdeskPermissionChange.Open(host.Services, tenant);
        var services = scope.ServiceProvider;
        var actor = await services.GetRequiredService<IMemberReader>().FindByUserIdAsync(author.UserId, Ct);
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var row = HelpdeskRequest.Create(author.UserId, actor!.PeriodId!.Value, HelpdeskRequestOrigin.Web,
            HelpdeskRequestType.Problem, "Falla de guardado", "Detalle de ejemplo", visibility, now).Value;
        Assert.True(row.LinkTicket("4123516", "SOP-216", now));
        Assert.True(row.ApplyStatus(HelpdeskRequestStatus.InProgress, now));
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<IHelpdeskRequestRepository>().Add(row, HelpdeskParticipant.ForAuthor(row));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
        return new(tenant, row.Id, account, memberId);
    }

    private async Task<Guid> InviteAsync(HttpClient owner, HttpClient member, Guid tenant, AccountJourney account)
    {
        var (_, id) = await MembershipInvitation.InviteAsync(factory, owner, tenant, account.Email.Value, [], Ct);
        await MembershipInvitation.AcceptByLoginAsync(factory, member, account.Email.Value, Ct);
        await AccountJourney.AuthorizeAsync(member, "business", Ct, tenant);
        return id;
    }

    private WebApplicationFactory<Program> JoiningEnabled() =>
        factory.WithWebHostBuilder(builder =>
        {
            HelpdeskTestHost.Configure(builder, syncWorker: false);
            builder.UseSetting("Helpdesk:JoinWritesEnabled", "true");
        });

    private static HttpClient Client(WebApplicationFactory<Program> host) =>
        host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    internal sealed record Ticket(Guid Tenant, Guid Id, AccountJourney Member, Guid MemberId)
    {
        internal string Path => $"{Requests}/{Id}";
    }
}
