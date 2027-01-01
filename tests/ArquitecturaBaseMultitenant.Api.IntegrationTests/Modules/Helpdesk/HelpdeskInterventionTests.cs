using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Dos intentos sobre la misma entrega solo pueden producir una decisión y una salida.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskInterventionTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string Reason = "Revisé la cuenta técnica";
    private const string Manage = PlatformPermissions.Helpdesk.Manage;
    private static readonly DateTime Start = new(2026, 12, 30, 9, 0, 0, DateTimeKind.Utc);
    private static readonly HelpdeskInterventionMatch First = new("71", "SOP-1", Start);
    private static readonly HelpdeskInterventionMatch Second = new("72", "SOP-2", Start.AddMinutes(1));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Only_a_current_choice_can_be_committed_once_even_with_two_confirmations(bool link)
    {
        var jira = new Search { Results = link ? [First, Second] : [] };
        using var host = Host(jira);
        var target = await SeedAsync(host);
        using var client = Client(host);
        var actor = await AuthorizeAsync(host, client, Manage);
        var path = Path(target);
        using var opening = await client.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.OK, opening.StatusCode);
        var offer = await opening.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(link ? "Link" : "Resume", offer.GetProperty("action").GetString());
        var candidates = offer.GetProperty("candidates");
        Assert.Equal(link ? 2 : 0, candidates.GetArrayLength());
        Assert.False(offer.TryGetProperty("key", out _));
        if (link)
        {
            Assert.Equal("SOP-2", candidates[1].GetProperty("key").GetString());
            Assert.Equal(Second.CreatedAtUtc, candidates[1].GetProperty("createdAtUtc").GetDateTime());
            Assert.False(candidates[1].TryGetProperty("jiraId", out _));
        }
        Assert.Equal(target, jira.Target);
        var before = await ReadAsync(host, target);
        Assert.Equal(HelpdeskDeliveryState.Stopped, before.DeliveryState);
        Assert.Equal(before.Version, offer.GetProperty("version").GetUInt32());
        Assert.Empty(await DecisionsAsync(host, actor));
        var command = new HelpdeskInterventionRequest(link ? "Link" : "Resume", before.Version,
            link ? Second.Key : null, Reason);
        using var invalid = await client.PutAsJsonAsync(path, command with { Reason = "  " }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        var responses = await Task.WhenAll(client.PutAsJsonAsync(path, command, Ct), client.PutAsJsonAsync(path, command, Ct));
        using var success = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.NoContent);
        using var conflict = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        var after = await ReadAsync(host, target);
        Assert.Equal(link ? HelpdeskDeliveryState.Delivered : HelpdeskDeliveryState.Uncertain, after.DeliveryState);
        Assert.Equal(link ? Second.JiraId : null, after.JiraId);
        Assert.Equal(before.Revision + 1, after.Revision);
        Assert.NotNull(after.NextAttemptAtUtc);
        var decision = Assert.Single(await DecisionsAsync(host, actor));
        Assert.Equal(target.OrganizationId, decision.TargetTenantId);
        Assert.Contains(target.RequestId.ToString(), decision.Changes);
        Assert.Contains("helpdeskLinkSelected", decision.Changes);
        Assert.DoesNotContain("Solo para la prueba", decision.Changes);
    }

    [Fact]
    public async Task Direct_read_only_access_ambiguous_choice_and_stale_or_incomplete_results_have_no_effect()
    {
        var jira = new Search { Results = [First, Second] };
        using var host = Host(jira);
        var target = await SeedAsync(host);
        using var viewer = Client(host);
        await AuthorizeAsync(host, viewer, PlatformPermissions.Helpdesk.Read);
        var path = Path(target);
        var before = await ReadAsync(host, target);
        var command = new HelpdeskInterventionRequest("Link", before.Version, Second.Key, Reason);
        using var deniedGet = await viewer.GetAsync(path, Ct);
        using var deniedPut = await viewer.PutAsJsonAsync(path, command, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, deniedGet.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, deniedPut.StatusCode);
        Assert.Null(jira.Target);
        using var manager = Client(host);
        var actor = await AuthorizeAsync(host, manager, Manage);
        using var missing = await manager.PutAsJsonAsync(path, command with { Key = null }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        using var stale = await manager.PutAsJsonAsync(path, command with { Version = before.Version + 1 }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using var forged = await manager.PutAsJsonAsync(path, command with { Key = "SOP-99" }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, forged.StatusCode);
        using var resume = await manager.PutAsJsonAsync(path, command with { Action = "Resume", Key = null }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, resume.StatusCode);
        jira.Results = [First];
        using var changed = await manager.PutAsJsonAsync(path, command, Ct);
        Assert.Equal(HttpStatusCode.Conflict, changed.StatusCode);
        jira.Results = null;
        using var unavailable = await manager.PutAsJsonAsync(path, command with { Action = "Resume", Key = null }, Ct);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, unavailable.StatusCode);
        Assert.Equal(before.Version, (await ReadAsync(host, target)).Version);
        Assert.Empty(await DecisionsAsync(host, actor));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Revoking_management_during_lookup_hides_candidates_and_prevents_confirmation(bool writing)
    {
        var jira = new Search { Results = [First, Second] };
        using var host = Host(jira);
        var target = await SeedAsync(host);
        using var manager = Client(host);
        var actor = await AuthorizeAsync(host, manager, Manage);
        var before = await ReadAsync(host, target);
        jira.DuringLookup = () => PlatformOperators.GrantAsync(host.Services, actor, [PlatformPermissions.Helpdesk.Read], Ct);
        var command = new HelpdeskInterventionRequest("Link", before.Version, Second.Key, Reason);
        using var denied = writing ? await manager.PutAsJsonAsync(Path(target), command, Ct) : await manager.GetAsync(Path(target), Ct);
        Assert.Equal(target, jira.Target);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.DoesNotContain(Second.Key, await denied.Content.ReadAsStringAsync(Ct));
        Assert.Equal(before.Version, (await ReadAsync(host, target)).Version);
        Assert.Empty(await DecisionsAsync(host, actor));
    }

    [Fact]
    public async Task Losing_recent_proof_while_looking_up_jira_prevents_writes()
    {
        var jira = new Search { Results = [] };
        using var host = Host(jira);
        var target = await SeedAsync(host);
        using var manager = Client(host);
        var actor = await AuthorizeAsync(host, manager, Manage);
        var before = await ReadAsync(host, target);
        jira.DuringLookup = async () =>
        {
            await using var scope = host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var expired = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddMinutes(-1);
            Assert.Equal(1, await db.PlatformSessions.Where(s => s.UserId == actor)
                .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.RecentProofUntilUtc, expired), Ct));
        };
        var command = new HelpdeskInterventionRequest("Resume", before.Version, null, Reason);
        using var denied = await manager.PutAsJsonAsync(Path(target), command, Ct);
        Assert.Equal(target, jira.Target);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal(before.Version, (await ReadAsync(host, target)).Version);
        Assert.Empty(await DecisionsAsync(host, actor));
    }

    private static string Path(HelpdeskTicketTarget target) => $"/api/platform/helpdesk/requests/{target.RequestId}/intervention";

    private WebApplicationFactory<Program> Host(Search search) => factory.WithWebHostBuilder(builder =>
    {
        HelpdeskTestHost.Configure(builder, syncWorker: false);
        builder.ConfigureTestServices(services => services.AddSingleton<IHelpdeskInterventionClient>(search));
    });

    private static HttpClient Client(WebApplicationFactory<Program> host) =>
        host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private static async Task<Guid> AuthorizeAsync(WebApplicationFactory<Program> host, HttpClient client, string permission)
    {
        var user = await AccountJourney.RegisterAsync(host, client, Ct);
        await PlatformOperators.GrantAsync(host.Services, user.UserId, [permission], Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        return user.UserId;
    }

    private static async Task<HelpdeskTicketTarget> SeedAsync(WebApplicationFactory<Program> host)
    {
        using var owner = Client(host);
        var user = await AccountJourney.RegisterAsync(host, owner, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, owner, user, "Intervención");
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
        var member = await services.GetRequiredService<IMemberReader>().FindByUserIdAsync(user.UserId, Ct);
        var row = HelpdeskRequest.Create(user.UserId, member!.PeriodId!.Value, HelpdeskRequestOrigin.Web,
            HelpdeskRequestType.Problem, "Pedido", "Solo para la prueba", HelpdeskVisibility.Private, Start).Value;
        row.StopDelivery();
        var unit = services.GetRequiredService<IUnitOfWork>();
        Assert.True((await unit.ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<IHelpdeskRequestRepository>().Add(row, HelpdeskParticipant.ForAuthor(row));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        Assert.True((await unit.ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<IHelpdeskInboxRepository>().Add(HelpdeskTicket.From(row));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        return new(tenant, row.Id);
    }

    private static async Task<HelpdeskRequest> ReadAsync(WebApplicationFactory<Program> host, HelpdeskTicketTarget target)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(target.OrganizationId, TenantKind.Business);
        var row = await services.GetRequiredService<IHelpdeskInboxRepository>().ReadRequestAsync(target.RequestId, Ct);
        Assert.NotNull(row);
        return row;
    }

    private static async Task<List<SecurityEvent>> DecisionsAsync(WebApplicationFactory<Program> host, Guid actor)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().SecurityEvents.AsNoTracking()
            .Where(row => row.ActorId == actor && row.Reason == Reason).ToListAsync(Ct);
    }

    private sealed class Search : IHelpdeskInterventionClient
    {
        public HelpdeskTicketTarget? Target { get; private set; }
        public IReadOnlyList<HelpdeskInterventionMatch>? Results { get; set; }
        public Func<Task>? DuringLookup { get; set; }

        public async Task<IReadOnlyList<HelpdeskInterventionMatch>?> FindMatchesAsync(HelpdeskTicketTarget target, CancellationToken ct)
        {
            Target = target;
            if (DuringLookup is not null) await DuringLookup();
            return Results;
        }
    }
}
