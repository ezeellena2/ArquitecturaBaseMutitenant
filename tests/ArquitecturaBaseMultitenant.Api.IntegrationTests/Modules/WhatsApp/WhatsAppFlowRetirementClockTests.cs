using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// Los relojes de dos copias nunca coinciden del todo (trabajo 13). Una deja la fecha con el suyo y otra más atrasada toma la señal: todavía no
/// le toca, así que tiene que volver a su hora y no darse por hecha.
/// </summary>
public sealed class WhatsAppFlowRetirementClockTests
{
    private static readonly TimeSpan Ahead = TimeSpan.FromSeconds(40);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_copy_running_behind_the_one_that_marked_the_flow_waits_for_its_date()
    {
        await using var world = await FlowRetirementWorld.StartAsync(transport: false);
        var organization = await world.OrganizationAsync();
        var form = Guid.CreateVersion7();
        var flow = await world.FlowAsync(organization, form);
        await FlowRetirementWorld.ConsumeAsync(world.Host, new(organization.Id, WhatsAppFlowDeprecationSignal.Form, form));

        await using var behind = world.NewHost(configure: builder => Shift(builder, -TimeSpan.FromSeconds(10)));
        await FlowRetirementWorld.RunAsync(behind);
        await world.QuietAsync();
        Assert.Empty(world.Meta.Deprecations);

        await world.AdvanceAsync(TimeSpan.FromSeconds(45));
        await world.AssertRetiredOnceAsync(flow);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_last_reply_closed_by_a_copy_running_behind_wakes_the_flow_at_its_date(bool erased)
    {
        await using var world = await FlowRetirementWorld.StartAsync(transport: false);
        var organization = await world.OrganizationAsync();
        var form = Guid.CreateVersion7();
        var flow = await world.FlowAsync(organization, form);
        await world.ReplyAsync(organization, await world.SendAsync(organization, flow, TimeSpan.FromSeconds(30)), accountId: organization.OwnerId);

        // Una copia adelantada ya vio vencido el envío: el retiro espera solo esa respuesta, y no dejó nada agendado.
        await using var ahead = world.NewHost(transport: false, builder => Shift(builder, Ahead));
        await FlowRetirementWorld.ConsumeAsync(ahead, new(organization.Id, WhatsAppFlowDeprecationSignal.Form, form));
        await FlowRetirementWorld.ConsumeAsync(ahead, new(organization.Id, WhatsAppFlowDeprecationSignal.Due));
        await ForgetSignalsAsync(world);
        Assert.True((await world.ReadAsync(flow)).DeprecationNextCheckAtUtc > FlowRetirementWorld.UtcNow);

        if (erased)
        {
            await world.SaveAsync(null, (services, ct) =>
                services.GetRequiredService<WhatsAppContactRemover>().RemoveAccountAsync(organization.OwnerId, ct));
        }

        await WhatsAppAttentionJourney.ProcessInboundAsync(world.Host, Ct);

        await AssertTheNextCopyRetiresThemAsync(world, flow);
    }

    [Fact]
    public async Task What_did_not_fit_in_a_turn_also_waits_for_its_date()
    {
        await using var world = await FlowRetirementWorld.StartAsync(transport: false);
        var organization = await world.OrganizationAsync();
        var form = Guid.CreateVersion7();
        var flows = await world.FlowsAsync(organization, form, 22);
        await using var ahead = world.NewHost(transport: false, builder => Shift(builder, Ahead));
        await FlowRetirementWorld.ConsumeAsync(ahead, new(organization.Id, WhatsAppFlowDeprecationSignal.Form, form));
        await ForgetSignalsAsync(world);
        await FlowRetirementWorld.ConsumeAsync(ahead, new(organization.Id, WhatsAppFlowDeprecationSignal.Due));
        Assert.Equal(20, world.Meta.Deprecations.Count);

        await AssertTheNextCopyRetiresThemAsync(world, [.. flows]);
    }

    /// <summary>Las señales que quedaron son las de verdad: las toma por RabbitMQ una copia con el reloj en hora, atrasada para quien las dejó.</summary>
    private static async Task AssertTheNextCopyRetiresThemAsync(FlowRetirementWorld world, params WhatsAppFlowBinding[] flows)
    {
        await using var next = world.NewHost();
        await FlowRetirementWorld.RunAsync(next);
        // Primero llegan las que salen enseguida o a los pocos segundos, con la fecha todavía por delante.
        await world.AdvanceAsync(TimeSpan.FromSeconds(10));
        await world.AdvanceAsync(TimeSpan.FromSeconds(65));
        await world.AssertRetiredOnceAsync(flows);
    }

    /// <summary>Las señales que ya consumió una copia sin transporte.</summary>
    private static Task ForgetSignalsAsync(FlowRetirementWorld world) =>
        world.ExecuteAsync($"DELETE FROM dispatch.dispatch_events WHERE contract = '{FlowRetirementWorld.Contract}'");

    /// <summary>Le adelanta o le atrasa el reloj a esa copia.</summary>
    internal static void Shift(IWebHostBuilder builder, TimeSpan by) => builder.ConfigureTestServices(services =>
        services.Replace(ServiceDescriptor.Singleton<TimeProvider>(new ShiftedClock(by))));

    private sealed class ShiftedClock(TimeSpan by) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => System.GetUtcNow() + by;
    }
}
