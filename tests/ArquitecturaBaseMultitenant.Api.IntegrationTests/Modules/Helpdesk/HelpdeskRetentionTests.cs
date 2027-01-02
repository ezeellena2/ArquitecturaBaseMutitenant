using System.Reflection;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Organization;
using Microsoft.AspNetCore.TestHost;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>SP-15. La revisión fallida difiere los cerrados vinculados. La inactividad máxima alcanza a todos los pedidos.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskRetentionTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Cleanup_without_an_enabled_feature_observes_both_deadlines_and_removes_the_inbox_and_file_links()
    {
        var availability = new SimulatedTenantAvailability();
        using var installed = HelpdeskTestHost.Installed(factory);
        using var host = installed.WithWebHostBuilder(builder =>
        {
            SignalQueue.Install(builder, TimeSpan.Zero, typeof(DeleteStoredFiles));
            builder.ConfigureTestServices(services => services.AddSingleton<ITenantAvailability>(availability));
        });
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenant = await OrganizationJourney.StageAsync(host, account, "Retención", Ct);
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var rows = await SeedAsync(services, account.UserId);
        var repository = services.GetRequiredService<IHelpdeskRequestRepository>();
        var fileId = await ContractExamplePhoto.StoreAsync(services, HelpdeskCapture.Use, "adjunto.png",
            id => repository.AddCapture(HelpdeskRequestFile.Create(rows[0].Id, id, 0)), Ct);

        async Task RunAsync(bool reconciled, params HelpdeskRequest[] survivors)
        {
            await using var run = host.Services.CreateAsyncScope();
            var result = await run.ServiceProvider.GetRequiredService<IHelpdeskRetention>().RunAsync(reconciled, Ct);
            Assert.Equal(JobRunOutcome.Completed, result.Outcome);
            var expected = survivors.Select(row => row.Id).Order().ToArray();
            var actual = await db.Set<HelpdeskRequest>().AsNoTracking().Where(row => row.TenantId == tenant).Select(row => row.Id).ToArrayAsync(Ct);
            var projections = await db.Set<HelpdeskTicket>().AsNoTracking().Where(row => row.OrganizationId == tenant).Select(row => row.Id).ToArrayAsync(Ct);
            Assert.Equal(expected, actual.Order());
            Assert.Equal(expected, projections.Order());
            Assert.Equal(expected.Length, await db.Set<HelpdeskFact>().CountAsync(row => row.TenantId == tenant, Ct));
            Assert.Equal(expected.Length + 1, await db.Set<HelpdeskMessage>().CountAsync(row => row.TenantId == tenant, Ct));
            Assert.Equal(expected.Length, await db.Set<HelpdeskParticipant>().CountAsync(row => row.TenantId == tenant, Ct));
        }

        availability.Set(tenant, TenantAvailabilityState.Maintenance);
        await RunAsync(true, rows);
        Assert.True(await db.Set<HelpdeskRequestFile>().AnyAsync(row => row.TenantId == tenant, Ct));
        Assert.Empty(SignalQueue.Of(host).Pending);
        availability.Reopen(tenant);

        var batches = services.GetRequiredService<IHelpdeskRetentionBatchService>();
        Assert.Empty((await batches.WithdrawAsync([rows[6].Id, rows[7].Id], true, Ct)).Value);
        var expired = rows[0].Id;
        var first = await batches.WithdrawAsync([expired], false, Ct);
        Assert.Equal(expired, Assert.Single(first.Value));
        Assert.False(await db.Set<HelpdeskTicket>().AnyAsync(row => row.Id == expired, Ct));
        // Una publicación entre ambas transacciones impide dejar un título sin su pedido.
        Assert.True((await services.GetRequiredService<IHelpdeskInboxService>().PublishAsync(expired, Ct)).IsSuccess);
        Assert.Empty((await batches.DeleteAsync([expired], false, Ct)).Value);
        Assert.True(await db.Set<HelpdeskRequest>().AnyAsync(row => row.Id == expired && row.TenantId == tenant, Ct));
        // Al cortarse tras retirar la bandeja, el siguiente recorrido aún encuentra el original.
        Assert.True((await batches.WithdrawAsync([expired], false, Ct)).IsSuccess);
        await RunAsync(false, rows[1], rows[2], rows[3], rows[6], rows[7]);
        Assert.False(await db.Set<HelpdeskRequestFile>().AnyAsync(row => row.TenantId == tenant, Ct));
        var released = await db.Set<StoredFile>().AsNoTracking().SingleAsync(row => row.TenantId == tenant && row.Id == fileId, Ct);
        Assert.NotNull(released.ThumbnailKey);
        Assert.NotNull(released.ReleasedAtUtc);
        await HelpdeskFileDeletion.DeliverAsync(host, tenant, fileId, Ct);
        await RunAsync(true, rows[2], rows[3], rows[6], rows[7]);
        await RunAsync(true, rows[2], rows[3], rows[6], rows[7]);
        Assert.Empty(SignalQueue.Of(host).Pending);
    }

    [Fact]
    public async Task An_organization_that_fails_is_counted_and_does_not_stop_the_next_one()
    {
        var failing = Guid.Empty;
        using var installed = HelpdeskTestHost.Installed(factory);
        using var host = installed.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            var inner = services.Last(row => row.ServiceType == typeof(IHelpdeskRetentionRepository)).ImplementationType!;
            services.AddScoped<IHelpdeskRetentionRepository>(provider => FailingRetention.Wrap(
                (IHelpdeskRetentionRepository)ActivatorUtilities.CreateInstance(provider, inner),
                () => provider.GetRequiredService<ITenantContext>().TenantId == failing));
        }));
        var tenants = new List<Guid>();
        foreach (var name in new[] { "Falla", "Sigue" })
        {
            using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
            var account = await AccountJourney.RegisterAsync(host, client, Ct);
            tenants.Add(await OrganizationJourney.StageAsync(host, account, name, Ct));
            await using var seed = HelpdeskPermissionChange.Open(host.Services, tenants[^1]);
            await SeedAsync(seed.ServiceProvider, account.UserId);
        }
        // El descubrimiento va por identificador: la que falla es la primera.
        tenants.Sort((a, b) => string.CompareOrdinal(a.ToString("N"), b.ToString("N")));
        failing = tenants[0];

        await using var run = host.Services.CreateAsyncScope();
        var result = await run.ServiceProvider.GetRequiredService<HelpdeskDailyJob>().RunAsync(Ct);

        Assert.Equal(JobRunOutcome.Partial, result.Outcome);
        Assert.Equal(8, await CountAsync(tenants[0]));
        Assert.True(await CountAsync(tenants[1]) < 8);

        async Task<int> CountAsync(Guid tenant)
        {
            await using var scope = HelpdeskPermissionChange.Open(host.Services, tenant);
            return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<HelpdeskRequest>()
                .CountAsync(row => row.TenantId == tenant, Ct);
        }
    }

    /// <summary>La base no responde para una sola organización.</summary>
    public class FailingRetention : DispatchProxy
    {
        private IHelpdeskRetentionRepository inner = null!;
        private Func<bool> fails = null!;

        internal static IHelpdeskRetentionRepository Wrap(IHelpdeskRetentionRepository inner, Func<bool> fails)
        {
            var proxy = Create<IHelpdeskRetentionRepository, FailingRetention>();
            ((FailingRetention)(object)proxy).inner = inner;
            ((FailingRetention)(object)proxy).fails = fails;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            fails() ? throw new IOException("unavailable") : targetMethod!.Invoke(inner, args);
    }

    private static async Task<HelpdeskRequest[]> SeedAsync(IServiceProvider services, Guid userId)
    {
        var settings = await services.GetRequiredService<IHelpdeskSettingsReader>().FindAsync(Ct);
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var inactive = nowUtc.AddDays(-(settings?.InactiveRetentionDays ?? HelpdeskSettingsLimits.DefaultInactiveRetentionDays) - 2);
        var closed = nowUtc.AddDays(-(settings?.ClosedRetentionDays ?? HelpdeskSettingsLimits.DefaultClosedRetentionDays) - 1);
        HelpdeskRequest Create() => HelpdeskRequest.Create(userId, Guid.NewGuid(), HelpdeskRequestOrigin.Web,
            HelpdeskRequestType.Problem, "Prueba", "Detalle", HelpdeskVisibility.Private, inactive).Value;
        HelpdeskRequest[] rows = [Create(), Create(), Create(), Create(), Create(), Create(), Create(), Create()];
        Assert.True(rows[5].BeginDelivery(inactive));
        foreach (var row in rows.Skip(1).Where(row => row != rows[5]))
        {
            var key = row.Id.ToString("N")[^14..];
            Assert.True(row.LinkTicket(key, "SOP-" + key, inactive));
            Assert.True(row.ApplyStatus(HelpdeskRequestStatus.Resolved, row == rows[4] ? inactive.AddMinutes(1) : closed));
        }
        rows[6].MarkInaccessible();
        var uncertain = HelpdeskMessage.Reply(rows[7], userId, rows[7].AuthorPeriodId!.Value, "Respuesta sin acuse", closed).Value;
        Assert.True(uncertain.BeginPost());
        Assert.True(rows[2].RequestRefresh(nowUtc));
        Assert.True(rows[3].ApplyStatus(HelpdeskRequestStatus.InProgress, nowUtc));
        Assert.True(rows[4].RequestRefresh(nowUtc));
        var repository = services.GetRequiredService<IHelpdeskRequestRepository>();
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var context = services.GetRequiredService<ApplicationDbContext>();
            context.Add(uncertain);
            foreach (var row in rows)
            {
                repository.Add(row, HelpdeskParticipant.ForAuthor(row));
                var fact = row.RecordFact(HelpdeskFactKind.Reply, "comment:1", row.CreatedAtUtc);
                context.Add(fact);
                context.Add(HelpdeskMessage.Publish(fact, "1", "Respuesta", row.CreatedAtUtc));
            }
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
        var inbox = services.GetRequiredService<IHelpdeskInboxService>();
        foreach (var row in rows) Assert.True((await inbox.PublishAsync(row.Id, Ct)).IsSuccess);
        return rows;
    }
}
