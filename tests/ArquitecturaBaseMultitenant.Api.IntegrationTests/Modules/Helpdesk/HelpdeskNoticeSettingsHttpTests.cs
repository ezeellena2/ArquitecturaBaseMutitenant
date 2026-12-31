using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>B19 y F11. El aviso pertenece al período de la persona y el silencio solo alcanza su propia participación.</summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class HelpdeskNoticeSettingsHttpTests(ApiFactory factory)
{
    private const string Base = "/api/organization/helpdesk/";
    private const string Preferences = Base + "notice-preferences";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static UpdateHelpdeskNoticePreferencesRequest Choices => new(false, true, false, 0);
    private static HelpdeskNoticePreferencesResponse Initial => new(false, false, false, 0, true, true, false, true, null, null);
    private static string For(Guid id) => $"{Preferences}?requestId={id}";
    private static string Mute(Guid id) => $"{Base}requests/{id}/mute";

    [Fact]
    public async Task The_three_routes_require_business_access_and_an_enabled_module()
    {
        using var host = Installed();
        using var client = Client(host);
        await AssertDeniedAsync(HttpStatusCode.Unauthorized);
        var account = await AccountJourney.RegisterAsync(host, client, Ct);
        await AssertDeniedAsync(HttpStatusCode.Forbidden);
        var tenant = await OrganizationJourney.StageAsync(host, account, "Sin soporte", Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenant);
        await AssertDeniedAsync(HttpStatusCode.NotFound);

        async Task AssertDeniedAsync(HttpStatusCode status)
        {
            using var read = await client.GetAsync(Preferences, Ct);
            using var write = await client.PutAsJsonAsync(Preferences, Choices, Ct);
            using var mute = await client.PutAsJsonAsync(Mute(Guid.NewGuid()), new MuteHelpdeskRequest(null, 1), Ct);
            Assert.Equal(status, read.StatusCode);
            Assert.Equal(status, write.StatusCode);
            Assert.Equal(status, mute.StatusCode);
        }
    }

    [Fact]
    public async Task Replicas_serialize_the_first_opt_in_and_the_same_account_starts_over_in_another_organization()
    {
        using var host = Installed();
        var hold = new CommitHold(db => db.ChangeTracker.Entries<HelpdeskNoticePreference>().Any());
        using var replica = host.WithWebHostBuilder(hold.Install);
        using var first = Client(replica);
        using var second = Client(host);
        var account = await AccountJourney.RegisterAsync(replica, first, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(replica, first, account, "Avisos A");
        second.DefaultRequestHeaders.Authorization = first.DefaultRequestHeaders.Authorization;
        Assert.Equal(Initial, await ReadAsync(first));
        using var invalid = await first.PutAsJsonAsync(Preferences, Choices with { Reopening = null }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        var (winner, loser) = await hold.RaceAsync(replica.Services,
            () => first.PutAsJsonAsync(Preferences, Choices, Ct),
            () => second.PutAsJsonAsync(Preferences, Choices with { Reply = true }, Ct), Ct);
        using var accepted = await winner;
        using var conflict = await loser;
        Assert.True(hold.SecondWaited);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        var saved = await accepted.Content.ReadFromJsonAsync<HelpdeskNoticePreferencesResponse>(Ct);
        Assert.NotNull(saved);
        Assert.NotEqual(0u, saved.Version);
        Assert.Equal(Initial with { Resolution = true, Version = saved.Version }, saved);
        Assert.Equal(saved, await ReadAsync(second));

        using var created = await HelpdeskRequestPersistenceTests.SubmitAsync(first, Guid.NewGuid().ToString("N"), "Pedido privado");
        Assert.Equal(HttpStatusCode.Accepted, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        var original = await ReadAsync(first, id);
        Assert.NotNull(original.MuteVersion);
        var other = await HelpdeskRequestPersistenceTests.EnableAsync(replica, first, account, "Avisos B");
        Assert.NotEqual(tenant, other);
        Assert.Equal(Initial, await ReadAsync(first));
        await AssertHiddenAsync(first, id, original.MuteVersion.Value);
        await AccountJourney.AuthorizeAsync(first, "business", Ct, tenant);
        Assert.Equal(original, await ReadAsync(first, id));
    }

    [Fact]
    public async Task A_follower_can_mute_a_resolution_without_read_all_only_until_the_membership_ends()
    {
        using var host = Installed();
        using var owner = Client(host);
        var author = await AccountJourney.RegisterAsync(host, owner, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, owner, author, "Avisos de participantes");
        using var registration = Client(host);
        var account = await AccountJourney.RegisterAsync(host, registration, Ct);
        using var follower = Client(host);
        var memberId = await InviteAsync(follower);
        var (shared, hidden, other) = await SeedAsync(host.Services, tenant, author.UserId, account.UserId);
        using var all = await follower.GetAsync(Base + "requests", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, all.StatusCode);
        using var optedIn = await follower.PutAsJsonAsync(Preferences, Choices, Ct);
        Assert.Equal(HttpStatusCode.OK, optedIn.StatusCode);
        var current = await ReadAsync(follower, shared);
        Assert.True(current.Resolution);
        Assert.NotNull(current.MuteVersion);
        Assert.Equal(Initial, await ReadAsync(owner));
        await AssertHiddenAsync(follower, hidden, current.MuteVersion.Value);
        await AssertHiddenAsync(follower, other, current.MuteVersion.Value);
        var authorSettings = await ReadAsync(owner, shared);
        var now = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        await CheckMuteAsync(follower, shared, current, StoredInstant.Truncate(now.AddHours(2)));
        Assert.Equal(authorSettings, await ReadAsync(owner, shared));

        var membership = $"/api/users/{memberId}";
        var data = await owner.GetFromJsonAsync<JsonElement>(membership, Ct);
        using var removed = await owner.DeleteAsync($"{membership}?version={data.GetProperty("version").GetUInt32()}", Ct);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        await using var scope = HelpdeskPermissionChange.Open(host.Services, tenant);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.False(await db.Set<HelpdeskNoticePreference>().AnyAsync(row => row.UserId == account.UserId, Ct));
        Assert.False(await db.Set<HelpdeskParticipant>().AnyAsync(row => row.UserId == account.UserId, Ct));
        Assert.False(await db.Set<HelpdeskNoticeDelivery>().AnyAsync(row => row.UserId == account.UserId, Ct));
        Assert.True(await db.Set<HelpdeskNoticeDelivery>().AnyAsync(row => row.UserId == author.UserId, Ct));
        using var returning = Client(host);
        Assert.Equal(memberId, await InviteAsync(returning));
        Assert.Equal(Initial, await ReadAsync(returning));
        await AssertHiddenAsync(returning, shared, current.MuteVersion.Value);

        async Task<Guid> InviteAsync(HttpClient member)
        {
            var (_, id) = await MembershipInvitation.InviteAsync(factory, owner, tenant, account.Email.Value, [], Ct);
            await MembershipInvitation.AcceptByLoginAsync(factory, member, account.Email.Value, Ct);
            await AccountJourney.AuthorizeAsync(member, "business", Ct, tenant);
            return id;
        }
    }

    private static async Task CheckMuteAsync(HttpClient follower, Guid id, HelpdeskNoticePreferencesResponse original,
        DateTime untilUtc)
    {
        var path = Mute(id);
        using var muted = await follower.PutAsJsonAsync(path, new MuteHelpdeskRequest(untilUtc, original.MuteVersion), Ct);
        Assert.Equal(HttpStatusCode.NoContent, muted.StatusCode);
        var saved = await ReadAsync(follower, id);
        Assert.NotNull(saved.MuteVersion);
        Assert.NotEqual(original.MuteVersion, saved.MuteVersion);
        Assert.Equal(original with { MutedUntilUtc = untilUtc, MuteVersion = saved.MuteVersion }, saved);
        Assert.Equal(original with { MuteVersion = null }, await ReadAsync(follower));
        using var stale = await follower.PutAsJsonAsync(path, new MuteHelpdeskRequest(null, original.MuteVersion), Ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using var missing = await follower.PutAsJsonAsync(path, new { version = saved.MuteVersion }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(saved, await ReadAsync(follower, id));
        using var resume = await follower.PutAsJsonAsync(path, new MuteHelpdeskRequest(null, saved.MuteVersion), Ct);
        Assert.Equal(HttpStatusCode.NoContent, resume.StatusCode);
        Assert.Null((await ReadAsync(follower, id)).MutedUntilUtc);
    }

    private static async Task AssertHiddenAsync(HttpClient client, Guid id, uint version)
    {
        using var read = await client.GetAsync(For(id), Ct);
        using var mute = await client.PutAsJsonAsync(Mute(id), new MuteHelpdeskRequest(null, version), Ct);
        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, mute.StatusCode);
    }

    private static async Task<HelpdeskNoticePreferencesResponse> ReadAsync(HttpClient client, Guid? id = null) =>
        Assert.IsType<HelpdeskNoticePreferencesResponse>(await client.GetFromJsonAsync<HelpdeskNoticePreferencesResponse>(
            id is { } request ? For(request) : Preferences, Ct));

    private static async Task<(Guid Shared, Guid Hidden, Guid Other)> SeedAsync(IServiceProvider root, Guid tenant,
        Guid author, Guid follower)
    {
        await using var scope = HelpdeskPermissionChange.Open(root, tenant);
        var services = scope.ServiceProvider;
        var reader = services.GetRequiredService<IMemberReader>();
        var authorPeriod = (await reader.FindByUserIdAsync(author, Ct))!.PeriodId!.Value;
        var period = (await reader.FindByUserIdAsync(follower, Ct))!.PeriodId!.Value;
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var shared = Create(HelpdeskVisibility.Shared);
        var hidden = Create(HelpdeskVisibility.Private);
        var other = Create(HelpdeskVisibility.Shared);
        var repository = services.GetRequiredService<IHelpdeskRequestRepository>();
        var db = services.GetRequiredService<ApplicationDbContext>();
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            foreach (var row in new[] { shared, hidden, other }) repository.Add(row, HelpdeskParticipant.ForAuthor(row));
            db.Add(HelpdeskParticipant.ForFollower(shared, follower, period));
            // Ni siquiera una participación incoherente habilita un privado de otra persona.
            var forged = HelpdeskParticipant.ForAuthor(hidden);
            db.Entry(forged).CurrentValues.SetValues(new { UserId = follower, PeriodId = period });
            db.Add(forged);
            Assert.True(shared.LinkTicket("921581", "SOP-921581", now.AddMinutes(-1)));
            var fact = shared.RecordFact(HelpdeskFactKind.Resolution, "status:1", now);
            db.Add(fact);
            Assert.True(shared.ApplyStatus(HelpdeskRequestStatus.Resolved, now));
            db.Add(HelpdeskNoticeDelivery.For(fact, follower, period, Guid.NewGuid()));
            db.Add(HelpdeskNoticeDelivery.For(fact, author, authorPeriod, Guid.NewGuid()));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
        return (shared.Id, hidden.Id, other.Id);

        HelpdeskRequest Create(HelpdeskVisibility visibility) => HelpdeskRequest.Create(author, authorPeriod,
            HelpdeskRequestOrigin.Web, HelpdeskRequestType.Problem, "Preferencias del pedido", "Ejemplo de prueba",
            visibility, now.AddHours(-1)).Value;
    }

    private WebApplicationFactory<Program> Installed() => factory.WithWebHostBuilder(builder =>
    {
        HelpdeskTestHost.Configure(builder, syncWorker: false);
        builder.ConfigureTestServices(services => services.AddSingleton<IServiceNoticeAvailability>(new Available()));
    });

    private static HttpClient Client(WebApplicationFactory<Program> host) =>
        host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private sealed class Available : IServiceNoticeAvailability
    {
        public Task<ServiceNoticeAvailability> ReadAsync(Guid userId, CancellationToken ct) =>
            Task.FromResult(new ServiceNoticeAvailability(true, true, false, true));
    }
}
