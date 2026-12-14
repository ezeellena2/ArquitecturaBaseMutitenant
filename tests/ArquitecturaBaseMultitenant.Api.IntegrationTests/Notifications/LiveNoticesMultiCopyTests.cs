using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Seed;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using StackExchange.Redis;
using Testcontainers.Redis;
using Role = ArquitecturaBaseMultitenant.Domain.Authorization.Role;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Notifications;

public sealed class LiveNoticesMultiCopyTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Committed_notice_crosses_copies_with_only_opaque_redis_data_and_rollback_never_publishes()
    {
        await using var replica = factory.WithWebHostBuilder(_ => { });
        using var receiver = Browser(replica);
        var viewer = await AccountJourney.RegisterAsync(replica, receiver, Ct);
        using var response = await OpenAsync(receiver);
        using var reader = await ReaderAsync(response);
        var address = LiveNoticeAddress.User(viewer.UserId);
        using var redis = await ConnectionMultiplexer.ConnectAsync(await SharedRedis.ConnectionStringAsync());
        var channelName = factory.Services.GetRequiredService<RedisLiveNoticeHub>().ChannelName(address);
        var channel = await redis.GetSubscriber().SubscribeAsync(RedisChannel.Literal(channelName));
        var published = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        channel.OnMessage(item => { published.TrySetResult(item.Message.ToString()); });
        try
        {
            await PublishAsync(address, new LiveNotice(LiveNoticeKind.Account, Guid.CreateVersion7()), commit: false);
            var committedId = Guid.CreateVersion7();
            await PublishAsync(address, new LiveNotice(LiveNoticeKind.Account, committedId), commit: true);

            Assert.Equal("event: notice", await LineAsync(reader));
            using var wire = await DataAsync(reader);
            Assert.Equal("notifications", wire.RootElement.GetProperty("topic").GetString());
            Assert.Equal(committedId, wire.RootElement.GetProperty("id").GetGuid());

            using var payload = JsonDocument.Parse(await published.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct));
            Assert.Equal(committedId, payload.RootElement.GetProperty("id").GetGuid());
            Assert.Equal(["id", "topic"], payload.RootElement.EnumerateObject().Select(property => property.Name).Order().ToArray());
            Assert.DoesNotContain(viewer.Email.Value, payload.RootElement.GetRawText(), StringComparison.Ordinal);
        }
        finally
        {
            await channel.UnsubscribeAsync();
        }
    }

    [Fact]
    public async Task Company_permission_is_checked_on_the_exact_company_and_a_revoked_member_is_disconnected()
    {
        using var setup = Browser(factory);
        var (owner, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, factory, setup, Ct);
        var allowedCompany = Guid.CreateVersion7();
        await using var replica = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<IPermissionService>(new CompanyPermissions(allowedCompany)))));
        using var receiver = Browser(replica);
        receiver.DefaultRequestHeaders.Authorization = setup.DefaultRequestHeaders.Authorization;
        using var response = await OpenAsync(receiver);
        using var reader = await ReaderAsync(response);

        var address = LiveNoticeAddress.Tenant(tenantId);
        await PublishAsync(address, new LiveNotice(LiveNoticeKind.WhatsAppCustomers, Guid.CreateVersion7(), Guid.CreateVersion7()), commit: true);
        var visibleId = Guid.CreateVersion7();
        await PublishAsync(address, new LiveNotice(LiveNoticeKind.WhatsAppCustomers, visibleId, allowedCompany), commit: true);
        Assert.Equal("event: notice", await LineAsync(reader));
        using (var wire = await DataAsync(reader))
        {
            Assert.Equal(visibleId, wire.RootElement.GetProperty("id").GetGuid());
            Assert.Equal(allowedCompany, wire.RootElement.GetProperty("companyId").GetGuid());
        }

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
            var services = scope.ServiceProvider;
            var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var member = await services.GetRequiredService<ApplicationDbContext>().Set<Member>().SingleAsync(row => row.UserId == owner.UserId, ct);
                return member.Deactivate();
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(result.IsSuccess, result.Error.Code);
        }

        await PublishAsync(address, new LiveNotice(LiveNoticeKind.WhatsAppCustomers, Guid.CreateVersion7(), allowedCompany), commit: true);
        Assert.Null(await LineAsync(reader));
    }

    [Fact]
    public async Task Revoking_a_real_role_on_another_copy_invalidates_the_stream_permissions()
    {
        using var setup = Browser(factory);
        var (owner, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, factory, setup, Ct);
        var companyId = await OrganizationJourney.CreateCompanyAsync(setup, "Empresa con atención", Ct);
        Guid memberId = default;
        var retainedRole = Role.Create("Atención interna", null, RoleScope.Organization, null,
            [Permissions.WhatsApp.Internal]).Value;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
            var db = services.GetRequiredService<ApplicationDbContext>();
            var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                memberId = await db.Set<Member>().Where(member => member.UserId == owner.UserId).Select(member => member.Id).SingleAsync(ct);
                db.Add(retainedRole);
                db.Add(RoleAssignment.Assign(memberId, retainedRole.Id, RoleScope.Organization, null, null).Value);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(result.IsSuccess, result.Error.Code);
        }

        await using var replica = factory.WithWebHostBuilder(_ => { });
        using var receiver = Browser(replica);
        receiver.DefaultRequestHeaders.Authorization = setup.DefaultRequestHeaders.Authorization;
        using var response = await OpenAsync(receiver);
        using var reader = await ReaderAsync(response);
        var address = LiveNoticeAddress.Tenant(tenantId);
        var initialId = Guid.CreateVersion7();
        await PublishAsync(address, new LiveNotice(LiveNoticeKind.WhatsAppCustomers, initialId, companyId), commit: true);
        Assert.Equal("event: notice", await LineAsync(reader));
        using (var warm = await DataAsync(reader))
            Assert.Equal(initialId, warm.RootElement.GetProperty("id").GetGuid());

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
            var db = services.GetRequiredService<ApplicationDbContext>();
            var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var revoked = await db.Set<RoleAssignment>().Where(assignment => assignment.MemberId == memberId
                    && assignment.RoleId != retainedRole.Id).ToArrayAsync(ct);
                Assert.NotEmpty(revoked);
                db.RemoveRange(revoked);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(result.IsSuccess, result.Error.Code);
        }

        await PublishAsync(address, new LiveNotice(LiveNoticeKind.WhatsAppCustomers, Guid.CreateVersion7(), companyId), commit: true);
        var retainedId = Guid.CreateVersion7();
        await PublishAsync(address, new LiveNotice(LiveNoticeKind.WhatsAppInternal, retainedId, companyId), commit: true);
        Assert.Equal("event: notice", await LineAsync(reader));
        using var allowed = await DataAsync(reader);
        Assert.Equal(retainedId, allowed.RootElement.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Disconnected_redis_emits_resync_at_thirty_seconds()
    {
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        await using var replica = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:cache", "127.0.0.1:1");
            builder.UseSetting("Cache:ConnectTimeoutMilliseconds", "100");
            builder.UseSetting("Cache:OperationTimeoutMilliseconds", "50");
            builder.ConfigureTestServices(services => services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock)));
        });
        using var receiver = Browser(replica);
        await AccountJourney.RegisterAsync(replica, receiver, Ct);
        using var response = await OpenAsync(receiver);
        using var reader = await ReaderAsync(response);

        clock.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal("event: resync", await LineAsync(reader));
        using var resync = await DataAsync(reader);
        Assert.Empty(resync.RootElement.EnumerateObject());
    }

    [Fact]
    public async Task An_open_stream_resyncs_while_redis_is_stopped_and_receives_notices_again_after_reconnection()
    {
        // Docker reasigna los puertos aleatorios al reiniciar. El stream debe volver al mismo endpoint.
        using var reservation = new TcpListener(IPAddress.Loopback, 0);
        reservation.Start();
        var hostPort = ((IPEndPoint)reservation.LocalEndpoint).Port;
        reservation.Stop();
        await using var redis = new RedisBuilder("redis:8.6").WithPortBinding(hostPort, 6379).Build();
        await redis.StartAsync(Ct);
        await factory.Services.SeedDatabaseAsync(Ct);
        var endpoint = redis.GetConnectionString();
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        await using var writer = factory.WithWebHostBuilder(builder => builder.UseSetting("ConnectionStrings:cache", endpoint));
        await using var replica = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:cache", endpoint);
            builder.ConfigureTestServices(services => services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock)));
        });
        using var receiver = Browser(replica);
        var viewer = await AccountJourney.RegisterAsync(replica, receiver, Ct);
        var address = LiveNoticeAddress.User(viewer.UserId);
        using var response = await OpenAsync(receiver);
        using var reader = await ReaderAsync(response);
        await AssertNoticeAsync(reader, writer.Services, address);

        var connection = await replica.Services.GetRequiredService<RedisConnection>().GetAsync();
        var disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.ConnectionFailed += (_, eventArgs) =>
        {
            if (eventArgs.ConnectionType == ConnectionType.Subscription) disconnected.TrySetResult();
        };
        connection.ConnectionRestored += (_, eventArgs) =>
        {
            if (eventArgs.ConnectionType == ConnectionType.Subscription) reconnected.TrySetResult();
        };

        await redis.StopAsync(Ct);
        await disconnected.Task.WaitAsync(TimeSpan.FromSeconds(15), Ct);
        clock.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal("event: resync", await LineAsync(reader));
        using (var resync = await DataAsync(reader))
            Assert.Empty(resync.RootElement.EnumerateObject());

        await redis.StartAsync(Ct);
        Assert.Equal(endpoint, redis.GetConnectionString());
        await reconnected.Task.WaitAsync(TimeSpan.FromSeconds(15), Ct);
        clock.Advance(TimeSpan.FromSeconds(30));
        Assert.Null(await LineAsync(reader));

        // La copia que publica lo hace después del commit y sin reintento: si su conexión todavía no volvió, el aviso se pierde.
        var writerConnection = await writer.Services.GetRequiredService<RedisConnection>().GetAsync();
        var writerBack = Stopwatch.StartNew();
        while (!writerConnection.IsConnected && writerBack.Elapsed < TimeSpan.FromSeconds(15))
        {
            await Task.Delay(50, Ct);
        }

        Assert.True(writerConnection.IsConnected, "La copia que publica no recuperó Redis.");

        using var recovered = await OpenAsync(receiver);
        using var recoveredReader = await ReaderAsync(recovered);
        await AssertNoticeAsync(recoveredReader, writer.Services, address);
    }

    [Fact]
    public async Task Platform_stream_accepts_the_operator_cookie_and_rejects_a_bearer_without_that_cookie()
    {
        using var browser = Browser(factory);
        var account = await AccountJourney.RegisterAsync(factory, browser, Ct);
        await PlatformOperators.GrantAsync(factory.Services, account.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(browser, "platform", Ct);

        using var bearerOnly = Browser(factory);
        bearerOnly.DefaultRequestHeaders.Authorization = browser.DefaultRequestHeaders.Authorization;
        using var forbidden = await bearerOnly.GetAsync("/api/platform/live-notices", HttpCompletionOption.ResponseHeadersRead, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, forbidden.StatusCode);
        browser.DefaultRequestHeaders.Authorization = null;
        using var allowed = await OpenAsync(browser, "/api/platform/live-notices");
        using var reader = await ReaderAsync(allowed);
    }

    private static HttpClient Browser(WebApplicationFactory<Program> host) =>
        host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    internal static async Task<HttpResponseMessage> OpenAsync(HttpClient browser, string path = "/api/live-notices")
    {
        var response = await browser.GetAsync(path, HttpCompletionOption.ResponseHeadersRead, Ct)
            .WaitAsync(TimeSpan.FromSeconds(15), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return response;
    }

    internal static async Task<StreamReader> ReaderAsync(HttpResponseMessage response)
    {
        var reader = new StreamReader(await response.Content.ReadAsStreamAsync(Ct));
        Assert.Equal(": connected", await LineAsync(reader));
        Assert.Equal(string.Empty, await LineAsync(reader));
        return reader;
    }

    internal static Task<string?> LineAsync(StreamReader reader) =>
        reader.ReadLineAsync(Ct).AsTask().WaitAsync(TimeSpan.FromSeconds(10), Ct);

    internal static async Task<JsonDocument> DataAsync(StreamReader reader)
    {
        var line = await LineAsync(reader);
        Assert.StartsWith("data: ", line, StringComparison.Ordinal);
        Assert.Equal(string.Empty, await LineAsync(reader));
        return JsonDocument.Parse(line![6..]);
    }

    private async Task AssertNoticeAsync(StreamReader reader, IServiceProvider writer, LiveNoticeAddress address)
    {
        var id = Guid.CreateVersion7();
        await PublishAsync(address, new LiveNotice(LiveNoticeKind.Account, id), commit: true, writer);
        Assert.Equal("event: notice", await LineAsync(reader));
        using var data = await DataAsync(reader);
        Assert.Equal("notifications", data.RootElement.GetProperty("topic").GetString());
        Assert.Equal(id, data.RootElement.GetProperty("id").GetGuid());
    }

    private async Task PublishAsync(LiveNoticeAddress address, LiveNotice notice, bool commit, IServiceProvider? writer = null)
    {
        await using var scope = (writer ?? factory.Services).CreateAsyncScope();
        var services = scope.ServiceProvider;
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ILiveNoticeOutbox>().Add(address, notice);
            return Task.FromResult(commit ? Result.Success() : Result.Failure(Error.Conflict("Test.Notice.Rollback", "Rollback.")));
        }, CommitPolicy.OnSuccess, Ct);
        Assert.Equal(commit, result.IsSuccess);
    }

    private sealed class CompanyPermissions(Guid allowedCompany) : IPermissionService
    {
        public Task<IReadOnlyList<string>> GetAssignedOrganizationPermissionsAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<IReadOnlyList<string>> GetOrganizationPermissionsAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<IReadOnlyList<string>> GetCompanyPermissionsAsync(Guid userId, Guid companyId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<IReadOnlyDictionary<Guid, IReadOnlyList<string>>> GetPermissionsByCompanyAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<BusinessPermissions> GetBusinessPermissionsAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> HasPermissionAsync(Guid userId, string permission, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task<bool> HasCompanyPermissionAsync(Guid userId, Guid companyId, string permission, CancellationToken cancellationToken) =>
            Task.FromResult(companyId == allowedCompany && permission == Permissions.WhatsApp.Customers);
        public Task<bool> HasCompanyPermissionAsync(BusinessPermissions granted, Guid companyId, string permission, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> HasCompanyRequirementAsync(Guid userId, Guid companyId, string permission, string? organizationPermission, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
