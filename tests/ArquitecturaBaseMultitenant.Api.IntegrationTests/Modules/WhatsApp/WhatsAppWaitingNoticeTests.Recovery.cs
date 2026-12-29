using System.Data.Common;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// Lo que retoman el arranque de una copia y el cambio de un módulo: las esperas, su plazo y la fecha del Asistente, aunque se haya perdido
/// la cola, falle la primera lectura o la copia que toma la señal conserve otra habilitación en su caché.
/// </summary>
public sealed partial class WhatsAppWaitingNoticeTests
{
    [Fact]
    public async Task The_date_of_the_assistant_is_recovered_even_if_nobody_is_waiting_yet()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        await using var world = AssistantWorld(new WhatsAppAssistantTurnTests.FakeAgent(), isolated);
        var desk = await world.OrganizationAsync(Ct);
        await WhatsAppAssistantTurnTests.EnableAssistantAsync(world.Host.Services, desk.TenantId);
        await SetCustomersAttentionAsync(world, desk, WhatsAppAttentionMode.Assistant);
        var team = await desk.TeamAsync(10, Ct);
        await ChangeAssistantAsync(world, desk, enabled: true, DateOnly.FromDateTime(world.Now.UtcDateTime).AddDays(1));
        await world.DeliverAsync(Ct);
        var date = Assert.Single(AssistantDates());
        world.LoseQueue();

        await RecoverAsync(world);
        await world.DeliverAsync(Ct);
        Assert.Equal([date], AssistantDates());

        // El que entra después lo atiende el Asistente y no deja señal: lo despierta la fecha recuperada.
        await desk.RouteToTeamAsync(team, minutesAgo: 0, Ct);
        Assert.Equal([date], AssistantDates());
        await world.AdvanceAsync(TimeSpan.FromDays(3), Ct);
        Assert.Equal($"Tenés 1 chat esperando en {team.Name}", Assert.Single(await desk.EmailsAsync(Ct)).Subject);

        DateTime[] AssistantDates() => [.. world.Pending.Select(signal => signal.Message).OfType<CheckWhatsAppWaitingNotices>()
            .Where(signal => signal.TenantId == desk.TenantId).Select(signal => signal.AssistantExpiryUtc).OfType<DateTime>()];
    }

    [Fact]
    public async Task A_failed_first_read_at_startup_keeps_the_look_an_hour_later_and_the_one_of_the_platform()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        var cut = new CutDiscovery();
        await using var world = new WaitingNoticeWorld(isolated, configure: cut.Install);
        var desk = await world.OrganizationAsync(Ct);
        var platform = await world.PlatformAsync(Ct);
        await desk.WaitAsync(await desk.TeamAsync(10, Ct), minutesAgo: 15, Ct);
        await platform.WaitAsync(await platform.TeamAsync(10, Ct), minutesAgo: 15, Ct);
        world.LoseQueue();

        cut.Arm();
        await Assert.ThrowsAsync<ExpectedCommitFailure>(() => RecoverAsync(world));
        await world.DeliverAsync(Ct);
        Assert.Single(await platform.EmailsAsync(Ct));
        Assert.Empty(await desk.EmailsAsync(Ct));

        await world.AdvanceAsync(TimeSpan.FromMinutes(61), Ct);
        Assert.Single(await desk.EmailsAsync(Ct));
        Assert.Single(await platform.EmailsAsync(Ct));
    }

    /// <summary>
    /// La copia que arranca sigue desde la última organización que leyó, así que también llega a la de la segunda página. La que tiene la fecha
    /// del Asistente y WhatsApp apagado no entra: al prenderlo se agenda.
    /// </summary>
    [Fact]
    public async Task A_starting_copy_reaches_every_organization_from_page_to_page()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        await using var world = new WaitingNoticeWorld(isolated);
        var organizations = await StageOrganizationsAsync(world, WhatsAppWaitingNoticeTriggerService.PageSize + 1, "assistant", WhatsAppFeature.Key);
        await StageOrganizationsAsync(world, 1, "assistant");

        await RecoverAsync(world);

        Assert.Equal(organizations.Order(), CheckedOrganizations(world).Order());
    }

    /// <summary>
    /// Con WhatsApp apagado las señales llegan y no avisan. Al prenderlo, lo vencido sale enseguida y lo demás a su hora, aunque la copia que
    /// toma la señal todavía lo tenga apagado en su caché.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Turning_whatsapp_on_sends_each_team_its_notice_at_its_own_time(bool staleCopy)
    {
        await using var world = new WaitingNoticeWorld(factory);
        var desk = await world.OrganizationAsync(Ct);
        var overdue = await desk.TeamAsync(10, Ct);
        var upcoming = await desk.TeamAsync(10, Ct);
        await desk.WaitAsync(overdue, minutesAgo: 15, Ct);
        await desk.WaitAsync(upcoming, minutesAgo: 3, Ct);
        world.FreezeClock();
        await ChangeModuleAsync(world, desk, WhatsAppFeature.Key, enabled: false);
        await world.DeliverAsync(Ct);
        Assert.Empty(await desk.EmailsAsync(Ct));

        // Las señales de antes no cuentan: lo que sale de acá en más lo agenda prenderlo.
        world.LoseQueue();
        await using var copy = staleCopy ? WithWhatsAppOffInItsCache(world) : null;
        await ChangeModuleAsync(world, desk, WhatsAppFeature.Key, enabled: true);
        await world.DeliverAsync(Ct, copy);
        Assert.Equal([$"Tenés 1 chat esperando en {overdue.Name}"], await SubjectsAsync());

        await world.AdvanceAsync(TimeSpan.FromMinutes(6), Ct, copy);
        Assert.Single(await SubjectsAsync());
        await world.AdvanceAsync(TimeSpan.FromMinutes(2), Ct, copy);
        Assert.Equal([$"Tenés 1 chat esperando en {overdue.Name}", $"Tenés 1 chat esperando en {upcoming.Name}"], await SubjectsAsync());

        async Task<string[]> SubjectsAsync() => [.. (await desk.EmailsAsync(Ct)).Select(email => email.Subject)];
    }

    [Fact]
    public async Task Turning_the_assistant_on_with_the_notice_sent_lets_its_next_handoff_notify()
    {
        await using var world = AssistantWorld(new WhatsAppAssistantTurnTests.FakeAgent { HandsOff = true });
        var desk = await world.OrganizationAsync(Ct);
        await WhatsAppAssistantTurnTests.EnableAssistantAsync(world.Host.Services, desk.TenantId);
        await SetCustomersAttentionAsync(world, desk, WhatsAppAttentionMode.Assistant);
        var team = await desk.TeamAsync(10, Ct);
        var chat = await desk.RouteToTeamAsync(team, minutesAgo: 15, Ct);
        await ChangeAssistantAsync(world, desk, enabled: false);
        await world.DeliverAsync(Ct);
        Assert.Single(await desk.EmailsAsync(Ct));
        Assert.True(await desk.IsMarkedAsync(team, Ct));

        // El Asistente vuelve a atenderlo: nadie espera a una persona, y el período termina aunque el chat siga sin respuesta.
        await ChangeAssistantAsync(world, desk, enabled: true);
        await world.DeliverAsync(Ct);
        Assert.False(await desk.IsMarkedAsync(team, Ct));

        await HandOverAsync(world, desk, await ChatAsync(desk, chat));
        await world.AdvanceAsync(TimeSpan.FromMinutes(11), Ct);
        Assert.Equal(2, (await desk.EmailsAsync(Ct)).Count);
        Assert.True(await desk.IsMarkedAsync(team, Ct));
    }

    /// <summary>Las organizaciones que ya tienen su señal para revisar, una vez por cada una.</summary>
    private static IEnumerable<Guid> CheckedOrganizations(WaitingNoticeWorld world) => world.Pending.Select(signal => signal.Message)
        .OfType<CheckWhatsAppWaitingNotices>().Select(signal => signal.TenantId).OfType<Guid>();

    /// <summary>Organizaciones activas guardadas de una vez, con esos módulos prendidos hasta mañana.</summary>
    private static async Task<IReadOnlyList<Guid>> StageOrganizationsAsync(WaitingNoticeWorld world, int count, params string[] modules)
    {
        await using var scope = world.Host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var nowUtc = world.Now.UtcDateTime;
        var ids = new List<Guid>();
        Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            for (var number = 1; number <= count; number++)
            {
                var organization = Tenant.CreateBusiness($"Organización {number:000} {Guid.NewGuid():N}"[..40], requiresApproval: false);
                Assert.True(organization.Activate().IsSuccess);
                db.Add(organization);
                ids.Add(organization.Id);
                if (modules.Length == 0) continue;
                db.AddRange(modules.Select(module =>
                    TenantFeature.Create(organization.Id, module, true, TenantFeatureSource.Trial, nowUtc.AddDays(1)).Value));
                services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty,
                    organization.Id, "Prueba de los avisos de espera", nowUtc));
            }

            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        return ids;
    }

    /// <summary>Lo que corre cada copia al arrancar, solo con los avisos de espera.</summary>
    private static async Task RecoverAsync(WaitingNoticeWorld world)
    {
        await using var scope = world.Host.Services.CreateAsyncScope();
        var participant = Assert.Single(scope.ServiceProvider.GetServices<IBackgroundSafetyNetParticipant>()
            .OfType<WhatsAppWaitingNoticeSafetyNetParticipant>());
        await participant.RunAsync(world.Now.UtcDateTime, Ct);
    }

    /// <summary>Otra copia con la misma cola y la misma base, que todavía no se enteró de que el módulo volvió.</summary>
    private static WebApplicationFactory<Program> WithWhatsAppOffInItsCache(WaitingNoticeWorld world) => world.Host.WithWebHostBuilder(builder =>
        builder.ConfigureTestServices(services => services.Replace(ServiceDescriptor.Singleton<ITenantFeatureCache>(new NoFeatures()))));

    private sealed class NoFeatures : ITenantFeatureCache
    {
        public Task<IReadOnlyList<TenantFeatureRow>> ListAsync(Guid tenantId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<TenantFeatureRow>>([]);
    }

    /// <summary>La base corta una vez la lectura que descubre qué organizaciones hay que recuperar.</summary>
    private sealed class CutDiscovery : DbCommandInterceptor
    {
        private int _armed;

        public void Arm() => Interlocked.Exchange(ref _armed, 1);

        public void Install(IWebHostBuilder builder) => builder.ConfigureTestServices(services =>
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(this)));

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default) =>
            command.CommandText.Contains("list_whatsapp_organizations_with_open_waits", StringComparison.Ordinal)
                && Interlocked.Exchange(ref _armed, 0) == 1
                ? throw new ExpectedCommitFailure()
                : ValueTask.FromResult(result);
    }
}
