using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>B12. Solo la resolución vigente admite una respuesta del autor, incluso al repetir el envío en otra copia.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskConfirmationTests(ApiFactory factory)
{
    // La bandeja no admite dos pedidos con el mismo ticket, y las pruebas comparten la base.
    private static int lastTicket = 731_000;
    private static string NextTicket() => Interlocked.Increment(ref lastTicket).ToString(CultureInfo.InvariantCulture);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Only_the_second_resolution_can_be_confirmed_and_redelivery_posts_one_comment(bool fixedIssue)
    {
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        var jira = new SimulatedJira(clock);
        using var host = Host(clock, jira);
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, client, owner, "Dos resoluciones");
        var ticket = await SeedAsync(host.Services, tenant, owner.UserId, clock, follower: false, jira.JiraId);
        jira.Target = new(tenant, ticket.Id);
        var key = Guid.NewGuid().ToString("N");

        Assert.Equal(HttpStatusCode.Conflict, await ConfirmAsync(client, ticket.Id, ticket.Previous, fixedIssue));
        Assert.Equal(HttpStatusCode.Accepted, await ConfirmAsync(client, ticket.Id, ticket.Current, fixedIssue, key));
        Assert.Equal(HttpStatusCode.Accepted, await ConfirmAsync(client, ticket.Id, ticket.Current, fixedIssue, key));
        Assert.Equal(HttpStatusCode.Conflict, await ConfirmAsync(client, ticket.Id, ticket.Current, !fixedIssue));
        var queued = Assert.Single(await MessagesAsync(client, ticket.Id));
        Assert.False(queued.GetProperty("fromSupport").GetBoolean());
        Assert.Empty(jira.Comments);
        Assert.Empty(jira.ReopenChecks);

        using var replica = host.WithWebHostBuilder(_ => { });
        await DeliverAsync(host.Services, jira.Target);
        await DeliverAsync(replica.Services, jira.Target);
        await DeliverAsync(host.Services, jira.Target);
        var comment = Assert.Single(jira.Comments);
        Assert.NotEqual(Guid.Empty, comment.Id);
        Assert.Equal(queued.GetProperty("id").GetGuid(), comment.Id);
        var delivered = Assert.Single(await MessagesAsync(client, ticket.Id));
        Assert.Equal(comment.Id, delivered.GetProperty("id").GetGuid());
        Assert.Equal("Delivered", delivered.GetProperty("deliveryState").GetString());
        Assert.False(string.IsNullOrWhiteSpace(comment.Text));
        if (fixedIssue)
        {
            Assert.Empty(jira.ReopenChecks);
        }
        else
        {
            Assert.Contains("Todavía falla", comment.Text, StringComparison.Ordinal);
            Assert.Equal(comment.Id, Assert.Single(jira.ReopenChecks));
        }
    }

    [Theory]
    [InlineData(true, HttpStatusCode.Forbidden)]
    [InlineData(false, HttpStatusCode.Conflict)]
    public async Task A_follower_or_the_author_at_the_deadline_cannot_reopen(bool follower, HttpStatusCode expected)
    {
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        var jira = new SimulatedJira(clock);
        using var host = Host(clock, jira);
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, client, owner, "Confirmación");
        var ticket = await SeedAsync(host.Services, tenant, owner.UserId, clock, follower, jira.JiraId);
        jira.Target = new(tenant, ticket.Id);
        Assert.Empty(await MessagesAsync(client, ticket.Id));
        if (!follower) clock.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal(HttpStatusCode.NotFound, await ConfirmAsync(client, Guid.CreateVersion7(), ticket.Current, false));
        Assert.Equal(expected, await ConfirmAsync(client, ticket.Id, ticket.Current, false));
        await DeliverAsync(host.Services, jira.Target);
        Assert.Empty(await MessagesAsync(client, ticket.Id));
        Assert.Empty(jira.Comments);
        Assert.Empty(jira.ReopenChecks);
    }

    [Fact]
    public async Task A_reopening_that_Jira_rejects_stops_in_sight_and_keeps_the_reply_until_it_is_resumed()
    {
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        var jira = new SimulatedJira(clock);
        var notices = new HelpdeskNoticeRecorder();
        using var installed = Host(clock, jira);
        using var host = notices.Attach(installed);
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, client, owner, "Sin transición");
        var ticket = await SeedAsync(host.Services, tenant, owner.UserId, clock, follower: false, jira.JiraId);
        jira.Target = new(tenant, ticket.Id);
        Assert.Equal(HttpStatusCode.Accepted, await ConfirmAsync(client, ticket.Id, ticket.Current, false));

        // Una caída pasajera se vuelve a intentar sola.
        jira.ReopenFailure = HelpdeskTicketOutcome.Unavailable;
        await DeliverAsync(host.Services, jira.Target);
        Assert.Equal("Pending", await StateAsync());
        Assert.Equal(StoredInstant.Truncate(clock.GetUtcNow().UtcDateTime.AddMinutes(1)),
            await ChangeAsync(row => row.NextAttemptAtUtc));

        jira.ReopenFailure = HelpdeskTicketOutcome.Rejected;
        var before = notices.Count(ticket.Id, owner.UserId);
        await DeliverAsync(host.Services, jira.Target);
        await DeliverAsync(host.Services, jira.Target);
        Assert.Equal(2, jira.ReopenChecks.Count);
        Assert.Equal("Stopped", await StateAsync());
        Assert.Equal(before + 1, notices.Count(ticket.Id, owner.UserId));
        Assert.Empty(jira.Comments);

        // Plataforma corrige el tablero y reanuda: se reabre y sale el mismo texto, una vez.
        jira.ReopenFailure = null;
        Assert.True(await ChangeAsync(row => row.ResumeDelivery(clock.GetUtcNow().UtcDateTime)));
        for (var turn = 0; turn < 3; turn++) await DeliverAsync(host.Services, jira.Target);
        Assert.Contains("Todavía falla", Assert.Single(jira.Comments).Text, StringComparison.Ordinal);
        Assert.Equal("Delivered", await StateAsync());

        async Task<string?> StateAsync() =>
            Assert.Single(await MessagesAsync(client, ticket.Id)).GetProperty("deliveryState").GetString();

        async Task<T> ChangeAsync<T>(Func<HelpdeskRequest, T> change)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var services = scope.ServiceProvider;
            services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
            var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync<Result<T>>(async token =>
                change((await services.GetRequiredService<IHelpdeskSyncRepository>().LockAsync(ticket.Id, token))!),
                CommitPolicy.OnSuccess, Ct);
            return result.Value;
        }
    }

    [Fact]
    public async Task Reopening_goes_through_Jira_once_before_the_comment()
    {
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        using var board = new Board(clock);
        using var host = factory.WithWebHostBuilder(builder =>
        {
            HelpdeskTestHost.Configure(builder, syncWorker: false);
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<TimeProvider>(clock);
                services.ConfigureAll<HttpClientFactoryOptions>(options =>
                    options.HttpMessageHandlerBuilderActions.Add(handler => handler.PrimaryHandler = board));
            });
        });
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, client, owner, "Tablero real");
        var ticket = await SeedAsync(host.Services, tenant, owner.UserId, clock, follower: false, board.JiraId);
        board.Target = new(tenant, ticket.Id);
        Assert.Equal(HttpStatusCode.Accepted, await ConfirmAsync(client, ticket.Id, ticket.Current, false));

        for (var turn = 0; turn < 3; turn++) await DeliverAsync(host.Services, board.Target);

        Assert.Equal(["transitions", "comment"], board.Writes.Select(write => write.Resource));
        Assert.Contains("\"21\"", board.Writes[0].Body, StringComparison.Ordinal);
        Assert.Contains("a falla", board.Writes[1].Body, StringComparison.Ordinal);
        Assert.Equal("Delivered", Assert.Single(await MessagesAsync(client, ticket.Id)).GetProperty("deliveryState").GetString());
        // Sin esperar una señal de Jira, la ficha deja de decir que está resuelto.
        var detail = await client.GetFromJsonAsync<JsonElement>($"/api/organization/helpdesk/requests/{ticket.Id}", Ct);
        Assert.Equal("InProgress", detail.GetProperty("request").GetProperty("status").GetString());
    }

    /// <summary>El pedido en un tablero con dos columnas en curso, servido por HTTP al cliente de verdad.</summary>
    private sealed class Board(TimeProvider clock) : HttpMessageHandler
    {
        private const string Site = "https://soporte.example.test";
        internal string JiraId { get; } = NextTicket();
        private string Path => "/rest/api/3/issue/" + JiraId;
        internal HelpdeskTicketTarget Target { get; set; }
        internal List<(string Resource, string Body)> Writes { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal(Site, request.RequestUri!.GetLeftPart(UriPartial.Authority));
            var path = request.RequestUri.AbsolutePath;
            if (request.Method == HttpMethod.Post)
            {
                var resource = path[(Path.Length + 1)..];
                Writes.Add((resource, await request.Content!.ReadAsStringAsync(ct)));
                return resource == "comment" ? Json(new { id = "812" }, HttpStatusCode.Created) : new(HttpStatusCode.NoContent);
            }
            if (path == "/rest/api/3/myself") return Json(new { accountId = "servicio" });
            Assert.StartsWith(Path, path, StringComparison.Ordinal);
            return path[Path.Length..] switch
            {
                "" => Json(new
                {
                    id = JiraId,
                    key = "SOP-" + JiraId,
                    self = Site + Path,
                    fields = new
                    {
                        project = new { key = "SOP" },
                        labels = new[] { "cliente-prueba", Target.OrganizationLabel, Target.RequestLabel },
                        updated = clock.GetUtcNow().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'+0000'", CultureInfo.InvariantCulture),
                        status = new { statusCategory = new { key = Writes.Count == 0 ? "done" : "indeterminate" } },
                    },
                }),
                "/transitions" => Json(new
                {
                    transitions = new[] { ("31", "Listo", "done"), ("21", "En curso", "indeterminate"), ("22", "En revisión", "indeterminate") }
                        .Select(move => new { id = move.Item1, name = move.Item2, to = new { statusCategory = new { key = move.Item3 } } }),
                }),
                "/comment" => Json(new { startAt = 0, maxResults = 100, total = 0, comments = Array.Empty<object>() }),
                "/changelog" => Json(new { startAt = 0, maxResults = 100, total = 0, isLast = true, values = Array.Empty<object>() }),
                _ => throw new InvalidOperationException(path),
            };
        }

        private static HttpResponseMessage Json(object value, HttpStatusCode status = HttpStatusCode.OK) =>
            new(status) { Content = JsonContent.Create(value, value.GetType()) };
    }

    private WebApplicationFactory<Program> Host(FakeTimeProvider clock, SimulatedJira jira) =>
        factory.WithWebHostBuilder(builder =>
        {
            HelpdeskTestHost.Configure(builder, syncWorker: false);
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<TimeProvider>(clock);
                services.AddSingleton<IHelpdeskTicketClient>(jira);
                services.AddSingleton<IHelpdeskConversationClient>(jira);
            });
        });

    private static async Task<JsonElement[]> MessagesAsync(HttpClient client, Guid id)
    {
        var page = await client.GetFromJsonAsync<JsonElement>($"/api/organization/helpdesk/requests/{id}/messages", Ct);
        Assert.False(string.IsNullOrWhiteSpace(page.GetProperty("receipt").GetString()));
        return page.GetProperty("items").EnumerateArray().ToArray();
    }

    private static async Task<HttpStatusCode> ConfirmAsync(HttpClient client, Guid id, Guid resolution, bool fixedIssue,
        string? key = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/organization/helpdesk/requests/{id}/confirmation");
        request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString("N"));
        request.Content = JsonContent.Create(new { @fixed = fixedIssue, resolution, text = fixedIssue ? null : "Todavía falla" });
        using var response = await client.SendAsync(request, Ct);
        return response.StatusCode;
    }

    private static async Task<(Guid Id, Guid Previous, Guid Current)> SeedAsync(IServiceProvider provider,
        Guid tenant, Guid user, TimeProvider clock, bool follower, string jiraId)
    {
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
        var member = await services.GetRequiredService<IMemberReader>().FindByUserIdAsync(user, Ct);
        var period = member!.PeriodId!.Value;
        // Plazo inicial de siete días. La sesión acaba de empezar y no vence al pasar el último segundo.
        var now = StoredInstant.Truncate(clock.GetUtcNow().UtcDateTime);
        var closed = follower ? now.AddMinutes(-1) : now.AddDays(-7).AddSeconds(1);
        var created = closed.AddHours(-1);
        var request = HelpdeskRequest.Create(follower ? Guid.CreateVersion7() : user, follower ? Guid.CreateVersion7() : period,
            HelpdeskRequestOrigin.Web, HelpdeskRequestType.Problem, "Error al guardar", "Detalle",
            HelpdeskVisibility.Shared, created).Value;
        Assert.True(request.LinkTicket(jiraId, "SOP-" + jiraId, created));
        Assert.True(request.ApplyStatus(HelpdeskRequestStatus.Resolved, closed.AddMinutes(-2)));
        var first = request.RecordFact(HelpdeskFactKind.Resolution, "status:1", closed.AddMinutes(-2));
        Assert.True(request.ApplyStatus(HelpdeskRequestStatus.InProgress, closed.AddMinutes(-1)));
        var reopened = request.RecordFact(HelpdeskFactKind.Reopening, "status:2", closed.AddMinutes(-1));
        Assert.True(request.ApplyStatus(HelpdeskRequestStatus.Resolved, closed));
        var last = request.RecordFact(HelpdeskFactKind.Resolution, "status:3", closed);
        Assert.NotEqual(first.Episode, last.Episode);
        Assert.Equal(reopened.Episode, last.Episode);
        Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            services.GetRequiredService<IHelpdeskRequestRepository>().Add(request, HelpdeskParticipant.ForAuthor(request));
            db.AddRange(first, reopened, last);
            if (follower)
            {
                // S4 dará de alta al seguidor. Acá solo preparamos la segunda participación, sin cambiar la autoría.
                var other = HelpdeskParticipant.ForAuthor(request);
                db.Entry(other).CurrentValues.SetValues(new { UserId = user, PeriodId = period });
                db.Add(other);
            }
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        return (request.Id, first.Id, last.Id);
    }

    private static async Task DeliverAsync(IServiceProvider provider, HelpdeskTicketTarget target)
    {
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(target.OrganizationId, TenantKind.Business);
        foreach (var step in services.GetServices<IHelpdeskSyncStep>())
            Assert.True((await step.ExecuteAsync(target.RequestId, Ct)).IsSuccess);
    }

    private sealed class SimulatedJira(TimeProvider clock) : IHelpdeskTicketClient, IHelpdeskConversationClient
    {
        public HelpdeskTicketTarget Target { get; set; }
        public List<(Guid Id, string Text)> Comments { get; } = [];
        public List<Guid> ReopenChecks { get; } = [];
        public string JiraId { get; } = NextTicket();
        public HelpdeskTicketOutcome? ReopenFailure { get; set; }
        private bool reopened;

        public Task<HelpdeskTicketResult> ReopenAsync(HelpdeskTicketTarget target, string jiraId, Guid messageId, CancellationToken ct)
        {
            // El ticket ya se reabrió en Jira. El adaptador devuelve el estado que leyó, sin publicar otra transición.
            ReopenChecks.Add(messageId);
            if (ReopenFailure is { } failure) return Task.FromResult(new HelpdeskTicketResult(failure));
            reopened = true;
            return ReadAsync(target, jiraId, ct);
        }

        public Task<HelpdeskTicketResult> JoinCommentAsync(HelpdeskTicketTarget target, string jiraId, Guid messageId, string text, CancellationToken ct) =>
            throw new InvalidOperationException("Unexpected join.");

        public Task<HelpdeskTicketResult> CommentAsync(HelpdeskTicketTarget target, string jiraId, Guid messageId, string text,
            CancellationToken ct)
        {
            Assert.Equal(Target, target);
            Assert.Equal(JiraId, jiraId);
            Comments.Add((messageId, text));
            return Task.FromResult(new HelpdeskTicketResult(HelpdeskTicketOutcome.Linked, "812"));
        }

        public Task<HelpdeskTicketResult> ReadAsync(HelpdeskTicketTarget target, string jiraId, CancellationToken ct)
        {
            Assert.Equal(Target, target);
            Assert.Equal(JiraId, jiraId);
            return Task.FromResult(new HelpdeskTicketResult(HelpdeskTicketOutcome.Linked, jiraId, "SOP-" + JiraId,
                clock.GetUtcNow().UtcDateTime, reopened ? HelpdeskRequestStatus.InProgress : HelpdeskRequestStatus.Resolved));
        }

        public Task<HelpdeskConversationResult> ReadConversationAsync(HelpdeskTicketTarget target, string jiraId, CancellationToken ct)
        {
            Assert.Equal(Target, target);
            Assert.Equal(JiraId, jiraId);
            var now = clock.GetUtcNow().UtcDateTime;
            var receipts = Comments.Select(comment => new HelpdeskComment("812", null, now, now, comment.Id)).ToArray();
            return Task.FromResult(new HelpdeskConversationResult(HelpdeskTicketOutcome.Linked, receipts, [], true));
        }

        public Task<HelpdeskTicketResult> FindAsync(HelpdeskTicketTarget target, CancellationToken ct) =>
            throw new InvalidOperationException("Unexpected search.");

        public Task<HelpdeskTicketResult> CreateAsync(HelpdeskTicketDraft draft, CancellationToken ct) =>
            throw new InvalidOperationException("Unexpected creation.");

        public Task<HelpdeskTicketChanges> ChangesAsync(string? nextPageToken, CancellationToken ct) =>
            throw new InvalidOperationException("Unexpected sweep.");
    }
}
