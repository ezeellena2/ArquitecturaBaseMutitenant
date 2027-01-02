using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;
using ArquitecturaBaseMultitenant.Infrastructure.StructuredData;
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

    [Fact]
    public async Task Only_a_refusal_that_is_never_charged_returns_its_reservation()
    {
        await using var database = new ApiFactory();
        await database.InitializeAsync();
        using var net = new Network();
        await using var app = Install(database, net);
        using var admin = await FundedAsync(app);
        using var member = Client(app);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(app, member,
            await AccountJourney.RegisterAsync(app, member, Ct), "Rechazos");

        var held = 0;
        foreach (var (status, free) in new[] { (401, true), (402, true), (404, true), (429, true), (400, false), (403, false), (408, false), (502, false) })
        {
            net.Refusal = (HttpStatusCode)status;
            var id = await SendAsync(app, member, tenant, $"Rechazo {status}");
            Assert.False(net.LastTicket.TryGetProperty("priority", out _));
            if (!free) held++;
            await using var scope = app.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var entry = await db.Set<PlatformClassificationOperation>().AsNoTracking().SingleAsync(row => row.OperationId == id, Ct);
            Assert.True(entry.Claimed);
            Assert.Equal(free, entry.Released);
            Assert.Null(entry.Charge);
            Assert.All(await db.Set<PlatformClassificationPeriod>().AsNoTracking().ToListAsync(Ct), period =>
            {
                Assert.Equal(held * entry.Maximum, period.Held);
                Assert.Equal(0m, period.Spent);
            });
        }

        Assert.Equal(8, net.Questions.Count);
        Assert.Equal(8, net.Tickets);

        // Lo que no se arregla solo llega a Incidentes de Plataforma: clave, saldo y ruta son la misma falla.
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        stop.CancelAfter(TimeSpan.FromSeconds(45));
        await using var reading = app.Services.CreateAsyncScope();
        var incidents = reading.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<HelpdeskIncident>().AsNoTracking()
            .Where(row => row.Category == typeof(OpenRouterClassificationTransport).FullName);
        while (await incidents.SumAsync(row => row.Occurrences, stop.Token) < 3) await Task.Delay(100, stop.Token);
        Assert.Equal(3, Assert.Single(await incidents.ToListAsync(stop.Token)).Occurrences);
    }

    [Fact]
    public async Task A_slow_account_stops_the_pass_on_time_and_reports_what_is_left()
    {
        await using var database = new ApiFactory();
        await database.InitializeAsync();
        using var net = new Network();
        var clock = new FakeTimeProvider();
        await using var app = Install(database, net, services => services.AddScoped<IHelpdeskClassificationSettlement>(provider =>
            ActivatorUtilities.CreateInstance<HelpdeskClassificationSettlementRunner>(provider, clock)));
        using var admin = await FundedAsync(app);
        using var member = Client(app);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(app, member,
            await AccountJourney.RegisterAsync(app, member, Ct), "Cuenta lenta");
        var ids = new List<Guid>();
        foreach (var title in new[] { "Uno", "Dos", "Tres" }) ids.Add(await SendAsync(app, member, tenant, title));

        net.Cost = 0.0002m;
        net.Before = uri =>
        {
            if (uri.AbsolutePath == "/api/v1/generation") clock.Advance(TimeSpan.FromMinutes(3));
            return Task.CompletedTask;
        };
        Assert.Equal(new(0, true, false), await SettleAsync(app.Services));
        Assert.Single(await EntriesAsync(app.Services, [.. ids]), entry => entry.Charge is null);

        Assert.Equal(new(0, false, false), await SettleAsync(app.Services));
        Assert.All(await EntriesAsync(app.Services, [.. ids]), entry => Assert.Equal(0.0002m, entry.Charge));
    }

    [Fact]
    public async Task Late_costs_settle_after_revoking_disabling_deleting_and_rotating()
    {
        await using var database = new ApiFactory();
        await database.InitializeAsync();
        using var net = new Network();
        await using var app = Install(database, net);
        using var admin = await FundedAsync(app);
        using var member = Client(app);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(app, member,
            await AccountJourney.RegisterAsync(app, member, Ct), "Costos tardíos");
        var revoked = await SendAsync(app, member, tenant, "Autorización retirada");
        var deleted = await SendAsync(app, member, tenant, "Pedido borrado");
        var plain = await SendAsync(app, member, tenant, "Solo la clave cambia");
        Assert.Equal(3, net.Questions.Count);

        await WriteAsync(app.Services, null, async services => (await services.GetRequiredService<ApplicationDbContext>()
            .Set<PlatformClassificationOffer>().AsTracking().SingleAsync(row => row.OperationId == revoked, Ct)).Revoke());
        await WriteAsync(app.Services, tenant, async services =>
        {
            var requests = services.GetRequiredService<IHelpdeskRetentionRepository>();
            var rows = await requests.LockAsync([deleted], lockRequests: true, Ct);
            await requests.WithdrawAsync([deleted], Ct);
            await requests.DeleteAsync(rows, Ct);
        });
        net.Accepted = "openrouter-ficticia-renovada";
        var version = (await admin.GetFromJsonAsync<JsonElement>(OpenRouter, Ct)).GetProperty("version").GetUInt32();
        await ConnectAsync(admin, OpenRouter, new { version, apiKey = net.Accepted }, version);
        await ToggleAsync(app.Services, tenant, suspend: false, active: false);

        // Una cuenta distinta no conoce esas consultas: las reservas siguen retenidas.
        net.Cost = 0.0002m;
        net.OtherAccount = true;
        Assert.Equal(new(0, false, true), await SettleAsync(app.Services));
        Guid[] all = [revoked, deleted, plain];
        Assert.All(await EntriesAsync(app.Services, all), entry => Assert.Null(entry.Charge));

        net.OtherAccount = false;
        Assert.Equal(new(0, false, false), await SettleAsync(app.Services));
        Assert.Equal(new(0, false, false), await SettleAsync(app.Services));
        var settled = await EntriesAsync(app.Services, all);
        Assert.Equal(3, settled.Select(entry => entry.Reference).Distinct().Count());
        Assert.All(settled, entry => Assert.Equal(0.0002m, entry.Charge));
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.All(await db.Set<PlatformClassificationPeriod>().AsNoTracking().ToListAsync(Ct), period =>
        {
            Assert.Equal(0m, period.Held);
            Assert.Equal(0.0006m, period.Spent);
        });
        Assert.Equal(3, net.Questions.Count);

        // El comprobante solo vale para la cotización original, cerrado y de la misma organización.
        var row = await db.Set<PlatformClassificationOffer>().AsNoTracking().SingleAsync(item => item.OperationId == plain, Ct);
        var reader = scope.ServiceProvider.GetRequiredService<IPlatformClassificationOfferReader>();
        var proof = (await reader.FindReceiptAsync(plain, row.AttemptId, Ct))!.Reading;
        Assert.Null(await reader.FindAsync(Guid.NewGuid(), plain, Ct));
        Assert.Null(await reader.FindReceiptAsync(plain, Guid.NewGuid(), Ct));
        Assert.Throws<ArgumentException>(() => row.Confirm(proof with { Final = false }));
        Assert.Throws<ArgumentException>(() => row.Confirm(proof with { Quote = proof.Quote with { TariffId = Guid.NewGuid() } }));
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

    private static async Task<PlatformClassificationOperation[]> EntriesAsync(IServiceProvider provider, Guid[] ids)
    {
        await using var scope = provider.CreateAsyncScope();
        var rows = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<PlatformClassificationOperation>()
            .AsNoTracking().Where(row => ids.Contains(row.OperationId)).ToArrayAsync(Ct);
        Assert.Equal(ids.Length, rows.Length);
        return rows;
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
