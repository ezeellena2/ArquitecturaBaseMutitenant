using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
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

    /// <summary>Lo que corre cada copia al arrancar, solo con los avisos de espera.</summary>
    private static async Task RecoverAsync(WaitingNoticeWorld world)
    {
        await using var scope = world.Host.Services.CreateAsyncScope();
        var participant = Assert.Single(scope.ServiceProvider.GetServices<IBackgroundSafetyNetParticipant>()
            .OfType<WhatsAppWaitingNoticeSafetyNetParticipant>());
        await participant.RunAsync(world.Now.UtcDateTime, Ct);
    }
}
