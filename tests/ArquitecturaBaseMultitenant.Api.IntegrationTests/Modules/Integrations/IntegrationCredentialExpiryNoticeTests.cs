using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations;

/// <summary>
/// El aviso de que una credencial entró en su última semana (trabajo 10): sale a su hora, una sola vez, y no depende de la limpieza diaria
/// de comentarios.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class IntegrationCredentialExpiryNoticeTests(ApiFactory factory)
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

        // Dos copias toman el mismo aviso a la vez, y después llega repetido.
        await Task.WhenAll(ConsumeAsync(enabled.TenantId), ConsumeAsync(enabled.TenantId), ConsumeAsync(disabled.TenantId));
        var delivery = await subscription.Deliveries.ReadAsync(Ct).AsTask().WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.Equal(tenantAddress, delivery.Address);
        Assert.Equal(new LiveNotice(LiveNoticeKind.IntegrationCredentialExpiry, enabled.CredentialId), delivery.Notice);

        await ConsumeAsync(enabled.TenantId);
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

    /// <summary>Con el módulo apagado, o con su prueba vencida, no se avisa ni se marca nada: se avisa cuando se prende.</summary>
    [Fact]
    public async Task With_the_module_off_nothing_is_marked_and_turning_it_on_leaves_the_notice_again()
    {
        var off = await SeedAsync(false);
        // Hay una fila por origen: una prueba vencida no prende el módulo.
        await GrantAsync(factory.Services, off.TenantId, TenantFeatureSource.Trial, days: -1);
        await ConsumeAsync(off.TenantId);
        Assert.Null((await ReadSecretAsync(off.TenantId, off.CredentialId)).ExpiryNoticeForUtc);
        Assert.Empty(await NoticesOfAsync(off.TenantId));

        await GrantAsync(factory.Services, off.TenantId, TenantFeatureSource.Manual, days: null);
        await InOrganizationAsync(off.TenantId, services => services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            foreach (var observer in services.GetServices<IModuleActivationObserver>().OfType<IntegrationsModuleActivationObserver>())
            {
                await observer.OnModuleActivatedAsync(off.TenantId, "whatsapp", ct);
                await observer.OnModuleActivatedAsync(off.TenantId, IntegrationsFeature.Key, ct);
            }

            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct));
        Assert.Single(await NoticesOfAsync(off.TenantId));
        await ConsumeAsync(off.TenantId);
        var secret = await ReadSecretAsync(off.TenantId, off.CredentialId);
        Assert.Equal(secret.ExpiresAtUtc, secret.ExpiryNoticeForUtc);
    }

    /// <summary>Cada aviso anuncia hasta cien y, si quedan más, deja el siguiente para la cola.</summary>
    [Fact]
    public async Task One_notice_ends_up_announcing_every_credential_in_its_last_week()
    {
        var many = await SeedAsync(true, credentials: 101);

        await ConsumeAsync(many.TenantId);

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        limit.CancelAfter(TimeSpan.FromSeconds(60));
        while (await AnnouncedAsync() < 101) await Task.Delay(100, limit.Token);

        async Task<int> AnnouncedAsync()
        {
            await using var scope = factory.Services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<IntegrationCredentialSecret>()
                .CountAsync(row => row.TenantId == many.TenantId && row.ExpiryNoticeForUtc == row.ExpiresAtUtc, limit.Token);
        }
    }

    /// <summary>
    /// El aviso llega justo cuando alguien la está rotando. Espera a que termine: rotada, tiene otro vencimiento y su propio aviso. Si no se
    /// confirma, avisa igual: salteada, nadie volvería a mirarla.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_notice_that_crosses_a_rotation_waits_for_it(bool confirmed)
    {
        var seeded = await SeedAsync(true);
        await using var admin = NpgsqlDataSource.Create(factory.AdminConnectionString);
        await using var connection = await admin.OpenConnectionAsync(Ct);
        await using var rotation = await connection.BeginTransactionAsync(Ct);
        await using (var rotate = new NpgsqlCommand("""
            UPDATE identity."IntegrationCredentialSecrets" SET "ExpiresAtUtc" = "ExpiresAtUtc" + interval '90 days' WHERE "CredentialId" = $1
            """, connection, rotation))
        {
            rotate.Parameters.AddWithValue(seeded.CredentialId);
            Assert.Equal(1, await rotate.ExecuteNonQueryAsync(Ct));
        }

        var consuming = ConsumeAsync(seeded.TenantId);
        await using (var waiting = admin.CreateCommand("""
            SELECT EXISTS (SELECT FROM pg_stat_activity WHERE datname = current_database() AND $1 = ANY(pg_blocking_pids(pid)))
            """))
        {
            waiting.Parameters.AddWithValue(connection.ProcessID);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(Ct);
            limit.CancelAfter(TimeSpan.FromSeconds(20));
            while (await waiting.ExecuteScalarAsync(limit.Token) is not true) await Task.Delay(20, limit.Token);
        }

        if (confirmed) await rotation.CommitAsync(Ct);
        else await rotation.RollbackAsync(Ct);
        await consuming;

        var secret = await ReadSecretAsync(seeded.TenantId, seeded.CredentialId);
        Assert.Equal(confirmed ? null : secret.ExpiresAtUtc, secret.ExpiryNoticeForUtc);
    }

    /// <summary>
    /// La que creó la versión anterior no dejó aviso, y el de otra se pudo perder con la cola: al arrancar vuelve el de cada una, para su fecha,
    /// y solo donde el módulo está prendido.
    /// </summary>
    [Fact]
    public async Task Starting_a_copy_leaves_the_notice_of_each_credential_that_has_none()
    {
        var soon = await SeedAsync(true);
        var later = await SeedAsync(true, expiresInDays: 90);
        var off = await SeedAsync(false);
        Assert.Empty(await NoticesOfAsync(soon.TenantId));

        await ActivatorUtilities.CreateInstance<IntegrationCredentialExpirySafetyNetParticipant>(factory.Services).RunAsync(null, Ct);

        var nowUtc = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        Assert.InRange(Assert.Single(await NoticesOfAsync(soon.TenantId)), nowUtc.AddMinutes(-5), nowUtc.AddMinutes(1));
        Assert.InRange(Assert.Single(await NoticesOfAsync(later.TenantId)), nowUtc.AddDays(83).AddMinutes(-5), nowUtc.AddDays(83).AddMinutes(1));
        Assert.Empty(await NoticesOfAsync(off.TenantId));
    }

    /// <summary>
    /// Reactivar una organización no deja otro aviso, así que el que se perdió vuelve también mientras está suspendida. Se da por avisado
    /// igual, y al reactivarla la campana muestra la credencial.
    /// </summary>
    [Fact]
    public async Task A_suspended_organization_gets_its_lost_notice_back_and_the_bell_shows_it()
    {
        var suspended = await SeedAsync(true, suspended: true);

        await ActivatorUtilities.CreateInstance<IntegrationCredentialExpirySafetyNetParticipant>(factory.Services).RunAsync(null, Ct);

        Assert.Single(await NoticesOfAsync(suspended.TenantId));
        await ConsumeAsync(suspended.TenantId);
        var secret = await ReadSecretAsync(suspended.TenantId, suspended.CredentialId);
        Assert.Equal(secret.ExpiresAtUtc, secret.ExpiryNoticeForUtc);

        await InOrganizationAsync(suspended.TenantId, services => services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            (await services.GetRequiredService<ITenantRepository>().GetByIdAsync(suspended.TenantId, ct))!.Activate(), CommitPolicy.OnSuccess, Ct));
        var manager = new NotificationContext(Guid.CreateVersion7(), Access.Business, [Permissions.Integrations.Manage]);
        Assert.Single(await NoticesAsync(suspended.TenantId, manager));
    }

    private Task ConsumeAsync(Guid tenantId) => InOrganizationAsync(tenantId, async services =>
    {
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var consumed = await services.GetRequiredService<IQueuedMessageConsumer<CheckIntegrationCredentialExpiries>>()
            .ConsumeAsync(new CheckIntegrationCredentialExpiries(tenantId, nowUtc), Ct);
        Assert.True(consumed.IsSuccess);
    });

    private async Task InOrganizationAsync(Guid tenantId, Func<IServiceProvider, Task> work)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        await work(scope.ServiceProvider);
    }

    private async Task<DateTime[]> NoticesOfAsync(Guid tenantId) =>
    [
        .. (await ScheduledNotices.ListAsync<CheckIntegrationCredentialExpiries>(factory, "integrations.check-credential-expiries",
            message => message.TenantId == tenantId, Ct)).Select(notice => notice.DeliverAtUtc),
    ];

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

    private async Task<(Guid TenantId, Guid CredentialId)> SeedAsync(bool enabled, int credentials = 1, int expiresInDays = 6,
        bool suspended = false)
    {
        using var client = factory.CreateClient();
        var organization = Tenant.CreateBusiness("Avisos de integración " + Guid.CreateVersion7().ToString("N")[..8],
            requiresApproval: false);
        Assert.True(organization.Activate().IsSuccess);
        if (suspended) Assert.True(organization.Suspend().IsSuccess);

        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(organization.Id);
        var context = services.GetRequiredService<ApplicationDbContext>();
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var expiresAtUtc = nowUtc.AddDays(expiresInDays);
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
