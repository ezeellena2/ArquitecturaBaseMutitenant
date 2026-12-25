using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

[Collection(ApiTestGroup.Name)]
public sealed class AssistantBudgetOutboxTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static Money Usd(decimal amount) => new(amount, CurrencyCode.Create("USD").Value);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Two_hosts_enqueue_only_once_while_the_month_is_open(bool closed)
    {
        using var client = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var organizationId = await OrganizationJourney.StageAsync(factory, account, "Budget owner", Ct);
        var month = AssistantBudgetMonth.Create(organizationId, new DateOnly(2026, 10, 1), "America/Argentina/Buenos_Aires",
            new DateTime(2026, 10, 1, 3, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 1, 3, 0, 0, DateTimeKind.Utc));
        var alert = AssistantBudgetAlert.Create(organizationId, month.Id, AssistantKeyFunding.OwnKey, 80, Usd(80), Usd(100));
        using (var scope = factory.Services.CreateScope())
        {
            var services = scope.ServiceProvider;
            Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                services.GetRequiredService<ApplicationDbContext>().AddRange(month, alert);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        }
        await AssistantTestData.EnableAsync(factory, organizationId, month.EndUtc.AddHours(-1));
        long before;
        using (var scope = factory.Services.CreateScope()) before = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .OutboxMessages.CountAsync(row => row.UserId == account.UserId, Ct);
        var clock = new FakeTimeProvider(new DateTimeOffset(month.EndUtc.AddHours(closed ? 0 : -2)));
        // ApiFactory genera otra clave técnica por host. Dos réplicas reales comparten la del HMAC del destino.
        var sharedKey = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        void Configure(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            builder.UseSetting("Authentication:LoginCode:HashKey", sharedKey);
            builder.ConfigureTestServices(services => services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock)));
        }
        using var primary = factory.WithWebHostBuilder(Configure);
        using var replica = factory.WithWebHostBuilder(Configure);
        _ = replica.Services;
        var results = await Task.WhenAll(RetryAsync(primary.Services, alert.Id), RetryAsync(replica.Services, alert.Id));
        Assert.All(results, result => Assert.True(result.IsSuccess, result.Error.Code));
        using var read = factory.Services.CreateScope();
        var db = read.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var stored = await db.Set<AssistantBudgetAlert>().AsNoTracking().SingleAsync(row => row.Id == alert.Id, Ct);
        var deliveries = await db.Set<AssistantBudgetDelivery>().AsNoTracking().Where(row => row.AlertId == alert.Id).ToListAsync(Ct);
        if (closed)
        {
            Assert.Equal(month.EndUtc, stored.ExpiredAtUtc);
            Assert.Null(stored.EnqueuedAtUtc);
            Assert.Empty(deliveries);
            Assert.Equal(before, await db.OutboxMessages.CountAsync(row => row.UserId == account.UserId, Ct));
            return;
        }
        Assert.NotNull(stored.EnqueuedAtUtc);
        var delivery = Assert.Single(deliveries);
        var message = await db.OutboxMessages.AsNoTracking().SingleAsync(row => row.Id == delivery.MessageId, Ct);
        Assert.Equal(organizationId, message.TenantId);
        Assert.Equal(month.EndUtc, message.DiscardAfterUtc);
        Assert.Equal(before + 1, await db.OutboxMessages.CountAsync(row => row.UserId == account.UserId, Ct));
        Assert.True((await RetryAsync(primary.Services, alert.Id)).IsSuccess);
        Assert.Equal(before + 1, await db.OutboxMessages.CountAsync(row => row.UserId == account.UserId, Ct));

        // Tablero Mensajes, «Asistente: 80% del tope (su clave)»: la organización, el mes del tope y el enlace al uso.
        var protector = read.ServiceProvider.GetRequiredService<IPayloadProtector>();
        var email = Assert.Single((await db.OutboxMessages.AsNoTracking()
                .Where(row => row.UserId == account.UserId && row.Channel == "email" && row.EncryptedPayload != "").ToArrayAsync(Ct))
            .Select(row => JsonSerializer.Deserialize<EmailMessage>(protector.Unprotect(row.EncryptedPayload))!),
            message => message.Subject.Contains("Budget owner", StringComparison.Ordinal));
        Assert.Equal(account.Email.Value, email.To);
        Assert.Equal("El asistente de Budget owner usó el 80% del tope del mes", email.Subject);
        Assert.Contains("Si llega al tope, el asistente deja de responder hasta el 01/11/2026.", email.TextBody, StringComparison.Ordinal);
        Assert.Contains("Mes: 01/10/2026 – 31/10/2026", email.TextBody, StringComparison.Ordinal);
        Assert.Contains("Ver el uso: ", email.TextBody, StringComparison.Ordinal);
        Assert.Contains("/org/asistente/uso", email.TextBody, StringComparison.Ordinal);

        using var dispatch = replica.Services.CreateScope();
        var guard = dispatch.ServiceProvider.GetServices<IEmailDispatchPolicy>().Single(item => item.Key == email.DispatchPolicy);
        Assert.True(await guard.AllowsAsync(message.Id, organizationId, email.To, Ct));
        Assert.False(await guard.AllowsAsync(message.Id, Guid.NewGuid(), email.To, Ct));
        Assert.False(await guard.AllowsAsync(message.Id, organizationId, "cambio@example.test", Ct));
        clock.Advance(TimeSpan.FromHours(1));
        var sender = dispatch.ServiceProvider.GetServices<IChannelSender>().OfType<IChannelReceiptSender>()
            .Single(item => item.Key == OutboxChannel.Email);
        var receipt = await sender.SendWithReceiptAsync(protector.Unprotect(message.EncryptedPayload), organizationId, message.Id, Ct);
        Assert.Equal(OutboxMessage.RevokedCode, receipt.SafeCode);
        Assert.False(receipt.IsRetryable);
    }

    [Fact]
    public async Task An_alert_without_a_verified_owner_stays_pending()
    {
        var tenant = Tenant.CreateBusiness("Sin destinatario", requiresApproval: false);
        Assert.True(tenant.Activate().IsSuccess);
        var start = new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc);
        var month = AssistantBudgetMonth.Create(tenant.Id, DateOnly.FromDateTime(start), "UTC", start, start.AddMonths(1));
        var alert = AssistantBudgetAlert.Create(tenant.Id, month.Id, AssistantKeyFunding.OwnKey, 100, Usd(100), Usd(100));
        using (var scope = factory.Services.CreateScope())
        {
            var services = scope.ServiceProvider;
            Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                services.GetRequiredService<ApplicationDbContext>().AddRange(tenant, month, alert);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        }
        await AssistantTestData.EnableAsync(factory, tenant.Id);
        var clock = new FakeTimeProvider(new DateTimeOffset(start));
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock))));
        var job = ActivatorUtilities.CreateInstance<AssistantBudgetAlertJob>(host.Services);
        await job.RunAsync(Ct);
        using var read = factory.Services.CreateScope();
        var alerts = read.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<AssistantBudgetAlert>().AsNoTracking();
        var pending = await alerts.SingleAsync(row => row.Id == alert.Id, Ct);
        Assert.Null(pending.EnqueuedAtUtc);
        Assert.Null(pending.ExpiredAtUtc);
        clock.Advance(month.EndUtc - start);
        await job.RunAsync(Ct);
        var closed = await alerts.SingleAsync(row => row.Id == alert.Id, Ct);
        Assert.Null(closed.EnqueuedAtUtc);
        Assert.Equal(month.EndUtc, closed.ExpiredAtUtc);
    }

    /// <summary>
    /// KAN-826: con el Asistente apagado o vencido, el reintento no genera el aviso de esa organización ni frena los de las
    /// demás. Si lo recupera en el mismo mes, cada aviso sale una sola vez, con su clave o con la de la plataforma.
    /// </summary>
    [Fact]
    public async Task A_pending_alert_waits_while_the_assistant_is_off_or_expired_and_goes_out_once_after_reactivation()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        using var client = AssistantTestData.Client(isolated);
        var owner = await AccountJourney.RegisterAsync(isolated, client, Ct);
        using var operatorClient = AssistantTestData.Client(isolated);
        await RegisterOperatorWithSupportEmailAsync(isolated, operatorClient);
        // Un mes futuro, para que el trabajo programado del host, que usa el reloj real, no toque estas alertas.
        var startUtc = new DateTime(2035, 5, 1, 3, 0, 0, DateTimeKind.Utc);
        var clock = new FakeTimeProvider(new DateTimeOffset(startUtc.AddDays(10)));
        var names = new Dictionary<Guid, string>();
        var acmeId = await StageAlertsAsync("Acme");
        var betaId = await StageAlertsAsync("Beta");
        var deltaId = await StageAlertsAsync("Delta");
        await SetAssistantAsync(operatorClient, acmeId, enabled: true);
        await SetAssistantAsync(operatorClient, betaId, enabled: true);
        await AssistantTestData.EnableAsync(isolated, deltaId, clock.GetUtcNow().UtcDateTime.AddHours(1));

        await SetAssistantAsync(operatorClient, acmeId, enabled: false);
        clock.Advance(TimeSpan.FromHours(1));
        using var host = isolated.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock))));
        var job = ActivatorUtilities.CreateInstance<AssistantBudgetAlertJob>(host.Services);
        await job.RunAsync(Ct);
        Assert.Equal(["Beta OwnKey", "Beta PlatformKey"], await ListNoticesAsync());

        await SetAssistantAsync(operatorClient, acmeId, enabled: true);
        await SetAssistantAsync(operatorClient, deltaId, enabled: true);
        await job.RunAsync(Ct);
        await job.RunAsync(Ct);
        Assert.Equal(["Acme OwnKey", "Acme PlatformKey", "Beta OwnKey", "Beta PlatformKey", "Delta OwnKey", "Delta PlatformKey"],
            await ListNoticesAsync());

        async Task<Guid> StageAlertsAsync(string name)
        {
            var organizationId = await OrganizationJourney.StageAsync(isolated, owner, name, Ct);
            names.Add(organizationId, name);
            var month = AssistantBudgetMonth.Create(organizationId, DateOnly.FromDateTime(startUtc), "America/Argentina/Buenos_Aires",
                startUtc, startUtc.AddMonths(1));
            await using var scope = isolated.Services.CreateAsyncScope();
            var services = scope.ServiceProvider;
            Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                services.GetRequiredService<ApplicationDbContext>().AddRange(month,
                    AssistantBudgetAlert.Create(organizationId, month.Id, AssistantKeyFunding.OwnKey, 80, Usd(80), Usd(100)),
                    AssistantBudgetAlert.Create(organizationId, month.Id, AssistantKeyFunding.PlatformKey, 80, Usd(80), Usd(100)));
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
            return organizationId;
        }

        async Task<string[]> ListNoticesAsync()
        {
            await using var scope = isolated.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var notices = await (from delivery in db.Set<AssistantBudgetDelivery>().AsNoTracking()
                                 join alert in db.Set<AssistantBudgetAlert>() on delivery.AlertId equals alert.Id
                                 join message in db.OutboxMessages on delivery.MessageId equals message.Id
                                 select new { message.TenantId, alert.Funding }).ToArrayAsync(Ct);
            return [.. notices.Select(notice => $"{names[notice.TenantId!.Value]} {notice.Funding}").Order(StringComparer.Ordinal)];
        }
    }

    /// <summary>
    /// KAN-49 con dos versiones a la vez (ADR 0060): la anterior cierra un turno Personal que admitió la nueva y anota el aviso
    /// como de la organización del espacio personal, sin el alcance que no conoce. El mes es Personal: sale el aviso de Personas.
    /// </summary>
    [Fact]
    public async Task A_personal_month_alert_written_by_the_previous_version_goes_out_as_the_personal_one()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        using var client = AssistantTestData.Client(isolated);
        await AccountJourney.RegisterAsync(isolated, client, Ct);
        var personalId = await AssistantTestData.ActiveTenantAsync(client);
        using var operatorClient = AssistantTestData.Client(isolated);
        await RegisterOperatorWithSupportEmailAsync(isolated, operatorClient);
        var month = AssistantBudgetMonth.CreatePersonal(new DateOnly(2027, 2, 1),
            new DateTime(2027, 2, 1, 0, 0, 0, DateTimeKind.Utc), new DateTime(2027, 3, 1, 0, 0, 0, DateTimeKind.Utc));
        var alert = AssistantBudgetAlert.Create(personalId, month.Id, AssistantKeyFunding.PlatformKey, 80, Usd(8), Usd(10));
        Assert.Equal(AssistantBudgetScope.Business, alert.Scope);
        using (var scope = isolated.Services.CreateScope())
        {
            var services = scope.ServiceProvider;
            Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                services.GetRequiredService<ApplicationDbContext>().AddRange(month, alert);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        }

        using var host = isolated.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(month.StartUtc))))));
        Assert.True((await RetryAsync(host.Services, alert.Id)).IsSuccess);
        using var read = isolated.Services.CreateScope();
        var db = read.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var protector = read.ServiceProvider.GetRequiredService<IPayloadProtector>();
        var email = Assert.Single((await db.OutboxMessages.AsNoTracking()
                .Where(row => row.UserId == null && row.Channel == "email" && row.EncryptedPayload != "").ToArrayAsync(Ct))
            .Select(row => JsonSerializer.Deserialize<EmailMessage>(protector.Unprotect(row.EncryptedPayload))!),
            message => message.To == "soporte.plataforma@example.test");
        Assert.StartsWith("Personas usó el", email.Subject, StringComparison.Ordinal);
        Assert.Contains("El espacio personal de todas las cuentas", email.TextBody, StringComparison.Ordinal);
        Assert.DoesNotContain("clave de la plataforma", email.TextBody, StringComparison.Ordinal);
        Assert.Contains("/plataforma/asistente/uso", email.TextBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_historical_row_does_not_block_the_next_page_or_another_pass()
    {
        var startUtc = new DateTime(2025, 2, 1, 0, 0, 0, DateTimeKind.Utc);
        var months = Enumerable.Range(0, 103).Select(_ => AssistantBudgetMonth.Create(Guid.NewGuid(),
            new DateOnly(2025, 2, 1), "UTC", startUtc, startUtc.AddMonths(1))).ToArray();
        var rows = months.Select(month => AssistantBudgetAlert.Create(month.OrganizationId, month.Id,
            AssistantKeyFunding.OwnKey, 80, Usd(8), Usd(10))).ToArray();
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var work = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        Assert.True((await work.ExecuteInTransactionAsync(_ =>
        {
            db.AddRange(months);
            db.AddRange(rows);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        var ids = rows.Select(row => row.Id).Order().ToArray();
        var retry = new FailingRetry(ids[0]);
        using var replica = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<IAssistantBudgetAlertService>(retry))));
        var job = ActivatorUtilities.CreateInstance<AssistantBudgetAlertJob>(replica.Services);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => job.RunAsync(cancelled.Token));
        Assert.Empty(retry.Seen);
        await job.RunAsync(Ct);
        Assert.Equal(ids, retry.Seen.Where(ids.Contains));
        await ActivatorUtilities.CreateInstance<AssistantBudgetAlertJob>(factory.Services).RunAsync(Ct);
        Assert.Equal(ids.Length, await db.Set<AssistantBudgetAlert>().AsNoTracking()
            .CountAsync(row => ids.Contains(row.Id) && row.EnqueuedAtUtc == null && row.ExpiredAtUtc == startUtc.AddMonths(1), Ct));
    }

    private sealed class FailingRetry(Guid id) : IAssistantBudgetAlertService
    {
        public List<Guid> Seen { get; } = [];
        public Task<Result> RequestRecoveryAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<Result> ConsumeAsync(RecheckAssistantBudgetAlerts message, CancellationToken ct)
        {
            var alertId = message.SubjectId!.Value;
            Seen.Add(alertId);
            return id == alertId ? throw new InvalidOperationException() : Task.FromResult(Result.Success());
        }
    }

    [Fact]
    public async Task Retention_consolidates_each_final_state_even_if_the_observer_never_ran()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var work = services.GetRequiredService<IUnitOfWork>();
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var alert = AssistantBudgetAlert.Create(Guid.NewGuid(), Guid.NewGuid(), AssistantKeyFunding.OwnKey, 80, Usd(8), Usd(10));
        alert.MarkEnqueued(now);
        List<OutboxRetentionItem> batch = [];
        var outcomes = new[] { OutboxAttemptOutcome.Accepted, OutboxAttemptOutcome.Uncertain, OutboxAttemptOutcome.Rejected,
            OutboxAttemptOutcome.Rejected };
        Assert.True((await work.ExecuteInTransactionAsync(_ =>
        {
            db.Add(alert);
            foreach (var outcome in outcomes)
            {
                var lease = Guid.NewGuid();
                var message = OutboxMessage.Enqueue(OutboxChannel.Email, "test", now, discardAfterUtc: now.AddHours(1));
                message.TryClaim(lease, now, TimeSpan.FromMinutes(1), 1);
                Assert.True(message.TryComplete(lease, outcome, null, batch.Count == 3 ? OutboxMessage.RevokedCode : null,
                    now, TimeSpan.FromMinutes(1), 1));
                db.Add(message);
                db.Add(AssistantBudgetDelivery.Create(alert.Id, message.Id, Guid.NewGuid(), new string((char)('a' + batch.Count), 64)));
                batch.Add(new(message.Id, message.Channel, message.Status, message.LastErrorCode, null, now));
            }
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);

        Assert.True((await work.ExecuteInTransactionAsync(async token =>
        {
            foreach (var observer in services.GetServices<IOutboxDeliveryObserver>().Where(item =>
                item.Key == OutboxChannel.Email && item.ObservesSettlements))
                await observer.RecordSettlementAsync(batch[0].Id, token);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        Assert.Equal(1, await db.Set<AssistantBudgetDelivery>().CountAsync(row => row.AlertId == alert.Id && row.FinalStatus != null, Ct));
        Assert.True((await work.ExecuteInTransactionAsync(async token =>
        {
            foreach (var participant in services.GetServices<IOutboxRetentionParticipant>())
                await participant.ConsolidateGlobalAsync(batch, token);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        var states = await db.Set<AssistantBudgetDelivery>().AsNoTracking().Where(row => row.AlertId == alert.Id)
            .OrderBy(row => row.DestinationKey).Select(row => row.FinalStatus).ToArrayAsync(Ct);
        Assert.Equal(new OutboxStatus?[] { OutboxStatus.Sent, OutboxStatus.Uncertain, OutboxStatus.Failed, OutboxStatus.Cancelled }, states);
    }

    /// <summary>Ingresa un operador con todos los permisos y carga el correo de soporte de Plataforma.</summary>
    private static async Task RegisterOperatorWithSupportEmailAsync(ApiFactory target, HttpClient operatorClient)
    {
        var account = await AccountJourney.RegisterAsync(target, operatorClient, Ct);
        await PlatformOperators.GrantAsync(target.Services, account.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(operatorClient, "platform", Ct);
        using var current = await operatorClient.GetFromJsonAsync<JsonDocument>("/api/platform/settings", Ct);
        var settings = current!.RootElement;
        using var saved = await operatorClient.PutAsJsonAsync("/api/platform/settings", new
        {
            consumerSignup = settings.GetProperty("consumerSignup").GetString(),
            businessSignup = settings.GetProperty("businessSignup").GetString(),
            maxOwnedOrganizations = settings.GetProperty("maxOwnedOrganizations").GetInt32(),
            salesEmail = "ventas@example.test",
            supportEmail = "soporte.plataforma@example.test",
            version = settings.GetProperty("version").GetUInt32(),
            reason = "Correo de soporte para los avisos de presupuesto",
        }, Ct);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
    }

    /// <summary>Prende o apaga el Asistente de una organización como lo hace un operador desde Plataforma.</summary>
    private static async Task SetAssistantAsync(HttpClient operatorClient, Guid organizationId, bool enabled)
    {
        var path = $"/api/platform/tenants/{organizationId:D}/features";
        using var features = await operatorClient.GetFromJsonAsync<JsonDocument>(path, Ct);
        var version = features!.RootElement.EnumerateArray()
            .Single(row => row.GetProperty("key").GetString() == AssistantFeature.Key).GetProperty("version").GetUInt32();
        using var saved = await operatorClient.PutAsJsonAsync($"{path}/{AssistantFeature.Key}",
            new { enabled, source = "Manual", version, reason = "Prueba de los avisos de presupuesto" }, Ct);
        await SavedVersion.ReadAsync(saved, Ct);
    }

    private static async Task<Result> RetryAsync(IServiceProvider provider, Guid id)
    {
        using var scope = provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IAssistantBudgetAlertService>()
            .ConsumeAsync(new(AssistantBudgetRecheck.Alert, id), Ct);
    }
}
