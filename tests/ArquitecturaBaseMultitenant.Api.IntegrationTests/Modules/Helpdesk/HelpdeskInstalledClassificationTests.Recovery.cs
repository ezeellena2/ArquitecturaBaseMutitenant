using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Cortes en el medio de una clasificación: el pedido llega una sola vez y cada reserva termina en su costo.</summary>
public sealed partial class HelpdeskInstalledClassificationTests
{
    [Theory]
    [InlineData("/api/v1/chat/completions", false)]
    [InlineData("/api/v1/chat/completions", true)]
    [InlineData("/rest/api/3/priority/2", false)]
    [InlineData("/rest/api/3/priority/2", true)]
    public async Task Losing_access_before_reaching_jira_keeps_the_request_recoverable(string moment, bool suspend)
    {
        await using var database = new ApiFactory();
        await database.InitializeAsync();
        using var net = new Network();
        await using var app = Install(database, net);
        using var admin = await FundedAsync(app);
        using var member = Client(app);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(app, member,
            await AccountJourney.RegisterAsync(app, member, Ct), "Corte en espera");
        var id = await CreateAsync(member, "Corte durante la consulta");

        net.Before = uri => uri.AbsolutePath == moment ? ToggleAsync(app.Services, tenant, suspend, active: false) : Task.CompletedTask;
        await StepAsync(app.Services, tenant, id);
        net.Before = null;

        Assert.Equal(0, net.Tickets);
        var waiting = await ReadAsync(app.Services, tenant, id);
        Assert.Equal(HelpdeskDeliveryState.Pending, waiting.DeliveryState);
        Assert.Equal(0, waiting.Attempts);
        Assert.NotNull(waiting.NextAttemptAtUtc);

        await ToggleAsync(app.Services, tenant, suspend, active: true);
        await DeliverAsync(app.Services, tenant, id);
        Assert.Equal(1, net.Tickets);
        Assert.InRange(net.Questions.Count, 0, 1);
    }

    [Fact]
    public async Task A_deadline_while_the_charge_reference_is_being_saved_still_delivers_once_in_the_same_turn()
    {
        await using var database = new ApiFactory();
        await database.InitializeAsync();
        using var net = new Network();
        var clock = new FakeTimeProvider();
        var saving = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var app = Install(database, net, services =>
        {
            // Solo el minuto de espera usa el reloj simulado. Lo demás corre como en la instalación.
            services.AddScoped(provider => ActivatorUtilities.CreateInstance<HelpdeskClassificationRequester>(provider, clock));
            services.AddScoped<PlatformClassificationOfferRepository>();
            services.AddScoped<IPlatformClassificationOfferRepository>(provider => new SlowOffers(
                provider.GetRequiredService<PlatformClassificationOfferRepository>(),
                provider.GetRequiredService<ApplicationDbContext>(), saving));
        });
        using var admin = await FundedAsync(app);
        using var member = Client(app);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(app, member,
            await AccountJourney.RegisterAsync(app, member, Ct), "Espera vencida");
        var id = await CreateAsync(member, "Respuesta sobre la hora");

        var delivering = DeliverAsync(app.Services, tenant, id);
        await saving.Task.WaitAsync(TimeSpan.FromSeconds(60), Ct);
        clock.Advance(TimeSpan.FromMinutes(1));
        await delivering;

        Assert.Equal(1, net.Tickets);
        Assert.False(net.LastTicket.TryGetProperty("priority", out _));
        Assert.Single(net.Questions);
        net.Cost = 0.000213m;
        await SettleAsync(app.Services);
        await AssertLedgerAsync(app.Services, id, held: false, 0.000213m);
    }

    /// <summary>Las dos conexiones comprobadas y presupuesto de sobra. Devuelve la sesión del operador.</summary>
    private static async Task<HttpClient> FundedAsync(WebApplicationFactory<Program> app)
    {
        var admin = Client(app);
        await HelpdeskSettingsPersistenceTests.AuthorizeAsync(app, admin, PlatformPermissions.Settings.Manage);
        await ConnectAsync(admin, Jira, new { version = 0, site = Network.Site, email = "servicio@example.test", apiKey = "jira-ficticia" });
        await ConnectAsync(admin, OpenRouter, new { version = 0, apiKey = Network.Key });
        await FundAsync(admin, 0, 1m, 5m);
        return admin;
    }

    private static async Task ToggleAsync(IServiceProvider provider, Guid tenant, bool suspend, bool active) =>
        await WriteAsync(provider, null, async services =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            if (suspend)
            {
                var row = await db.Tenants.AsTracking().SingleAsync(item => item.Id == tenant, Ct);
                Assert.True((active ? row.Activate() : row.Suspend()).IsSuccess);
                return;
            }

            var feature = await db.Set<TenantFeature>().AsTracking()
                .SingleAsync(item => item.TenantId == tenant && item.FeatureKey == HelpdeskFeature.Key, Ct);
            Assert.True(feature.Update(active, TenantFeatureSource.Manual, null).IsSuccess);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System,
                Guid.Empty, tenant, "Cambio de prueba", services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
        });

    private static async Task WriteAsync(IServiceProvider provider, Guid? tenant, Func<IServiceProvider, Task> write)
    {
        await using var scope = provider.CreateAsyncScope();
        if (tenant is { } id) scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(id, TenantKind.Business);
        var saved = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async _ =>
        {
            await write(scope.ServiceProvider);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
    }

    private static async Task<HelpdeskRequest> ReadAsync(IServiceProvider provider, Guid tenant, Guid id)
    {
        await using var scope = provider.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
        return (await scope.ServiceProvider.GetRequiredService<IHelpdeskInboxRepository>().ReadRequestAsync(id, Ct))!;
    }

    /// <summary>Guarda la referencia en la misma conexión del turno y tarda lo suficiente para que venza la espera.</summary>
    private sealed class SlowOffers(PlatformClassificationOfferRepository inner, ApplicationDbContext db, TaskCompletionSource saving)
        : IPlatformClassificationOfferRepository
    {
        public Task<bool> TryAddAsync(PlatformClassificationOfferRow row, CancellationToken ct) => inner.TryAddAsync(row, ct);

        public Task<string?> FindGenerationAsync(Guid operationId, Guid attemptId, CancellationToken ct) =>
            inner.FindGenerationAsync(operationId, attemptId, ct);

        public async Task<bool> SetGenerationAsync(Guid operationId, Guid attemptId, string generationId, CancellationToken ct)
        {
            var sleeping = db.Database.ExecuteSqlAsync($"SELECT pg_sleep(1)", ct);
            saving.SetResult();
            await sleeping;
            return await inner.SetGenerationAsync(operationId, attemptId, generationId, ct);
        }

        public Task ConfirmAsync(OpenRouterReceiptReading receipt, CancellationToken ct) => inner.ConfirmAsync(receipt, ct);
    }
}
