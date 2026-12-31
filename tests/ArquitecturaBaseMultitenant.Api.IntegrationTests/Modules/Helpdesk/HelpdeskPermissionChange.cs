using System.Net;
using System.Net.Http.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using ArquitecturaBaseMultitenant.Infrastructure.Identity;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Retiene una consulta ya autorizada mientras otra copia cambia el rol sin invalidar la entrada de Redis.</summary>
internal sealed class HelpdeskPermissionChange(ApiFactory factory)
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    internal sealed record Scenario(Guid Tenant, Guid User, Guid Member, Guid Period, Guid Role, Guid Request);

    internal sealed record Pending(Scenario Data, HttpClient Actor, IServiceProvider Services, AuthorGate Gate, Func<Task> WhileHeld)
    {
        internal Task<HttpResponseMessage> ReadAsync(string path) => ReadWhileHeldAsync(Actor, path, Gate, WhileHeld);
    }

    internal async Task RunAsync(string[] permissions, string? revoked,
        Func<HttpClient, IServiceProvider, Guid, Task<Guid>> seed,
        Func<Pending, Task> check, bool holdFinalMember = false)
    {
        var gate = new AuthorGate();
        using var installed = HelpdeskTestHost.Installed(factory);
        using var host = installed.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddScoped<IUserDisplayNameReader>(provider => new HeldNames(provider.GetRequiredService<UserDisplayNameReader>(), gate));
            if (holdFinalMember)
                services.AddScoped<IMemberReader>(provider => new HeldMember(ActivatorUtilities.CreateInstance<MemberReader>(provider), gate));
        }));
        using var actor = Client(host);
        var scenario = await PrepareAsync(host, actor, permissions, seed);
        var path = $"/api/organization/helpdesk/requests/{scenario.Request}";
        using var granted = await actor.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.OK, granted.StatusCode);
        var key = await PermissionKeyAsync(host.Services, scenario);
        var cache = host.Services.GetRequiredService<IDistributedCache>();
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        wait.CancelAfter(Timeout);
        while (await cache.GetAsync(key, wait.Token) is null)
            await Task.Delay(TimeSpan.FromMilliseconds(20), wait.Token);

        // La copia que revoca confirma en PostgreSQL aunque se pierda su invalidación en Redis (ADR 0052).
        using var writer = revoked is null ? null : installed.WithWebHostBuilder(builder =>
            builder.UseSetting("ConnectionStrings:cache", "127.0.0.1:1"));
        async Task WhileHeldAsync()
        {
            if (writer is not null && revoked is not null)
            {
                await RevokeAsync(writer.Services, scenario, revoked);
                Assert.NotEqual(key, await PermissionKeyAsync(host.Services, scenario));
            }
            Assert.NotNull(await cache.GetAsync(key, Ct));
        }

        if (holdFinalMember) gate.Actor = scenario.User;
        await check(new(scenario, actor, host.Services, gate, WhileHeldAsync));
        await using var scope = Open(host.Services, scenario.Tenant);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var member = await db.Members.AsNoTracking().SingleAsync(row => row.Id == scenario.Member, Ct);
        Assert.Equal(scenario.User, member.UserId);
        Assert.Equal(MemberStatus.Active, member.Status);
        Assert.Equal(scenario.Period, member.PeriodId);
    }

    private static async Task<HttpResponseMessage> ReadWhileHeldAsync(HttpClient actor,
        string path, AuthorGate gate, Func<Task> whileHeld)
    {
        gate.Armed = true;
        var reading = actor.GetAsync(path, Ct);
        try
        {
            await Task.WhenAny(gate.Reached.Task, reading).WaitAsync(Timeout, Ct);
            Assert.True(gate.Reached.Task.IsCompleted, "No se alcanzó la barrera posterior a la lectura del contenido privado.");
            await whileHeld();
        }
        finally
        {
            gate.Release.TrySetResult();
        }
        return await reading;
    }

    internal sealed class AuthorGate
    {
        public bool Armed { get; set; }
        public Guid? Actor { get; set; }
        public bool AuthorResolved { get; set; }
        public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class HeldNames(UserDisplayNameReader inner, AuthorGate gate) : IUserDisplayNameReader
    {
        public async Task<IReadOnlyDictionary<Guid, string>> FindAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
        {
            var result = await inner.FindAsync(userIds, cancellationToken);
            if (gate.Armed && userIds.Count > 0)
            {
                gate.AuthorResolved = true;
                if (gate.Actor is null && gate.Reached.TrySetResult())
                    await gate.Release.Task.WaitAsync(Timeout, cancellationToken);
            }
            return result;
        }

        public Task<IReadOnlyDictionary<Guid, string>> FindLabelsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
            inner.FindLabelsAsync(userIds, cancellationToken);
    }

    // Tras resolver el nombre, el detalle también consulta al autor. Solo se retiene al lector del pedido.
    private sealed class HeldMember(IMemberReader inner, AuthorGate gate) : IMemberReader
    {
        public async Task<MemberRow?> FindByUserIdAsync(Guid userId, CancellationToken cancellationToken)
        {
            var member = await inner.FindByUserIdAsync(userId, cancellationToken);
            if (gate.AuthorResolved && userId == gate.Actor && gate.Reached.TrySetResult())
                await gate.Release.Task.WaitAsync(Timeout, cancellationToken);
            return member;
        }

        public Task<Guid?> FindUserIdAsync(Guid memberId, CancellationToken cancellationToken) => inner.FindUserIdAsync(memberId, cancellationToken);
        public Task<IReadOnlyList<MemberRow>> ListCurrentTenantAsync(CancellationToken cancellationToken) => inner.ListCurrentTenantAsync(cancellationToken);
        public Task<IReadOnlyList<MemberPeriodRow>> ListByPeriodIdsAsync(IReadOnlyCollection<Guid> periodIds, CancellationToken cancellationToken) =>
            inner.ListByPeriodIdsAsync(periodIds, cancellationToken);
        public Task<IReadOnlyDictionary<Guid, Guid>> ListUserIdsByMemberIdAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken cancellationToken) =>
            inner.ListUserIdsByMemberIdAsync(memberIds, cancellationToken);
        public Task<IReadOnlyList<MemberSubjectStateRow>> ListSubjectStatesAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken cancellationToken) =>
            inner.ListSubjectStatesAsync(memberIds, cancellationToken);
    }

    private async Task<Scenario> PrepareAsync(WebApplicationFactory<Program> host, HttpClient actor,
        string[] permissions, Func<HttpClient, IServiceProvider, Guid, Task<Guid>> seed)
    {
        using var owner = Client(host);
        var author = await AccountJourney.RegisterAsync(host, owner, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, owner, author, "Cambio de permiso");
        using var registration = Client(host);
        var account = await AccountJourney.RegisterAsync(host, registration, Ct);
        using var created = await AccountJourney.PostAsync(owner, "/api/roles", new
        {
            name = "Atención",
            description = (string?)null,
            scope = "Organization",
            companyId = (Guid?)null,
            permissions,
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var role = await created.Content.ReadFromJsonAsync<Guid>(Ct);
        var (_, memberId) = await MembershipInvitation.InviteAsync(factory, owner, tenant, account.Email.Value, [role], Ct);
        await MembershipInvitation.AcceptByLoginAsync(factory, actor, account.Email.Value, Ct);
        await AccountJourney.AuthorizeAsync(actor, "business", Ct, tenant);
        await using var scope = Open(host.Services, tenant);
        var services = scope.ServiceProvider;
        var member = await services.GetRequiredService<IMemberReader>().FindByUserIdAsync(account.UserId, Ct);
        var request = await seed(owner, services, author.UserId);
        return new(tenant, account.UserId, memberId, member!.PeriodId!.Value, role, request);
    }

    private static async Task RevokeAsync(IServiceProvider writer, Scenario scenario, string permission)
    {
        await using var scope = Open(writer, scenario.Tenant);
        var services = scope.ServiceProvider;
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var role = await db.Roles.SingleAsync(row => row.Id == scenario.Role, ct);
            Assert.Contains(permission, role.Permissions);
            return role.Update(role.Name, role.Description, role.Scope, null,
                [.. role.Permissions.Where(item => item != permission)]);
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess);
    }

    private static async Task<string> PermissionKeyAsync(IServiceProvider root, Scenario scenario)
    {
        await using var scope = Open(root, scenario.Tenant);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var tenant = scenario.Tenant;
        string[] tags = [CacheTags.Database, CacheTags.Organization(tenant), CacheTags.Account(scenario.User),
            CacheTags.Members(tenant), CacheTags.Roles(tenant), CacheTags.Assignments(tenant)];
        var versions = await db.CacheTagVersions.AsNoTracking().Where(row => tags.Contains(row.Tag))
            .ToDictionaryAsync(row => row.Tag, row => row.Generation, Ct);
        var key = CacheKeys.Tenant(tenant, $"permissions:{scenario.User:N}:organization");
        return SharedCache.Key(key, CacheKeyFormat.Generations([.. tags.Select(tag => versions.GetValueOrDefault(tag))]));
    }

    private static HttpClient Client(WebApplicationFactory<Program> host) =>
        host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    internal static AsyncServiceScope Open(IServiceProvider root, Guid tenant)
    {
        var scope = root.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
        return scope;
    }
}
