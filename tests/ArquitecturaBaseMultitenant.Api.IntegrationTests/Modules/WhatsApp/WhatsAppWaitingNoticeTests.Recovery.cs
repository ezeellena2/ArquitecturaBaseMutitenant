using System.Data.Common;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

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
        await desk.WaitAsync(team, minutesAgo: 0, Ct);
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

    /// <summary>Lo que corre cada copia al arrancar, solo con los avisos de espera.</summary>
    private static async Task RecoverAsync(WaitingNoticeWorld world)
    {
        await using var scope = world.Host.Services.CreateAsyncScope();
        var participant = Assert.Single(scope.ServiceProvider.GetServices<IBackgroundSafetyNetParticipant>()
            .OfType<WhatsAppWaitingNoticeSafetyNetParticipant>());
        await participant.RunAsync(world.Now.UtcDateTime, Ct);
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
