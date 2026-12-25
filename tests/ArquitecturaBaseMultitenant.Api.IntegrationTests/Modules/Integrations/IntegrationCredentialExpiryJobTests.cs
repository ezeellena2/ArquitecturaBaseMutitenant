using System.Collections.Concurrent;
using System.Reflection;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations;

[Collection(ApiTestGroup.Name)]
public sealed class IntegrationCredentialExpiryJobTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Eligible_credentials_signal_once_and_only_a_manager_sees_the_notification()
    {
        var enabled = await SeedAsync(true);
        var disabled = await SeedAsync(false);
        var tenantAddress = LiveNoticeAddress.Tenant(enabled.TenantId);
        await using var subscription = factory.Services.GetRequiredService<ILiveNoticeFeed>().Subscribe([tenantAddress]);
        Assert.True(await subscription.EnsureConnectedAsync(Ct));

        var first = ActivatorUtilities.CreateInstance<IntegrationCredentialExpiryJob>(factory.Services);
        var second = ActivatorUtilities.CreateInstance<IntegrationCredentialExpiryJob>(factory.Services);
        await Task.WhenAll(first.RunAsync(Ct), second.RunAsync(Ct));
        var delivery = await subscription.Deliveries.ReadAsync(Ct).AsTask().WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.Equal(tenantAddress, delivery.Address);
        Assert.Equal(new LiveNotice(LiveNoticeKind.IntegrationCredentialExpiry, enabled.CredentialId), delivery.Notice);

        await first.RunAsync(Ct);
        using var end = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        end.CancelAfter(TimeSpan.FromMilliseconds(300));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await subscription.Deliveries.ReadAsync(end.Token);
        });

        var reader = await ReadSecretAsync(enabled.TenantId, enabled.CredentialId);
        Assert.Equal(reader.ExpiresAtUtc, reader.ExpiryNoticeForUtc);
        Assert.Null((await ReadSecretAsync(disabled.TenantId, disabled.CredentialId)).ExpiryNoticeForUtc);

        var manager = new NotificationContext(Guid.CreateVersion7(), Access.Business, [Permissions.Integrations.Manage]);
        var shown = Assert.Single(await NoticesAsync(enabled.TenantId, manager));
        Assert.Equal("integrationCredentialExpiring", shown.Kind);
        Assert.Equal($"/org/configuracion/integraciones/{enabled.CredentialId:D}", shown.Link);
        Assert.Equal("ERP interno", shown.Params["name"]);
        Assert.EndsWith("Z", shown.Params["expiresAtUtc"], StringComparison.Ordinal);
        var notManager = manager with { Permissions = [Permissions.Users.Read] };
        Assert.Empty(await NoticesAsync(enabled.TenantId, notManager));
        Assert.Empty(await NoticesAsync(disabled.TenantId, manager));
    }

    [Fact]
    public async Task An_organization_with_the_module_off_is_not_entered_and_is_notified_once_when_it_turns_on()
    {
        var batches = new ConcurrentQueue<Guid>();
        await using var host = Host(batches);
        var off = await SeedAsync(false);
        var expired = await SeedAsync(false);
        // Hay una fila por origen: una prueba vencida no prende el módulo.
        await GrantAsync(host.Services, expired.TenantId, TenantFeatureSource.Trial, days: -1);
        var other = await SeedAsync(true);
        Guid[] seeded = [off.TenantId, expired.TenantId, other.TenantId];
        var job = ActivatorUtilities.CreateInstance<IntegrationCredentialExpiryJob>(host.Services);

        await job.RunAsync(Ct);
        Assert.Equal([other.TenantId], batches.Where(seeded.Contains));

        batches.Clear();
        await GrantAsync(host.Services, expired.TenantId, TenantFeatureSource.Manual, days: null);
        await using var subscription = host.Services.GetRequiredService<ILiveNoticeFeed>()
            .Subscribe([LiveNoticeAddress.Tenant(expired.TenantId)]);
        Assert.True(await subscription.EnsureConnectedAsync(Ct));
        await job.RunAsync(Ct);
        await job.RunAsync(Ct);
        Assert.Equal([expired.TenantId], batches.Where(seeded.Contains));
        var delivery = await subscription.Deliveries.ReadAsync(Ct).AsTask().WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.Equal(new LiveNotice(LiveNoticeKind.IntegrationCredentialExpiry, expired.CredentialId), delivery.Notice);
        Assert.False(subscription.Deliveries.TryRead(out _));
        Assert.Null((await ReadSecretAsync(off.TenantId, off.CredentialId)).ExpiryNoticeForUtc);
    }

    [Fact]
    public async Task Another_batch_is_asked_for_only_after_a_full_one()
    {
        var batches = new ConcurrentQueue<Guid>();
        await using var host = Host(batches);
        var many = await SeedAsync(true, credentials: 101);
        var single = await SeedAsync(true);

        await ActivatorUtilities.CreateInstance<IntegrationCredentialExpiryJob>(host.Services).RunAsync(Ct);

        Assert.Equal(2, batches.Count(id => id == many.TenantId));
        Assert.Equal(1, batches.Count(id => id == single.TenantId));
        await using var scope = factory.Services.CreateAsyncScope();
        Assert.Equal(101, await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<IntegrationCredentialSecret>()
            .CountAsync(row => row.TenantId == many.TenantId && row.ExpiryNoticeForUtc == row.ExpiresAtUtc, Ct));
    }

    private WebApplicationFactory<Program> Host(ConcurrentQueue<Guid> batches) => factory.WithWebHostBuilder(builder =>
        builder.ConfigureTestServices(services => ExpiryBatches.Record(services, batches)));

    private static async Task GrantAsync(IServiceProvider root, Guid tenantId, TenantFeatureSource source, int? days)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ITenantFeatureRepository>().Add(TenantFeature.Create(tenantId, IntegrationsFeature.Key, true,
                source, days is { } value ? nowUtc.AddDays(value) : null).Value);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(
                AuditActorKind.System, Guid.Empty, tenantId, "Habilitación del test aislado", nowUtc));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
    }

    /// <summary>Anota en qué organización corre cada tanda del aviso, sin cambiar lo que hace.</summary>
    public class ExpiryBatches : DispatchProxy
    {
        private IIntegrationCredentialExpiryService _inner = null!;
        private Action _record = null!;

        internal static void Record(IServiceCollection services, ConcurrentQueue<Guid> batches)
        {
            var real = services.Last(descriptor => descriptor.ServiceType == typeof(IIntegrationCredentialExpiryService)).ImplementationType!;
            services.Replace(ServiceDescriptor.Scoped(provider =>
            {
                var proxy = Create<IIntegrationCredentialExpiryService, ExpiryBatches>();
                var recorder = (ExpiryBatches)(object)proxy;
                recorder._inner = (IIntegrationCredentialExpiryService)ActivatorUtilities.CreateInstance(provider, real);
                recorder._record = () => batches.Enqueue(provider.GetRequiredService<ITenantContext>().RequiredTenantId);
                return proxy;
            }));
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            _record();
            return targetMethod!.Invoke(_inner, args);
        }
    }

    private async Task<(Guid TenantId, Guid CredentialId)> SeedAsync(bool enabled, int credentials = 1)
    {
        using var client = factory.CreateClient();
        var organization = Tenant.CreateBusiness("Avisos de integración " + Guid.CreateVersion7().ToString("N")[..8],
            requiresApproval: false);
        Assert.True(organization.Activate().IsSuccess);

        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(organization.Id);
        var context = services.GetRequiredService<ApplicationDbContext>();
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var expiresAtUtc = nowUtc.AddDays(6);
        var credentialId = Guid.Empty;

        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            context.Tenants.Add(organization);
            for (var index = 0; index < credentials; index++)
            {
                var prefix = Guid.CreateVersion7().ToString("N")[^8..];
                var credential = IntegrationCredential.Create("ERP interno", null, prefix, "TEST", expiresAtUtc,
                    Guid.CreateVersion7(), IntegrationCredentialCreatorKind.User);
                context.Set<IntegrationCredential>().Add(credential);
                context.Set<IntegrationCredentialSecret>().Add(IntegrationCredentialSecret.Create(organization.Id,
                    credential.Id, prefix, new byte[IntegrationCredentialSecret.HashLength], expiresAtUtc));
                credentialId = credential.Id;
            }
            if (enabled)
            {
                services.GetRequiredService<ITenantFeatureRepository>().Add(
                    TenantFeature.Create(organization.Id, IntegrationsFeature.Key, true, TenantFeatureSource.Manual, null).Value);
                services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(
                    AuditActorKind.System, Guid.Empty, organization.Id, "Habilitación del test aislado", nowUtc));
            }
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);

        return (organization.Id, credentialId);
    }

    private async Task<IntegrationCredentialSecret> ReadSecretAsync(Guid tenantId, Guid credentialId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await context.Set<IntegrationCredentialSecret>().AsNoTracking()
            .SingleAsync(row => row.TenantId == tenantId && row.CredentialId == credentialId, Ct);
    }

    private async Task<IReadOnlyList<NotificationItem>> NoticesAsync(Guid tenantId, NotificationContext person)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
        return await services.GetServices<INotificationSource>().OfType<IntegrationCredentialExpiryNotificationSource>()
            .Single().ListAsync(person, Ct);
    }
}
