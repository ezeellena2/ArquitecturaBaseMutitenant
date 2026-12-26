using System.Collections.Concurrent;
using System.Data.Common;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// Las difusiones descubren las organizaciones con trabajo vencido. «Chats esperando» solo descubre al recuperar,
/// después entra en cada organización por la señal del plazo de su equipo.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppMinuteJobsDiscoveryTests
{
    private static readonly DateTimeOffset Start = new(2046, 5, 20, 12, 0, 0, TimeSpan.Zero);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Fifty_organizations_with_nothing_due_do_zero_tenant_entries_and_later_due_items_run_only_where_needed()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();

        var clock = new FakeTimeProvider(Start);
        var templates = new FakeTemplates();
        var probe = new DiscoverySqlProbe(clock);

        await using var world = new WaitingNoticeWorld(isolated, Host(isolated, clock, probe, templates), clock: clock);
        var host = world.Host;

        using var _ = host.CreateClient();

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var organizations = new SeededOrg[50];
        for (var i = 0; i < organizations.Length; i++)
        {
            organizations[i] = await SeedOrganizationAsync(isolated, host, i, nowUtc);
        }

        await CheckKeyRingAsync(host);

        // Una copia anterior dejó 50 esperas futuras. La recuperación las agenda una sola vez.
        await SetChatWaitingSinceAsync(host, organizations[10], nowUtc.AddMinutes(-9));
        await SetChatWaitingSinceAsync(host, organizations[11], nowUtc.AddMinutes(-8));
        await SetChatWaitingSinceAsync(host, organizations[12], nowUtc.AddMinutes(-8).AddSeconds(20));
        await RecoverWaitsAsync(world);
        Assert.Equal(organizations.Select(org => org.TeamId).Order(),
            world.Pending.Select(signal => signal.Message).OfType<CheckWhatsAppWaitingNotices>().Select(signal => signal.TeamId!.Value).Order());

        // 1) Nada vencido: cero consultas del aviso de espera y una sola de difusiones.
        probe.Arm();
        clock.Advance(TimeSpan.FromSeconds(30));
        await world.DeliverAsync(Ct);
        var waitingIdle = probe.Disarm();
        Assert.Empty(waitingIdle.EnteredTenants);
        Assert.Empty(waitingIdle.Commands);

        probe.Arm();
        await RunJobAsync<WhatsAppBroadcastJob>(host);
        var broadcastIdle = probe.Disarm();
        Assert.Empty(broadcastIdle.EnteredTenants);
        Assert.Contains("list_whatsapp_organizations_with_broadcast_work", Assert.Single(broadcastIdle.Commands), StringComparison.Ordinal);

        // 2) Algo vencido en una sola organización por trabajo: entra únicamente a esa y ejecuta su efecto.
        clock.Advance(TimeSpan.FromSeconds(35));
        await SetBroadcastScheduledAtAsync(host, organizations[20], nowUtc.AddMinutes(-1));

        probe.Arm();
        await world.DeliverAsync(Ct);
        var waitingSingle = probe.Disarm();
        Assert.Equal([organizations[10].TenantId], waitingSingle.EnteredTenants);
        Assert.True(await HasTeamNoticeAsync(host, organizations[10]));

        probe.Arm();
        await RunJobAsync<WhatsAppBroadcastJob>(host);
        var broadcastSingle = probe.Disarm();
        Assert.Equal([organizations[20].TenantId], broadcastSingle.EnteredTenants);
        await AssertQueuedAsync(host, organizations[20]);

        // 3) Dos equipos a 20 segundos de distancia: cada uno espera su propio vencimiento.
        clock.Advance(TimeSpan.FromMinutes(1));
        probe.Arm();
        await world.DeliverAsync(Ct);
        var waitingRaceFirst = probe.Disarm();
        Assert.Equal([organizations[11].TenantId], waitingRaceFirst.EnteredTenants);
        Assert.True(await HasTeamNoticeAsync(host, organizations[11]));
        Assert.False(await HasTeamNoticeAsync(host, organizations[12]));

        probe.Arm();
        clock.Advance(TimeSpan.FromSeconds(20));
        await world.DeliverAsync(Ct);
        var waitingRaceSecond = probe.Disarm();
        Assert.Equal([organizations[12].TenantId], waitingRaceSecond.EnteredTenants);
        Assert.True(await HasTeamNoticeAsync(host, organizations[12]));

        // La difusión que vence después de la consulta queda para la vuelta siguiente.
        var baseUtc = clock.GetUtcNow().UtcDateTime;
        await SetBroadcastScheduledAtAsync(host, organizations[21], baseUtc.AddSeconds(-5));
        await SetBroadcastScheduledAtAsync(host, organizations[22], baseUtc.AddSeconds(20));
        probe.ArmAdvanceAfterDiscovery("list_whatsapp_organizations_with_broadcast_work", TimeSpan.FromSeconds(30));
        await RunJobAsync<WhatsAppBroadcastJob>(host);
        var broadcastRaceFirst = probe.Disarm();
        Assert.Equal([organizations[21].TenantId], broadcastRaceFirst.EnteredTenants);
        Assert.Equal(WhatsAppBroadcastStatus.Scheduled, await ReadBroadcastStatusAsync(host, organizations[22]));

        probe.Arm();
        await RunJobAsync<WhatsAppBroadcastJob>(host);
        var broadcastRaceSecond = probe.Disarm();
        Assert.Equal([organizations[22].TenantId], broadcastRaceSecond.EnteredTenants);
        await AssertQueuedAsync(host, organizations[22]);
    }

    /// <summary>
    /// «Chats esperando» cuenta solo a quien espera a una persona, en organizaciones activas: lo que contesta el asistente no, salvo que
    /// su módulo esté apagado. También entra a borrar la marca de un equipo que ya no avisa.
    /// </summary>
    [Fact]
    public async Task Recovery_checks_open_waits_and_old_marks_but_only_notifies_active_organizations_waiting_for_a_person()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        var clock = new FakeTimeProvider(Start);
        var probe = new DiscoverySqlProbe(clock);
        await using var world = new WaitingNoticeWorld(isolated, Host(isolated, clock, probe), clock: clock);
        var host = world.Host;
        using var _ = host.CreateClient();
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var organizations = new SeededOrg[5];
        for (var i = 0; i < organizations.Length; i++)
        {
            organizations[i] = await SeedOrganizationAsync(isolated, host, i, nowUtc);
            await SetChatWaitingSinceAsync(host, organizations[i], nowUtc.AddMinutes(-15));
        }

        var (waiting, suspended, attended, unattended, silent) =
            (organizations[0], organizations[1], organizations[2], organizations[3], organizations[4]);
        await ChangeOrganizationAsync(host, suspended, organization => organization.Suspend());
        await WhatsAppAssistantTurnTests.EnableAssistantAsync(host.Services, attended.TenantId);
        await SqlAsync(host, attended, $"""UPDATE tenant."WhatsAppChats" SET "AttentionMode" = 'Assistant' WHERE "Id" = {attended.ChatId}""");
        await SqlAsync(host, unattended, $"""UPDATE tenant."WhatsAppChats" SET "AttentionMode" = 'Assistant' WHERE "Id" = {unattended.ChatId}""");
        await SqlAsync(host, silent, $"""UPDATE tenant."WhatsAppTeams" SET "NotifyAfterMinutes" = NULL WHERE "Id" = {silent.TeamId}""");
        await SqlAsync(host, silent, $"""
            INSERT INTO tenant."WhatsAppTeamNotices" ("TenantId", "Id", "TeamId", "SentAtUtc")
            VALUES ({silent.TenantId}, {Guid.CreateVersion7()}, {silent.TeamId}, {nowUtc})
            """);
        await CheckKeyRingAsync(host);

        probe.Arm();
        await RecoverWaitsAsync(world);
        Assert.Equal(organizations.Select(org => org.TenantId).Order(), probe.Disarm().EnteredTenants.Order());
        Assert.True(await HasTeamNoticeAsync(host, waiting));
        Assert.True(await HasTeamNoticeAsync(host, unattended));
        Assert.False(await HasTeamNoticeAsync(host, silent));
        Assert.False(await HasTeamNoticeAsync(host, suspended));
        Assert.False(await HasTeamNoticeAsync(host, attended));

        // La reactivación retoma solo esa organización sin esperar la segunda recuperación.
        await ChangeOrganizationAsync(host, suspended, organization => organization.Activate());
        probe.Arm();
        await world.DeliverAsync(Ct);
        Assert.Equal([suspended.TenantId], probe.Disarm().EnteredTenants);
        Assert.True(await HasTeamNoticeAsync(host, suspended));
    }

    private static async Task RecoverWaitsAsync(WaitingNoticeWorld world)
    {
        world.LoseQueue();
        await using var scope = world.Host.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IWhatsAppWaitingNoticeTriggerService>();
        Assert.True((await service.RequestRecoveryAsync(Ct)).IsSuccess);
        await world.DeliverAsync(Ct);
    }

    private static WebApplicationFactory<Program> Host(ApiFactory isolated, FakeTimeProvider clock, DiscoverySqlProbe probe,
        FakeTemplates? templates = null) => WhatsAppAttentionJourney.Host(
            isolated,
            new FakeGraph(),
            settings: new Dictionary<string, string>
            {
                ["WhatsApp:ProcessInboundInBackground"] = "true",
            },
            templates: templates)
        .WithFakeCloud()
        .WithWebHostBuilder(builder =>
        {
            // La sonda mira un trabajo por vez: las señales que deja cada uno quedan guardadas y nadie las consume mientras corre otro.
            builder.UseSetting("FileDispatch:Enabled", "false");
            builder.ConfigureTestServices(services =>
            {
                foreach (var hosted in services.Where(descriptor =>
                    descriptor.ServiceType == typeof(Microsoft.Extensions.Hosting.IHostedService)
                    && descriptor.ImplementationType?.FullName?.StartsWith("Hangfire.", StringComparison.Ordinal) == true).ToArray())
                {
                    services.Remove(hosted);
                }

                services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock));
                services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(probe));
            });
        });

    /// <summary>
    /// El anillo de claves se comprueba una vez por proceso, con el primer trabajo que lo pide: se comprueba antes, para que la sonda
    /// cuente solo lo de cada trabajo.
    /// </summary>
    private static async Task CheckKeyRingAsync(WebApplicationFactory<Program> host)
    {
        foreach (var keyRing in host.Services.GetServices<IKeyRingReadiness>())
        {
            Assert.True(await keyRing.MatchesAsync(Ct));
        }
    }

    private static async Task ChangeOrganizationAsync(WebApplicationFactory<Program> host, SeededOrg org, Func<Tenant, Result> change)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            change((await services.GetRequiredService<ITenantRepository>().GetByIdAsync(org.TenantId, ct))!), CommitPolicy.OnSuccess, Ct)).IsSuccess);
    }

    private static async Task SqlAsync(WebApplicationFactory<Program> host, SeededOrg org, FormattableString sql)
    {
        await using var scope = host.Services.CreateAsyncScope();
        using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(org.TenantId);
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.ExecuteSqlAsync(sql, Ct));
    }

    private static async Task RunJobAsync<TJob>(WebApplicationFactory<Program> host) where TJob : Infrastructure.Scheduling.IScheduledJob
    {
        await using var scope = host.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<TJob>().RunAsync(Ct);
    }

    private static async Task<SeededOrg> SeedOrganizationAsync(
        ApiFactory factory,
        WebApplicationFactory<Program> host,
        int index,
        DateTime nowUtc)
    {
        Guid ownerId = Guid.Empty;
        var email = Email.Create($"wa-disc-{index:D2}-{Guid.NewGuid().ToString("N")[..6]}@example.test").Value;
        await WhatsAppPrivacyFixture.TransactionAsync(host.Services, async (services, ct) =>
        {
            var user = await services.GetRequiredService<IUserRepository>()
                .CreateAsync($"Dueña {index:D2}", "es-AR", "America/Argentina/Buenos_Aires", ct);
            ownerId = user.Id;
            // Con su correo: sin nadie a quien escribirle, el aviso de espera no se marca.
            var method = LoginMethod.CreateEmail(ownerId, email);
            method.Verify(nowUtc);
            services.GetRequiredService<ILoginMethodRepository>().Add(method);
            await services.GetRequiredService<IUserRepository>().SetPrimaryEmailAsync(ownerId, email, ct);
        }, Ct);

        var owner = new AccountJourney(ownerId, email);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, $"WA Minuto {index:D2}", Ct);

        var phoneId = WhatsAppAttentionJourney.NewNumberId();
        var wabaId = "waba-" + phoneId;
        var channel = WhatsAppChannel.Connect(
            tenantId,
            null,
            phoneId,
            wabaId,
            PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value,
            $"Org {index:D2}",
            false,
            true,
            WhatsAppChannelSource.Signup,
            "America/Argentina/Buenos_Aires",
            nowUtc.AddDays(-1));

        var templateName = $"promo_min_{index:D2}";
        var templateState = WhatsAppTemplateState.CreateIssued(wabaId, templateName, "es-AR", WhatsAppTemplateCategory.Marketing, nowUtc.AddDays(-1));
        templateState.Apply("tpl-" + index, WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Marketing, null, nowUtc.AddDays(-1));

        await WhatsAppPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
        {
            channel.ProtectSecrets(services.GetRequiredService<IWhatsAppTokenProtector>().Protect(channel.Id, "token-" + index), null);
            services.GetRequiredService<ITenantFeatureRepository>().Add(
                TenantFeature.Create(tenantId, WhatsAppFeature.Key, true, TenantFeatureSource.Manual, null).Value);
            services.GetRequiredService<ISecurityEventRepository>().Add(
                SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty, tenantId, "Enable WhatsApp", nowUtc.AddDays(-1)));
            services.GetRequiredService<ApplicationDbContext>().AddRange(channel, templateState);
            return Task.CompletedTask;
        }, Ct);

        Guid teamId = Guid.Empty;
        Guid chatId = Guid.Empty;
        Guid broadcastId = Guid.Empty;

        await using (var scope = host.Services.CreateAsyncScope())
        {
            using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var memberId = await db.Members.AsNoTracking()
                    .Where(member => member.TenantId == tenantId && member.UserId == ownerId)
                    .Select(member => member.Id)
                    .SingleAsync(ct);

                var team = WhatsAppTeam.Create($"Ventas {index:D2}", WhatsAppInbox.Customers, 10, [memberId]);
                var phone = PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value;
                var customer = WhatsAppCustomer.Create(phone, nowUtc.AddHours(-1));
                customer.ChangeConsent(WhatsAppConsent.Accepted, WhatsAppConsentSource.Import, nowUtc.AddHours(-1));

                var chat = WhatsAppChat.ForCustomer(channel.Id, phone, customer.Id, nowUtc.AddMinutes(-3));
                chat.RecordInbound(nowUtc.AddMinutes(-3), "Consulta futura");
                chat.RouteToTeam(team.Id);

                var template = WhatsAppTemplate.Create(templateName, "es-AR", WhatsAppTemplateCategory.Marketing, "Promo {{1}}",
                    [new WhatsAppTemplateVariable("Descuento", "10%")]);
                var broadcast = WhatsAppBroadcast.Create(
                    $"Difusión {index:D2}",
                    template.Id,
                    template.Name,
                    ["10%"],
                    WhatsAppAudienceKind.AllAccepting,
                    null,
                    nowUtc.AddMinutes(30),
                    1,
                    new Money(10m, CurrencyCode.Create("ARS").Value));
                var recipient = WhatsAppBroadcastRecipient.Create(broadcast.Id, customer.Id, phone, nowUtc);

                teamId = team.Id;
                chatId = chat.Id;
                broadcastId = broadcast.Id;

                db.AddRange(team, customer, chat, template, broadcast, recipient);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }

        return new SeededOrg(tenantId, teamId, chatId, broadcastId);
    }

    private static async Task SetChatWaitingSinceAsync(WebApplicationFactory<Program> host, SeededOrg org, DateTime waitingSinceUtc)
    {
        await using var scope = host.Services.CreateAsyncScope();
        using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(org.TenantId);
        await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.ExecuteSqlAsync($"""
            UPDATE tenant."WhatsAppChats" SET "WaitingSinceUtc" = {waitingSinceUtc} WHERE "Id" = {org.ChatId}
            """, Ct);
    }

    private static async Task SetBroadcastScheduledAtAsync(WebApplicationFactory<Program> host, SeededOrg org, DateTime scheduledAtUtc)
    {
        await using var scope = host.Services.CreateAsyncScope();
        using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(org.TenantId);
        await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.ExecuteSqlAsync($"""
            UPDATE tenant."WhatsAppBroadcasts" SET "ScheduledAtUtc" = {scheduledAtUtc} WHERE "Id" = {org.BroadcastId}
            """, Ct);
    }

    private static async Task<bool> HasTeamNoticeAsync(WebApplicationFactory<Program> host, SeededOrg org)
    {
        await using var scope = host.Services.CreateAsyncScope();
        using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(org.TenantId);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppTeamNotice>()
            .AsNoTracking()
            .AnyAsync(notice => notice.TeamId == org.TeamId, Ct);
    }

    private static async Task AssertQueuedAsync(WebApplicationFactory<Program> host, SeededOrg org)
    {
        Assert.Equal(WhatsAppBroadcastStatus.Sending, await ReadBroadcastStatusAsync(host, org));
        await using var scope = host.Services.CreateAsyncScope();
        using var entered = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(org.TenantId);
        var recipient = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .Set<WhatsAppBroadcastRecipient>().AsNoTracking().SingleAsync(row => row.BroadcastId == org.BroadcastId, Ct);
        Assert.Equal(WhatsAppRecipientStatus.Queued, recipient.Status);
        Assert.NotNull(recipient.OutboxMessageId);
        Assert.Null(recipient.SentAtUtc);
    }

    private static async Task<WhatsAppBroadcastStatus> ReadBroadcastStatusAsync(WebApplicationFactory<Program> host, SeededOrg org)
    {
        await using var scope = host.Services.CreateAsyncScope();
        using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(org.TenantId);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppBroadcast>()
            .AsNoTracking()
            .Where(broadcast => broadcast.Id == org.BroadcastId)
            .Select(broadcast => broadcast.Status)
            .SingleAsync(Ct);
    }

    private sealed record SeededOrg(Guid TenantId, Guid TeamId, Guid ChatId, Guid BroadcastId);

    private sealed record ProbeSnapshot(string[] Commands, Guid[] EnteredTenants);

    private sealed class DiscoverySqlProbe(FakeTimeProvider clock) : DbCommandInterceptor
    {
        private readonly ConcurrentQueue<string> commands = new();
        private readonly ConcurrentQueue<Guid> enteredTenants = new();
        private volatile bool armed;
        private string? advanceMatch;
        private TimeSpan advanceBy;

        public void Arm()
        {
            while (commands.TryDequeue(out _)) { }
            while (enteredTenants.TryDequeue(out _)) { }
            advanceMatch = null;
            advanceBy = TimeSpan.Zero;
            armed = true;
        }

        public void ArmAdvanceAfterDiscovery(string functionName, TimeSpan delta)
        {
            Arm();
            advanceMatch = functionName;
            advanceBy = delta;
        }

        public ProbeSnapshot Disarm()
        {
            armed = false;
            advanceMatch = null;
            return new([.. commands], [.. enteredTenants.Distinct()]);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Record(command);
            return ValueTask.FromResult(result);
        }

        public override ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            if (armed && advanceMatch is { } match && command.CommandText.Contains(match, StringComparison.Ordinal))
            {
                advanceMatch = null;
                clock.Advance(advanceBy);
            }

            return ValueTask.FromResult(result);
        }

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result,
            CancellationToken cancellationToken = default)
        {
            Record(command);
            return ValueTask.FromResult(result);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            Record(command);
            return ValueTask.FromResult(result);
        }

        private void Record(DbCommand command)
        {
            if (!armed) return;
            var sql = command.CommandText;
            if (sql.Contains("set_config('app.tenant_id'", StringComparison.Ordinal))
            {
                foreach (DbParameter parameter in command.Parameters)
                {
                    if (parameter.Value is string text && Guid.TryParse(text, out var tenantId))
                    {
                        enteredTenants.Enqueue(tenantId);
                    }
                }

                return;
            }

            commands.Enqueue(sql);
        }
    }
}
