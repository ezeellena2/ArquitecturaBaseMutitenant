using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>B12/B13. Dos seguidores comparten el hilo, pero no el visto ni la facultad de confirmar del autor.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskTwoFollowersTests(ApiFactory factory)
{
    private const string Base = "/api/organization/helpdesk/";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Two_followers_read_independently_and_only_the_author_can_confirm_the_shared_resolution()
    {
        using var host = factory.WithWebHostBuilder(builder =>
        {
            HelpdeskTestHost.Configure(builder, syncWorker: false);
            builder.UseSetting("Helpdesk:JoinWritesEnabled", "true");
        });
        Assert.Equal("Testing", host.Services.GetRequiredService<IHostEnvironment>().EnvironmentName);
        using var owner = Client(host);
        using var first = Client(host);
        using var second = Client(host);
        var author = await AccountJourney.RegisterAsync(host, owner, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, owner, author, "Dos seguidores");
        var firstId = await InviteAsync(host, owner, first, tenant);
        var secondId = await InviteAsync(host, owner, second, tenant);
        Assert.NotEqual(firstId, secondId);
        var id = await SharedAsync(host.Services, tenant, author.UserId);
        var path = $"{Base}requests/{id}";
        var one = await JoinAsync(first, path, "También me pasa al guardar");
        var two = await JoinAsync(second, path, "Me pasa desde ayer");
        Assert.NotEqual(one, two);
        await PublishAndResolveAsync(host.Services, tenant, id);

        var detail = await owner.GetFromJsonAsync<JsonElement>(path, Ct);
        Assert.True(detail.GetProperty("can").GetProperty("confirm").GetBoolean());
        var resolution = detail.GetProperty("resolution").GetGuid();
        var a = await ReadAsync(first, path, one, two, resolution);
        var b = await ReadAsync(second, path, one, two, resolution);
        await MarkAsync(second, path, a, HttpStatusCode.NotFound);
        await AssertInboxAsync(first, id, unseen: true);
        await AssertInboxAsync(second, id, unseen: true);

        await MarkAsync(first, path, a, HttpStatusCode.NoContent);
        await AssertInboxAsync(first, id, unseen: false);
        await AssertInboxAsync(second, id, unseen: true);
        await MarkAsync(second, path, b, HttpStatusCode.NoContent);
        await AssertInboxAsync(second, id, unseen: false);
        await AssertInboxAsync(first, id, unseen: false);
        await AssertInboxAsync(owner, id, unseen: true);
        using var allowed = await AccountJourney.PostAsync(owner, path + "/confirmation", new { @fixed = true, resolution }, Ct);
        Assert.Equal(HttpStatusCode.Accepted, allowed.StatusCode);
    }

    private static HttpClient Client(WebApplicationFactory<Program> host) =>
        host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private async Task<Guid> InviteAsync(WebApplicationFactory<Program> host, HttpClient owner, HttpClient member, Guid tenant)
    {
        using var registration = Client(host);
        var account = await AccountJourney.RegisterAsync(host, registration, Ct);
        await MembershipInvitation.InviteAsync(factory, owner, tenant, account.Email.Value, [], Ct);
        await MembershipInvitation.AcceptByLoginAsync(factory, member, account.Email.Value, Ct);
        await AccountJourney.AuthorizeAsync(member, "business", Ct, tenant);
        return account.UserId;
    }

    private static async Task<Guid> JoinAsync(HttpClient member, string path, string text)
    {
        var detail = await member.GetFromJsonAsync<JsonElement>(path, Ct);
        Assert.True(detail.GetProperty("can").GetProperty("join").GetBoolean());
        var version = detail.GetProperty("version").GetUInt32();
        using var joined = await AccountJourney.PostAsync(member, path + "/joins", new { text, version }, Ct);
        Assert.Equal(HttpStatusCode.Accepted, joined.StatusCode);
        return (await joined.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
    }

    private static async Task<Seen> ReadAsync(HttpClient client, string path, Guid one, Guid two, Guid resolution)
    {
        var detail = await client.GetFromJsonAsync<JsonElement>(path, Ct);
        var can = detail.GetProperty("can");
        Assert.True(can.GetProperty("reply").GetBoolean());
        Assert.False(can.GetProperty("confirm").GetBoolean());
        Assert.False(can.GetProperty("delete").GetBoolean());
        var page = await client.GetFromJsonAsync<JsonElement>(path + "/messages", Ct);
        var messages = page.GetProperty("items").EnumerateArray().ToArray();
        Assert.Contains(messages, item => item.GetProperty("id").GetGuid() == one);
        Assert.Contains(messages, item => item.GetProperty("id").GetGuid() == two);
        Assert.Contains(messages, item => item.GetProperty("fromSupport").GetBoolean());
        using var denied = await AccountJourney.PostAsync(client, path + "/confirmation", new { @fixed = true, resolution }, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        var receipt = page.GetProperty("receipt").GetString();
        Assert.False(string.IsNullOrWhiteSpace(receipt));
        Assert.Equal(2, page.GetProperty("seenRevision").GetInt64());
        return new(2, receipt);
    }

    private static async Task MarkAsync(HttpClient client, string path, Seen seen, HttpStatusCode expected)
    {
        using var response = await client.PutAsJsonAsync(path + "/seen", seen, Ct);
        Assert.Equal(expected, response.StatusCode);
    }

    private static async Task AssertInboxAsync(HttpClient client, Guid id, bool unseen)
    {
        var page = await client.GetFromJsonAsync<JsonElement>(Base + "own-requests?onlyUnseen=true", Ct);
        Assert.Equal(unseen ? 1 : 0, page.GetProperty("unseen").GetInt32());
        Assert.Equal(unseen ? 1 : 0, page.GetProperty("totalCount").GetInt32());
        var rows = page.GetProperty("items").EnumerateArray();
        if (unseen) Assert.Equal(id, Assert.Single(rows).GetProperty("id").GetGuid());
        else Assert.Empty(rows);
    }

    private static async Task<Guid> SharedAsync(IServiceProvider root, Guid tenant, Guid author)
    {
        await using var scope = HelpdeskPermissionChange.Open(root, tenant);
        var services = scope.ServiceProvider;
        var actor = await services.GetRequiredService<IMemberReader>().FindByUserIdAsync(author, Ct);
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var row = HelpdeskRequest.Create(author, actor!.PeriodId!.Value, HelpdeskRequestOrigin.Web,
            HelpdeskRequestType.Problem, "Falla compartida", "Detalle de ejemplo", HelpdeskVisibility.Shared, now).Value;
        Assert.True(row.LinkTicket("4123516", "SOP-216", now));
        Assert.True(row.ApplyStatus(HelpdeskRequestStatus.InProgress, now));
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<IHelpdeskRequestRepository>().Add(row, HelpdeskParticipant.ForAuthor(row));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
        return row.Id;
    }

    private static async Task PublishAndResolveAsync(IServiceProvider root, Guid tenant, Guid id)
    {
        await using var scope = HelpdeskPermissionChange.Open(root, tenant);
        var services = scope.ServiceProvider;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            var row = await services.GetRequiredService<IHelpdeskSyncRepository>().LockAsync(id, token);
            Assert.NotNull(row);
            var db = services.GetRequiredService<ApplicationDbContext>();
            var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var reply = row.RecordFact(HelpdeskFactKind.Reply, "comment:123", now);
            db.Add(reply);
            db.Add(HelpdeskMessage.Publish(reply, "123", "Respuesta compartida", now));
            Assert.True(row.ApplyStatus(HelpdeskRequestStatus.Resolved, now));
            db.Add(row.RecordFact(HelpdeskFactKind.Resolution, "status:2", now));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
    }

    private sealed record Seen(long SeenRevision, string Receipt);
}
