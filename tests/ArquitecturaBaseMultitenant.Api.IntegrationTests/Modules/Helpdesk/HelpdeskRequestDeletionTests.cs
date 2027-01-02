using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>B14. Borrar un pedido cerrado vuelve a comprobar visibilidad, permiso, versión y entregas locales.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskRequestDeletionTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public enum Scenario
    {
        Author, Delegate, Reader, Private, PrivateOpenStale, LostRead, LostDelete,
        Open, Stale, Reopened, Pending, Uncertain,
    }

    [Theory]
    [InlineData(Scenario.Author, HttpStatusCode.NoContent)]
    [InlineData(Scenario.Delegate, HttpStatusCode.NoContent)]
    [InlineData(Scenario.Reader, HttpStatusCode.Forbidden)]
    [InlineData(Scenario.Private, HttpStatusCode.NotFound)]
    [InlineData(Scenario.PrivateOpenStale, HttpStatusCode.NotFound)]
    [InlineData(Scenario.LostRead, HttpStatusCode.NotFound)]
    [InlineData(Scenario.LostDelete, HttpStatusCode.Forbidden)]
    [InlineData(Scenario.Open, HttpStatusCode.Conflict)]
    [InlineData(Scenario.Stale, HttpStatusCode.Conflict)]
    [InlineData(Scenario.Reopened, HttpStatusCode.Conflict)]
    [InlineData(Scenario.Pending, HttpStatusCode.Conflict)]
    [InlineData(Scenario.Uncertain, HttpStatusCode.Conflict)]
    public async Task Delete_checks_current_rights_and_only_removes_a_closed_settled_thread(Scenario scenario, HttpStatusCode expected)
    {
        var jira = new HelpdeskDeliveryTests.LocalClient();
        using var installed = HelpdeskTestHost.Installed(factory);
        using var connected = jira.Attach(installed);
        using var host = connected.WithWebHostBuilder(builder => SignalQueue.Install(builder, TimeSpan.Zero, typeof(DeleteStoredFiles)));
        using var owner = Client(host);
        var admin = await AccountJourney.RegisterAsync(host, owner, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, owner, admin, "Borrado");
        using var registration = Client(host);
        var account = await AccountJourney.RegisterAsync(host, registration, Ct);
        using var actor = Client(host);
        var delegated = scenario is Scenario.Delegate or Scenario.LostRead or Scenario.LostDelete;
        var hidden = scenario is Scenario.Private or Scenario.PrivateOpenStale;
        Guid[] roles = scenario switch
        {
            Scenario.Reader => [await ReaderRoleAsync(owner)],
            _ when delegated => [await RoleAsync(owner, "Gestión", Permissions.Helpdesk.ReadAll, Permissions.Helpdesk.Delete)],
            _ => [],
        };
        var (_, memberId) = await MembershipInvitation.InviteAsync(factory, owner, tenant, account.Email.Value, roles, Ct);
        await MembershipInvitation.AcceptByLoginAsync(factory, actor, account.Email.Value, Ct);
        await AccountJourney.AuthorizeAsync(actor, "business", Ct, tenant);

        var author = hidden || delegated || scenario == Scenario.Reader ? admin.UserId : account.UserId;
        var (id, fileId) = await SeedAsync(host.Services, tenant, author, scenario);
        var path = $"/api/organization/helpdesk/requests/{id}";
        var detail = await (hidden ? owner : actor).GetFromJsonAsync<JsonElement>(path, Ct);
        var version = detail.GetProperty("version").GetUInt32();
        Assert.NotEqual(0u, version);
        if (scenario is Scenario.Stale or Scenario.PrivateOpenStale)
            version = version == 1 ? 2u : version - 1;
        if (scenario == Scenario.Reopened)
            await ReopenAsync(host.Services, tenant, id);
        if (scenario is Scenario.LostDelete or Scenario.LostRead)
        {
            Guid[] remaining = scenario == Scenario.LostDelete ? [await ReaderRoleAsync(owner)] : [];
            await ReplaceRolesAsync(owner, memberId, remaining);
        }

        await AssertStorageAsync(host.Services, tenant, id, fileId, scenario, present: true);
        using var result = await actor.DeleteAsync($"{path}?version={version}", Ct);
        Assert.Equal(expected, result.StatusCode);
        if (expected == HttpStatusCode.NotFound)
        {
            using var missing = await actor.DeleteAsync($"/api/organization/helpdesk/requests/{Guid.NewGuid()}?version={version}", Ct);
            Assert.Equal(missing.StatusCode, result.StatusCode);
            var absent = await missing.Content.ReadFromJsonAsync<JsonElement>(Ct);
            var denied = await result.Content.ReadFromJsonAsync<JsonElement>(Ct);
            Assert.Equal(absent.GetProperty("code").GetString(), denied.GetProperty("code").GetString());
            var body = await result.Content.ReadAsStringAsync(Ct);
            Assert.DoesNotContain("Pedido reservado", body);
            Assert.DoesNotContain("Detalle privado", body);
            Assert.DoesNotContain(fileId.ToString(), body, StringComparison.OrdinalIgnoreCase);
        }
        var removed = expected == HttpStatusCode.NoContent;
        await AssertStorageAsync(host.Services, tenant, id, fileId, scenario, present: !removed);
        await AssertAuditAsync(host.Services, tenant, id, removed && scenario == Scenario.Delegate ? account.UserId : null);
        if (removed)
            await HelpdeskFileDeletion.DeliverAsync(host, tenant, fileId, Ct);
        else
            Assert.Empty(SignalQueue.Of(host).Pending);
        using var after = await actor.GetAsync(path, Ct);
        Assert.Equal(removed || expected == HttpStatusCode.NotFound ? HttpStatusCode.NotFound : HttpStatusCode.OK, after.StatusCode);
        Assert.Empty(jira.Calls);
        Assert.Equal(0, jira.Posts);
    }

    /// <summary>Borrar lo de otra persona deja quién, cuándo y cuál. Nunca qué decía ni que era privado.</summary>
    private static async Task AssertAuditAsync(IServiceProvider provider, Guid tenant, Guid id, Guid? actor)
    {
        await using var scope = OpenScope(provider, tenant);
        var entries = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<AuditEntry>().AsNoTracking()
            .Where(entry => entry.TenantId == tenant && entry.EntityType == nameof(HelpdeskRequest)).ToListAsync(Ct);
        if (actor is null)
        {
            Assert.Empty(entries);
            return;
        }
        var entry = Assert.Single(entries);
        Assert.Equal((AuditAction.Deleted, AuditActorKind.User, actor, id), (entry.Action, entry.ActorKind, entry.ActorId, entry.EntityId));
        Assert.Equal("{}", entry.Changes);
    }

    private static HttpClient Client(WebApplicationFactory<Program> host) =>
        host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private static Task<Guid> ReaderRoleAsync(HttpClient owner) =>
        RoleAsync(owner, "Solo lectura", Permissions.Helpdesk.ReadAll);

    private static async Task<Guid> RoleAsync(HttpClient owner, string name, params string[] permissions)
    {
        using var created = await AccountJourney.PostAsync(owner, "/api/roles", new
        {
            name,
            description = (string?)null,
            scope = "Organization",
            companyId = (Guid?)null,
            permissions,
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return await created.Content.ReadFromJsonAsync<Guid>(Ct);
    }

    private static async Task ReplaceRolesAsync(HttpClient owner, Guid memberId, Guid[] roleIds)
    {
        var path = $"/api/users/{memberId}";
        var member = await owner.GetFromJsonAsync<JsonElement>(path, Ct);
        using var updated = await owner.PutAsJsonAsync(path,
            new { roleIds, companies = Array.Empty<object>(), version = member.GetProperty("version").GetUInt32() }, Ct);
        Assert.True(updated.IsSuccessStatusCode, await updated.Content.ReadAsStringAsync(Ct));
    }

    private static AsyncServiceScope OpenScope(IServiceProvider provider, Guid tenant)
    {
        var scope = provider.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
        return scope;
    }

    private static async Task<(Guid Id, Guid FileId)> SeedAsync(IServiceProvider provider, Guid tenant, Guid author, Scenario scenario)
    {
        await using var scope = OpenScope(provider, tenant);
        var services = scope.ServiceProvider;
        var member = await services.GetRequiredService<IMemberReader>().FindByUserIdAsync(author, Ct);
        var period = member!.PeriodId!.Value;
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddMinutes(-3);
        var request = HelpdeskRequest.Create(author, period, HelpdeskRequestOrigin.Web, HelpdeskRequestType.Problem,
            "Pedido reservado", "Detalle privado", HelpdeskVisibility.Private, now).Value;
        var key = request.Id.ToString("N")[^14..];
        Assert.True(request.LinkTicket(key, "SOP-" + key, now));
        var fact = request.RecordFact(HelpdeskFactKind.Reply, "comment:1", now);
        HelpdeskMessage? outgoing = null;
        if (scenario is Scenario.Pending or Scenario.Uncertain)
        {
            outgoing = HelpdeskMessage.Reply(request, author, period, "Por enviar", now).Value;
            if (scenario == Scenario.Uncertain) Assert.True(outgoing.BeginPost());
        }

        var changed = now.AddSeconds(1);
        Assert.True(scenario switch
        {
            Scenario.Delegate => request.ConfirmDeletion(changed),
            Scenario.Open or Scenario.PrivateOpenStale => request.ApplyStatus(HelpdeskRequestStatus.InProgress, changed),
            _ => request.ApplyStatus(HelpdeskRequestStatus.Resolved, changed),
        });
        var repository = services.GetRequiredService<IHelpdeskRequestRepository>();
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            repository.Add(request, HelpdeskParticipant.ForAuthor(request));
            var db = services.GetRequiredService<ApplicationDbContext>();
            db.Add(fact);
            db.Add(HelpdeskMessage.Publish(fact, "1", "Respuesta", now));
            if (outgoing is not null) db.Add(outgoing);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
        var fileId = await ContractExamplePhoto.StoreAsync(services, HelpdeskCapture.Use, "adjunto.png",
            id => repository.AddCapture(HelpdeskRequestFile.Create(request.Id, id, 0)), Ct);
        Assert.True((await services.GetRequiredService<IHelpdeskInboxService>().PublishAsync(request.Id, Ct)).IsSuccess);
        return (request.Id, fileId);
    }

    private static async Task ReopenAsync(IServiceProvider provider, Guid tenant, Guid id)
    {
        await using var scope = OpenScope(provider, tenant);
        var services = scope.ServiceProvider;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            var row = await services.GetRequiredService<IHelpdeskSyncRepository>().LockAsync(id, token);
            Assert.NotNull(row);
            Assert.True(row.ApplyStatus(HelpdeskRequestStatus.InProgress, services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
    }

    private static async Task AssertStorageAsync(IServiceProvider provider, Guid tenant, Guid id, Guid fileId, Scenario scenario, bool present)
    {
        await using var scope = OpenScope(provider, tenant);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(present, await db.Set<HelpdeskRequest>().AnyAsync(r => r.Id == id, Ct));
        Assert.Equal(present, await db.Set<HelpdeskTicket>().AnyAsync(r => r.Id == id, Ct));
        Assert.Equal(present, await db.Set<HelpdeskParticipant>().AnyAsync(r => r.RequestId == id, Ct));
        Assert.Equal(present, await db.Set<HelpdeskFact>().AnyAsync(r => r.RequestId == id, Ct));
        Assert.Equal(present, await db.Set<HelpdeskRequestFile>().AnyAsync(r => r.RequestId == id && r.FileId == fileId, Ct));
        var file = await db.Set<StoredFile>().AsNoTracking().SingleAsync(r => r.Id == fileId, Ct);
        Assert.Equal(tenant, file.TenantId);
        Assert.Equal(present, file.ReleasedAtUtc is null);
        var states = await db.Set<HelpdeskMessage>().Where(r => r.RequestId == id).Select(r => r.DeliveryState).ToListAsync(Ct);
        if (present)
        {
            Assert.True(states.Remove(HelpdeskDeliveryState.Delivered));
            if (scenario == Scenario.Pending) Assert.True(states.Remove(HelpdeskDeliveryState.Pending));
            if (scenario == Scenario.Uncertain) Assert.True(states.Remove(HelpdeskDeliveryState.Uncertain));
        }
        Assert.Empty(states);
    }
}
