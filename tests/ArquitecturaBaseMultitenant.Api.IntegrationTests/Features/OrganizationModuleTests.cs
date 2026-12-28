using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Carga;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Features;

/// <summary>Dos accesos desde réplicas distintas comparten un pedido, su versión y la oferta que controla Plataforma.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class OrganizationModuleTests(ApiFactory factory)
{
    private const string Key = "module-journey";
    private const string Modules = "/api/organization/modules";
    private const string Offer = "/api/platform/modules/" + Key;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Two_hosts_race_replay_cancel_reopen_and_withdraw_without_another_row()
    {
        var signals = new RequestSignals();
        using var one = Host(4, signals: signals);
        using var two = Host(4, signals: signals);
        using var alice = Client(one);
        using var ana = Client(two);
        using var manager = Client(one);
        var first = await AccountJourney.RegisterAsync(one, alice, Ct);
        var second = await AccountJourney.RegisterAsync(two, ana, Ct);
        var op = await AccountJourney.RegisterAsync(one, manager, Ct);
        var tenant = await LoadOrganizationStager.StageAsync(one.Services, "Pedidos simultáneos",
            TenantSettings.Create("es-AR", "America/Argentina/Buenos_Aires", "ARS"), [first.UserId, second.UserId], Ct);
        await AccountJourney.AuthorizeAsync(alice, "business", Ct, tenant);
        await AccountJourney.AuthorizeAsync(ana, "business", Ct, tenant);
        await PlatformOperators.GrantAsync(one.Services, op.UserId, [PlatformPermissions.Modules.Manage], Ct);
        await AccountJourney.AuthorizeAsync(manager, "platform", Ct);

        using var hidden = await SendAsync(alice, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        using var offered = await manager.PutAsJsonAsync(Offer, new { offered = true, version = 0, reason = "Habilitar pedidos" }, Ct);
        var offerVersion = await SavedVersion.ReadAsync(offered, Ct);
        Assert.Equal(["request"], (await ReadAsync(alice)).Can);

        var keys = new[] { Guid.NewGuid(), Guid.NewGuid() };
        var replies = await Task.WhenAll(SendAsync(alice, keys[0]), SendAsync(ana, keys[1]));
        using var created = Assert.Single(replies, reply => reply.StatusCode == HttpStatusCode.Created);
        using var duplicate = Assert.Single(replies, reply => reply.StatusCode == HttpStatusCode.Conflict);
        await AssertCodeAsync(duplicate, ModuleRequestErrors.AlreadyPendingCode);
        var id = (await created.Content.ReadFromJsonAsync<ModuleRequestedResponse>(Ct))!.Id;
        Assert.Contains("key=" + Key, created.Headers.Location!.Query, StringComparison.Ordinal);
        var index = Array.IndexOf(replies, created);
        using var replay = await SendAsync(index == 0 ? alice : ana, keys[index]);
        Assert.Equal(id, (await replay.Content.ReadFromJsonAsync<ModuleRequestedResponse>(Ct))!.Id);
        Assert.Equal("true", Assert.Single(replay.Headers.GetValues("Idempotent-Replayed")));
        Assert.Equal(created.Headers.Location, replay.Headers.Location);

        await AssertBellPermissionsAsync(one, manager, op.UserId, id);
        var pending = await ReadAsync(ana);
        Assert.Equal(["cancelRequest"], pending.Can);
        var version = pending.Request!.Version;
        await AssertCredentialCannotCancelAsync(first.UserId, tenant, id, version);
        await AssertRevokedAsync(one, tenant, id, version);
        using var noVersion = await alice.DeleteAsync($"{Modules}/requests/{id}", Ct);
        Assert.Equal(HttpStatusCode.BadRequest, noVersion.StatusCode);
        using var canceled = await ana.DeleteAsync($"{Modules}/requests/{id}?version={version}", Ct);
        Assert.Equal(HttpStatusCode.NoContent, canceled.StatusCode);
        Assert.DoesNotContain(await BellAsync(manager), item => item.GetProperty("id").GetString() == $"moduleRequested:{id:N}");
        using var reopened = await SendAsync(alice, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Created, reopened.StatusCode);
        Assert.Equal(id, (await reopened.Content.ReadFromJsonAsync<ModuleRequestedResponse>(Ct))!.Id);
        Assert.Equal(new LiveNoticeDelivery(LiveNoticeAddress.Platform, new LiveNotice(LiveNoticeKind.PlatformModuleRequest, id)),
            Assert.Single(signals.Items));
        Assert.Contains(await BellAsync(manager), item => item.GetProperty("id").GetString() == $"moduleRequested:{id:N}");
        using var stale = await ana.DeleteAsync($"{Modules}/requests/{id}?version={version}", Ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        using var removed = await manager.PutAsJsonAsync(Offer, new { offered = false, version = offerVersion, reason = "Retirar oferta" }, Ct);
        removed.EnsureSuccessStatusCode();
        var withdrawn = await ReadAsync(ana);
        Assert.False(withdrawn.Offered);
        Assert.Equal(["cancelRequest"], withdrawn.Can);
        using var withdrawnCancellation = await alice.DeleteAsync($"{Modules}/requests/{id}?version={withdrawn.Request!.Version}", Ct);
        Assert.Equal(HttpStatusCode.NoContent, withdrawnCancellation.StatusCode);
        using var unavailable = await SendAsync(ana, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Conflict, unavailable.StatusCode);
        await AssertCodeAsync(unavailable, ModuleRequestErrors.NotAllowedCode);
        await using var scope = one.Services.CreateAsyncScope();
        var row = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().ModuleRequests.AsNoTracking()
            .SingleAsync(item => item.TenantId == tenant && item.FeatureKey == Key, Ct);
        Assert.Equal((id, ModuleRequestState.Canceled, first.UserId), (row.Id, row.State, row.RequestedByUserId));
    }

    private sealed record Credential(Guid? UserId, Guid? IntegrationCredentialId, Access? Access) : ICurrentUser;

    private async Task AssertCredentialCannotCancelAsync(Guid userId, Guid tenantId, Guid id, uint version)
    {
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<IFeatureCatalog>(new TestCatalog(4)));
            services.Replace(ServiceDescriptor.Singleton<ICurrentUser>(new Credential(userId, Guid.NewGuid(), Access.Business)));
        }));
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        var modules = services.GetRequiredService<IOrganizationModuleService>();
        var read = await modules.ListAsync(Key, Ct);
        Assert.Empty(Assert.Single(read.Value).Can);
        Assert.Equal(AccessErrors.Wrong, (await modules.RequestAsync(Key, Ct)).Error);
        Assert.Equal(AccessErrors.Wrong, (await modules.CancelAsync(id, version, Ct)).Error);
    }

    private static async Task AssertRevokedAsync(WebApplicationFactory<Program> host, Guid tenantId, Guid id, uint version)
    {
        using var client = Client(host);
        var account = await AccountJourney.RegisterAsync(host, client, Ct);
        var member = await OrganizationJourney.AddActiveMemberAsync(host, tenantId, account.UserId, Ct);
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var lease = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var manager = Role.Create("Pedir temporalmente", null, RoleScope.Organization, null, [Permissions.Modules.Manage]).Value;
        var grant = RoleAssignment.Assign(member, manager.Id, RoleScope.Organization, null, null).Value;
        await unitOfWork.ExecuteInTransactionAsync(_ =>
        {
            db.Roles.Add(manager);
            db.RoleAssignments.Add(grant);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        Assert.Equal(["cancelRequest"], (await ReadAsync(client)).Can);

        await unitOfWork.ExecuteInTransactionAsync(_ =>
        {
            db.RoleAssignments.Remove(grant);
            var viewer = Role.Create("Consultar módulos", null, RoleScope.Organization, null, [Permissions.Modules.Read]).Value;
            db.Roles.Add(viewer);
            db.RoleAssignments.Add(RoleAssignment.Assign(member, viewer.Id, RoleScope.Organization, null, null).Value);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        using var canceled = await client.DeleteAsync($"{Modules}/requests/{id}?version={version}", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, canceled.StatusCode);
        Assert.Empty((await ReadAsync(client)).Can);
        using var requested = await SendAsync(client, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Forbidden, requested.StatusCode);
    }

    [Fact]
    public async Task Four_or_forty_installed_modules_take_the_same_queries_for_the_active_organization()
    {
        using var owner = Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, owner, Ct);
        var tenant = await OrganizationJourney.StageAsync(factory, account, "Catálogo completo", Ct);
        var four = await QueriesAsync(tenant, 4);
        Assert.True(four > 0);
        Assert.Equal(four, await QueriesAsync(tenant, 40));
    }

    private async Task<int> QueriesAsync(Guid tenantId, int count)
    {
        var counter = new QueryCounter();
        using var host = Host(count, counter);
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var lease = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        counter.Target = services.GetRequiredService<ApplicationDbContext>();
        var reader = services.GetRequiredService<IOrganizationModuleStateReader>();
        var rows = await reader.ListAsync(Ct);
        Assert.Equal(count, rows.Count);
        return counter.Count;
    }

    private sealed class RequestSignals : ILiveNoticeOutbox
    {
        internal ConcurrentQueue<LiveNoticeDelivery> Items { get; } = new();

        public void Add(LiveNoticeAddress address, LiveNotice notice)
        {
            if (notice.Kind == LiveNoticeKind.PlatformModuleRequest) Items.Enqueue(new(address, notice));
        }
    }

    private static async Task<JsonElement[]> BellAsync(HttpClient client)
    {
        var response = await client.GetFromJsonAsync<JsonElement>("/api/notifications", Ct);
        return response.GetProperty("items").EnumerateArray().ToArray();
    }

    private static async Task AssertBellPermissionsAsync(WebApplicationFactory<Program> host, HttpClient manager, Guid operatorId, Guid id)
    {
        using var auditor = Client(host);
        var account = await AccountJourney.RegisterAsync(host, auditor, Ct);
        await PlatformOperators.GrantAsync(host.Services, account.UserId, [PlatformPermissions.Audit.Read], Ct);
        await AccountJourney.AuthorizeAsync(auditor, "platform", Ct);
        var notice = Assert.Single(await BellAsync(manager), item => item.GetProperty("id").GetString() == $"moduleRequested:{id:N}");
        Assert.Equal("Pedidos simultáneos", notice.GetProperty("params").GetProperty("organization").GetString());
        Assert.Equal("/plataforma/modulos/pedidos?status=Pending", notice.GetProperty("link").GetString());
        Assert.DoesNotContain(await BellAsync(auditor), item => item.GetProperty("kind").GetString() == "moduleRequested");

        await using var scope = host.Services.CreateAsyncScope();
        var live = scope.ServiceProvider.GetRequiredService<ILiveNoticeService>();
        var signal = new LiveNoticeDelivery(LiveNoticeAddress.Platform, new LiveNotice(LiveNoticeKind.PlatformModuleRequest, id));
        Assert.True(await live.CanReadAsync(operatorId, Access.Platform, null, signal, Ct));
        Assert.False(await live.CanReadAsync(account.UserId, Access.Platform, null, signal, Ct));
        Assert.False(await live.CanReadAsync(operatorId, Access.Business, null, signal, Ct));
    }

    private WebApplicationFactory<Program> Host(int count, QueryCounter? counter = null, RequestSignals? signals = null) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<IFeatureCatalog>(new TestCatalog(count)));
            if (signals is not null) services.Replace(ServiceDescriptor.Singleton<ILiveNoticeOutbox>(signals));
            if (counter is not null) services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(counter));
        }));

    private sealed class TestCatalog(int count) : IFeatureCatalog
    {
        public IReadOnlyList<FeatureDefinition> All { get; } = Enumerable.Range(0, count)
            .Select(index => new FeatureDefinition(index == 0 ? Key : $"journey-{index}", FeatureScope.Business, false)).ToArray();
    }

    private static HttpClient Client(WebApplicationFactory<Program> host) =>
        host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, Guid key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Modules}/{Key}/requests") { Content = JsonContent.Create(new { }) };
        request.Headers.Add("Idempotency-Key", key.ToString("D"));
        return await client.SendAsync(request, Ct);
    }

    private static async Task<OrganizationModuleResponse> ReadAsync(HttpClient client)
    {
        using var result = await client.GetFromJsonAsync<JsonDocument>(Modules + "?key=" + Key, Ct);
        var row = Assert.Single(result!.RootElement.EnumerateArray());
        Assert.False(row.TryGetProperty("reason", out _));
        return row.Deserialize<OrganizationModuleResponse>(Options)!;
    }

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    private static async Task AssertCodeAsync(HttpResponseMessage response, string expected)
    {
        using var error = await response.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        Assert.Equal(expected, error!.RootElement.GetProperty("code").GetString());
    }
}
