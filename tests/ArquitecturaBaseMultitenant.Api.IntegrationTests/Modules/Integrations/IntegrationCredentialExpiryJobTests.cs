using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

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

    private async Task<(Guid TenantId, Guid CredentialId)> SeedAsync(bool enabled)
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
        var prefix = Guid.CreateVersion7().ToString("N")[^8..];
        var credential = IntegrationCredential.Create("ERP interno", null, prefix, "TEST", expiresAtUtc,
            Guid.CreateVersion7(), IntegrationCredentialCreatorKind.User);

        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            context.Tenants.Add(organization);
            context.Set<IntegrationCredential>().Add(credential);
            context.Set<IntegrationCredentialSecret>().Add(IntegrationCredentialSecret.Create(organization.Id,
                credential.Id, prefix, new byte[IntegrationCredentialSecret.HashLength], expiresAtUtc));
            if (enabled)
            {
                services.GetRequiredService<ITenantFeatureRepository>().Add(
                    TenantFeature.Create(organization.Id, IntegrationsFeature.Key, true, TenantFeatureSource.Manual, null).Value);
                services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(
                    AuditActorKind.System, Guid.Empty, organization.Id, "Habilitación del test aislado", nowUtc));
            }
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);

        return (organization.Id, credential.Id);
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
