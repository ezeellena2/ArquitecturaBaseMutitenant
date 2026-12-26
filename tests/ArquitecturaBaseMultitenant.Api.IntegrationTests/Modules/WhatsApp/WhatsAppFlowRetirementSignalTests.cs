using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// El retiro de los Flows sin ningún trabajo por reloj (trabajo 13): lo que queda por hacer lo retoma una señal que dejó la misma
/// transacción. Meta recibe un solo pedido por Flow, y nunca mientras alguien todavía lo puede contestar.
/// </summary>
public sealed class WhatsAppFlowRetirementSignalTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_form_change_retires_only_its_unused_versions_and_leaves_the_one_in_use_without_a_date()
    {
        await using var world = await FlowRetirementWorld.StartAsync();
        var organization = await world.OrganizationAsync();
        Guid changed = Guid.CreateVersion7(), other = Guid.CreateVersion7();
        var replaced = await world.FlowAsync(organization, changed);
        var active = await world.FlowAsync(organization, changed, retired: false);
        var untouched = await world.FlowAsync(organization, other);

        await world.ChangeFormAsync(organization, changed);

        await world.AssertRetiredOnceAsync(replaced);
        var inUse = await world.ReadAsync(active);
        Assert.Equal((null, null), (inUse.DeprecationState, inUse.DeprecationNextCheckAtUtc));
        // El otro formulario no cambió: lo suyo lo mira su propia señal.
        Assert.Null((await world.ReadAsync(untouched)).DeprecationState);
        Assert.Equal(0, world.AskedFor(active) + world.AskedFor(untouched));
    }

    [Fact]
    public async Task A_version_with_open_sends_waits_for_its_own_signal_at_the_last_expiry_and_nothing_is_left_behind()
    {
        await using var world = await FlowRetirementWorld.StartAsync();
        var organization = await world.OrganizationAsync();
        var form = Guid.CreateVersion7();
        var flow = await world.FlowAsync(organization, form);
        await world.SendAsync(organization, flow, TimeSpan.FromMinutes(20));
        var last = await world.SendAsync(organization, flow, TimeSpan.FromHours(3));

        await world.ChangeFormAsync(organization, form);

        await world.AssertWaitsUntilAsync(flow, last.ExpiresAtUtc);
        Assert.Single(await world.SignalsAsync());

        // Un minuto antes todavía se puede contestar.
        await world.AdvanceAsync(TimeSpan.FromHours(3) - TimeSpan.FromMinutes(1));
        await world.QuietAsync();
        Assert.Empty(world.Meta.Deprecations);

        await world.AdvanceAsync(TimeSpan.FromMinutes(2));
        await world.AssertRetiredOnceAsync(flow);

        // Queda la que cuidaba el turno mientras se le pedía a Meta: no encuentra nada, y con ella se termina.
        await world.AdvanceAsync(TimeSpan.FromMinutes(6));
        await world.QuietAsync();
        Assert.Equal(1, world.AskedFor(flow));
        Assert.Empty(await world.SignalsAsync());
    }

    [Fact]
    public async Task Each_rejection_leaves_the_signal_of_its_wait_and_the_fourth_leaves_none()
    {
        await using var world = await FlowRetirementWorld.StartAsync();
        var organization = await world.OrganizationAsync();
        var form = Guid.CreateVersion7();
        var flow = await world.FlowAsync(organization, form);
        world.Meta.DeprecateOutcome = WhatsAppFlowDeprecationOutcome.Rejected;

        await world.ChangeFormAsync(organization, form);

        foreach (var (attempt, minutes) in new[] { (1, 5), (2, 15), (3, 30) })
        {
            Assert.True(await FlowRetirementWorld.TryUntilAsync(async () => (await world.ReadAsync(flow)).DeprecationFailureCount == attempt),
                $"Attempt {attempt} never happened.");
            await world.QuietAsync();
            Assert.Equal(attempt, world.AskedFor(flow));
            var next = Assert.NotNull((await world.ReadAsync(flow)).DeprecationNextCheckAtUtc);
            Assert.InRange(next, FlowRetirementWorld.UtcNow.AddMinutes(minutes - 1), FlowRetirementWorld.UtcNow.AddMinutes(minutes));
            await world.AdvanceAsync(TimeSpan.FromMinutes(minutes));
        }

        Assert.True(await FlowRetirementWorld.TryUntilAsync(async () =>
            (await world.ReadAsync(flow)).DeprecationState == WhatsAppFlowDeprecationState.NeedsAttention));
        await world.AdvanceAsync(TimeSpan.FromDays(1));
        await world.QuietAsync();
        Assert.Equal(4, world.AskedFor(flow));
        Assert.Empty(await world.SignalsAsync());
    }

    [Fact]
    public async Task What_was_left_in_doubt_is_consulted_by_its_own_signal_without_asking_again()
    {
        await using var world = await FlowRetirementWorld.StartAsync();
        var organization = await world.OrganizationAsync();
        var form = Guid.CreateVersion7();
        var flow = await world.FlowAsync(organization, form);
        world.Meta.DeprecateOutcome = WhatsAppFlowDeprecationOutcome.Uncertain;
        world.Meta.CheckResult = WhatsAppFlowDeprecationCheck.Uncertain;

        await world.ChangeFormAsync(organization, form);
        await InDoubtAsync(checks: 0);
        await world.AdvanceAsync(TimeSpan.FromMinutes(6));
        await InDoubtAsync(checks: 1);

        world.Meta.CheckResult = WhatsAppFlowDeprecationCheck.Deprecated;
        await world.AdvanceAsync(TimeSpan.FromMinutes(11));

        // El primer pedido sí había salido: se retiró, y Meta lo recibió una sola vez.
        await world.AssertRetiredOnceAsync(flow);
        Assert.Equal(2, world.Meta.Checks.Count);

        async Task InDoubtAsync(int checks)
        {
            Assert.True(await FlowRetirementWorld.TryUntilAsync(async () => world.Meta.Checks.Count == checks
                && await world.ReadAsync(flow) is { DeprecationState: WhatsAppFlowDeprecationState.Uncertain, DeprecationInFlight: false }));
            await world.QuietAsync();
            Assert.Equal((1, checks), (world.AskedFor(flow), world.Meta.Checks.Count));
        }
    }

    [Fact]
    public async Task A_reply_closed_while_someone_else_can_still_answer_leaves_no_signal_of_its_own()
    {
        await using var world = await FlowRetirementWorld.StartAsync();
        var organization = await world.OrganizationAsync();
        var form = Guid.CreateVersion7();
        var flow = await world.FlowAsync(organization, form);
        await world.ReplyAsync(organization, await world.SendAsync(organization, flow, TimeSpan.FromHours(1)));
        var open = await world.SendAsync(organization, flow, TimeSpan.FromHours(2));
        await world.ChangeFormAsync(organization, form);
        await world.AssertWaitsUntilAsync(flow, open.ExpiresAtUtc);
        await world.QuietAsync();
        var before = await world.SignalCountAsync();

        // Con mil personas contestando serían mil señales de más: la del último vencimiento ya está.
        await world.SettleRepliesAsync();
        await world.QuietAsync();

        Assert.Single(world.Records.Saved);
        Assert.Equal(before, await world.SignalCountAsync());
        await world.AdvanceAsync(TimeSpan.FromMinutes(121));
        await world.AssertRetiredOnceAsync(flow);
    }

    [Theory]
    [InlineData("guardada")]
    [InlineData("rechazada")]
    [InlineData("no reconocida")]
    [InlineData("agotada")]
    [InlineData("de una cuenta borrada")]
    public async Task A_reply_received_in_time_holds_the_version_and_whatever_closes_it_wakes_the_retirement(string ending)
    {
        await using var world = await FlowRetirementWorld.StartAsync();
        var organization = await world.OrganizationAsync();
        var form = Guid.CreateVersion7();
        var flow = await world.FlowAsync(organization, form);
        var send = await world.SendAsync(organization, flow, TimeSpan.FromHours(1));
        var reply = await world.ReplyAsync(organization, send, readable: ending != "no reconocida", accountId: organization.OwnerId);
        await world.ChangeFormAsync(organization, form);
        await world.AssertWaitsUntilAsync(flow, send.ExpiresAtUtc);

        // Venció, pero la respuesta llegó antes y sigue en la cola: no se retira, y tampoco se agenda otra mirada.
        await world.AdvanceAsync(TimeSpan.FromMinutes(61));
        await world.QuietAsync();
        Assert.Equal(WhatsAppFlowDeprecationState.Pending, (await world.ReadAsync(flow)).DeprecationState);
        Assert.Empty(world.Meta.Deprecations);
        Assert.Empty(await world.SignalsAsync());

        switch (ending)
        {
            case "rechazada":
                world.Records.Failure = Error.NotFound("Test.Rejected", "The form no longer takes answers.");
                break;
            case "agotada":
                world.Records.Failure = Error.ServiceUnavailable("Test.Unavailable", "The record could not be saved.");
                await world.ExecuteAsync($"""UPDATE identity."WhatsAppMessages" SET "Attempts" = 5 WHERE "Id" = '{reply}'""");
                break;
            case "de una cuenta borrada":
                await world.SaveAsync(null, (services, ct) =>
                    services.GetRequiredService<WhatsAppContactRemover>().RemoveAccountAsync(organization.OwnerId, ct));
                break;
        }

        await world.SettleRepliesAsync();
        // Sin el contacto no se sabe a qué envíos retenía: se mira al minuto, lo que venció y lo que otra copia pudo ver vencido.
        if (ending == "de una cuenta borrada") await world.AdvanceAsync(TimeSpan.FromMinutes(2));

        await world.AssertRetiredOnceAsync(flow);
        Assert.Equal(0L, await world.ScalarAsync<long>($"""
            SELECT count(*) FROM identity."WhatsAppMessages" WHERE "Id" = '{reply}' AND "NextAttemptAtUtc" IS NOT NULL
            """));
    }

    [Theory]
    [InlineData("se borró la cuenta")]
    [InlineData("se borró la cuenta con los archivos a medio bajar")]
    [InlineData("se quitó el teléfono")]
    [InlineData("ya no se puede abrir")]
    public async Task A_reply_being_received_that_can_no_longer_be_saved_does_not_hold_the_version_forever(string reason)
    {
        // La respuesta ya estaba asociada a su envío y se estaba guardando. Cuando se vuelve a intentar ya no se puede terminar.
        await using var world = await FlowRetirementWorld.StartAsync();
        var organization = await world.OrganizationAsync();
        var form = Guid.CreateVersion7();
        var flow = await world.FlowAsync(organization, form);
        var send = await world.SendAsync(organization, flow, TimeSpan.FromHours(1));
        await world.ReplyAsync(organization, send, accountId: organization.OwnerId);
        world.Records.Failure = Error.ServiceUnavailable("Test.Unavailable", "The record could not be saved.");
        await world.SettleRepliesAsync();
        Assert.True(await FlowRetirementWorld.TryUntilAsync(async () => await world.ScalarAsync<long>($"""
            SELECT count(*) FROM tenant."WhatsAppFlowSessions" WHERE "Id" = '{send.SessionId}' AND "State" = 'Pending' AND "ResponseMessageId" IS NOT NULL
            """) == 1), "The reply was never attached to its send.");
        await world.ChangeFormAsync(organization, form);
        switch (reason)
        {
            case "se borró la cuenta":
            case "se borró la cuenta con los archivos a medio bajar":
                if (reason != "se borró la cuenta")
                {
                    await world.ExecuteAsync($"""
                        UPDATE tenant."WhatsAppFlowSessions" SET "State" = 'Receiving', "ExpectedFileCount" = 1 WHERE "Id" = '{send.SessionId}'
                        """);
                }

                await world.SaveAsync(null, (services, ct) =>
                    services.GetRequiredService<WhatsAppContactRemover>().RemoveAccountAsync(organization.OwnerId, ct));
                break;
            case "se quitó el teléfono":
                // De una cuenta que lo sumó después de contestar: se va el contacto y queda el contenido.
                await world.ExecuteAsync("""DELETE FROM identity."WhatsAppContacts" """);
                break;
            case "ya no se puede abrir":
                await world.ExecuteAsync("""UPDATE identity."WhatsAppMessages" SET "ProtectedFlowResponse" = 'no-se-puede-abrir' """);
                break;
        }

        await world.AdvanceAsync(TimeSpan.FromMinutes(61));
        // La que perdió su contacto deja la señal para el minuto siguiente.
        await world.AdvanceAsync(TimeSpan.FromMinutes(2));

        await world.AssertRetiredOnceAsync(flow);
        Assert.Equal("Rejected", await world.ScalarAsync<string>($"""SELECT "State" FROM tenant."WhatsAppFlowSessions" WHERE "Id" = '{send.SessionId}' """));
    }

    [Fact]
    public async Task More_than_two_hundred_versions_are_retired_by_pages_and_the_one_a_send_is_holding_is_taken_up_when_it_lets_go()
    {
        await using var world = await FlowRetirementWorld.StartAsync();
        var organization = await world.OrganizationAsync();
        var form = Guid.CreateVersion7();
        var flows = await world.FlowsAsync(organization, form, 205);
        var held = flows.MinBy(flow => flow.VersionId)!;
        await using (await world.HoldAsync(held))
        {
            await world.ChangeFormAsync(organization, form);
            Assert.True(await FlowRetirementWorld.TryUntilAsync(async () => world.Meta.Deprecations.Count > 0));
            await world.QuietAsync();
            Assert.Null((await world.ReadAsync(held)).DeprecationState);
            // La página con el que está tomado vuelve en unos segundos, sin dar vueltas mientras tanto.
            var retry = Assert.Single(await world.SignalsAsync(), signal => signal.Message.Kind == WhatsAppFlowDeprecationSignal.Form);
            Assert.Equal((form, null), (retry.Message.FormId, retry.Message.After));
            Assert.InRange(Assert.NotNull(retry.DeliveryAtUtc), FlowRetirementWorld.UtcNow, FlowRetirementWorld.UtcNow.AddSeconds(35));
        }

        for (var round = 0; round < 40 && await RetiredAsync() < flows.Count; round++)
        {
            await world.AdvanceAsync(TimeSpan.FromSeconds(30));
            await world.QuietAsync();
        }

        Assert.Equal(flows.Count, await RetiredAsync());
        Assert.All(flows, flow => Assert.Equal(1, world.AskedFor(flow)));

        Task<long> RetiredAsync() => world.ScalarAsync<long>("""
            SELECT count(*) FROM tenant."WhatsAppFlowBindings" WHERE "DeprecationState" = 'Deprecated'
            """);
    }

    [Fact]
    public async Task A_signal_asks_for_twenty_flows_and_leaves_another_only_if_there_is_more()
    {
        await using var world = await FlowRetirementWorld.StartAsync(transport: false);
        var organization = await world.OrganizationAsync();
        var form = Guid.CreateVersion7();
        await world.FlowsAsync(organization, form, 25);
        await FlowRetirementWorld.ConsumeAsync(world.Host, new(organization.Id, WhatsAppFlowDeprecationSignal.Form, form));
        var due = Assert.Single(await world.SignalsAsync());
        Assert.Equal((WhatsAppFlowDeprecationSignal.Due, null), (due.Message.Kind, due.DeliveryAtUtc));

        await FlowRetirementWorld.ConsumeAsync(world.Host, due.Message);
        Assert.Equal(20, world.Meta.Deprecations.Count);
        // Una de cada turno, que lo cuida, y la que sigue en unos segundos para no tapar la cola.
        var next = Assert.Single(await ContinuationsAsync());
        Assert.InRange(Assert.NotNull(next.DeliveryAtUtc), FlowRetirementWorld.UtcNow.AddSeconds(-1), FlowRetirementWorld.UtcNow.AddSeconds(15));

        await FlowRetirementWorld.ConsumeAsync(world.Host, next.Message);
        Assert.Equal(25, world.Meta.Deprecations.Select(call => call.MetaFlowId).Distinct().Count());
        Assert.Equal(25, world.Meta.Deprecations.Count);
        Assert.Equal([next], await ContinuationsAsync());

        // Las de cada turno salen a los cinco minutos.
        async Task<FlowRetirementWorld.Signal[]> ContinuationsAsync() => [.. (await world.SignalsAsync())
            .Where(signal => signal.DeliveryAtUtc < FlowRetirementWorld.UtcNow.AddMinutes(1))];
    }

    [Fact]
    public async Task A_flow_taken_by_someone_else_is_looked_at_again_in_seconds_while_it_is_still_due()
    {
        await using var world = await FlowRetirementWorld.StartAsync(transport: false);
        var organization = await world.OrganizationAsync();
        var form = Guid.CreateVersion7();
        var flow = await world.FlowAsync(organization, form);
        await FlowRetirementWorld.ConsumeAsync(world.Host, new(organization.Id, WhatsAppFlowDeprecationSignal.Form, form));
        var due = Assert.Single(await world.SignalsAsync()).Message;

        await using (await world.HoldAsync(flow))
        {
            await FlowRetirementWorld.ConsumeAsync(world.Host, due);
            Assert.Empty(world.Meta.Deprecations);
            var retry = Assert.Single(await world.SignalsAsync(), signal => signal.DeliveryAtUtc is not null);
            Assert.Equal(WhatsAppFlowDeprecationSignal.Due, retry.Message.Kind);
            Assert.InRange(retry.DeliveryAtUtc!.Value, FlowRetirementWorld.UtcNow.AddSeconds(20), FlowRetirementWorld.UtcNow.AddSeconds(35));
        }

        var pending = (await world.SignalsAsync()).Count;
        await FlowRetirementWorld.ConsumeAsync(world.Host, due);
        Assert.Equal(1, world.AskedFor(flow));
        // Solo la que cuida el turno: sin nada identificado no se encadena otra.
        Assert.Equal(pending + 1, (await world.SignalsAsync()).Count);
    }

    [Fact]
    public async Task A_signal_that_arrives_before_its_date_is_scheduled_again_instead_of_being_lost()
    {
        await using var world = await FlowRetirementWorld.StartAsync(transport: false);
        var organization = await world.OrganizationAsync();
        var form = Guid.CreateVersion7();
        var flow = await world.FlowAsync(organization, form);
        var send = await world.SendAsync(organization, flow, TimeSpan.FromMinutes(10));
        await FlowRetirementWorld.ConsumeAsync(world.Host, new(organization.Id, WhatsAppFlowDeprecationSignal.Form, form));
        await FlowRetirementWorld.ConsumeAsync(world.Host, Assert.Single(await world.SignalsAsync()).Message);
        var dated = Assert.Single(await world.SignalsAsync(), signal => signal.DeliveryAtUtc is not null);

        await FlowRetirementWorld.ConsumeAsync(world.Host, dated.Message);

        Assert.Empty(world.Meta.Deprecations);
        var again = (await world.SignalsAsync()).Where(signal => signal.DeliveryAtUtc is not null).ToArray();
        Assert.Equal([dated.Message, dated.Message], again.Select(signal => signal.Message));
        Assert.All(again, signal => Assert.InRange(Assert.NotNull(signal.DeliveryAtUtc), send.ExpiresAtUtc, send.ExpiresAtUtc.AddSeconds(15)));
    }

    [Fact]
    public async Task With_the_module_off_nothing_is_asked_and_turning_it_back_on_takes_everything_up()
    {
        await using var world = await FlowRetirementWorld.StartAsync();
        var organization = await world.OrganizationAsync();
        var form = Guid.CreateVersion7();
        var free = await world.FlowAsync(organization, form);
        var open = await world.FlowAsync(organization, form);
        var send = await world.SendAsync(organization, open, TimeSpan.FromHours(1));

        await world.SetModuleAsync(organization, enabled: false);
        await world.ChangeFormAsync(organization, form);
        await world.QuietAsync();
        Assert.Null((await world.ReadAsync(free)).DeprecationState);
        Assert.Empty(await world.SignalsAsync());

        await world.SetModuleAsync(organization, enabled: true);
        await world.AssertRetiredOnceAsync(free);
        await world.AssertWaitsUntilAsync(open, send.ExpiresAtUtc);

        // Vence con el módulo apagado: su señal no encuentra a nadie, y al prenderlo se retoma.
        await world.SetModuleAsync(organization, enabled: false);
        await world.AdvanceAsync(TimeSpan.FromMinutes(61));
        await world.QuietAsync();
        Assert.Equal(0, world.AskedFor(open));
        await world.SetModuleAsync(organization, enabled: true);
        await world.AssertRetiredOnceAsync(open);
        Assert.Equal(1, world.AskedFor(free));
    }

    [Fact]
    public async Task A_late_signal_cannot_retire_a_flow_when_the_cache_still_says_the_module_is_on()
    {
        await using var world = await FlowRetirementWorld.StartAsync(transport: false);
        var organization = await world.OrganizationAsync();
        var flow = await world.FlowAsync(organization, Guid.CreateVersion7());
        await using var scope = world.Host.Services.CreateAsyncScope();
        var active = await scope.ServiceProvider.GetRequiredService<ITenantFeatureCache>().ListAsync(organization.Id, Ct);
        Assert.Contains(active, row => row.Key == WhatsAppFeature.Key && row.Enabled);
        await world.SetModuleAsync(organization, enabled: false);
        await using var stale = world.NewHost(transport: false, builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<ITenantFeatureCache>(new StaleFeatures(active)))));

        await FlowRetirementWorld.ConsumeAsync(stale, new(organization.Id));
        await FlowRetirementWorld.ConsumeAsync(stale, new(organization.Id, WhatsAppFlowDeprecationSignal.Due));

        Assert.Equal(0, world.AskedFor(flow));
        Assert.Null((await world.ReadAsync(flow)).DeprecationState);
    }

    [Fact]
    public async Task A_signal_is_not_dropped_because_the_cache_still_says_the_module_is_off()
    {
        // La señal de la reactivación puede llegar antes de que la caché se entere de que el módulo volvió.
        await using var world = await FlowRetirementWorld.StartAsync(transport: false);
        var organization = await world.OrganizationAsync();
        var form = Guid.CreateVersion7();
        var flow = await world.FlowAsync(organization, form);
        await using var stale = world.NewHost(transport: false, builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<ITenantFeatureCache>(new StaleFeatures()))));

        await FlowRetirementWorld.ConsumeAsync(stale, new(organization.Id));

        Assert.Equal(WhatsAppFlowDeprecationState.Pending, (await world.ReadAsync(flow)).DeprecationState);
    }

    [Fact]
    public async Task At_rest_a_version_in_use_and_one_waiting_for_a_reply_cost_no_query_and_no_signal()
    {
        var queries = new FlowRetirementWorld.BindingQueries();
        await using var world = await FlowRetirementWorld.StartAsync(configure: queries.Install);
        var organization = await world.OrganizationAsync();
        var form = Guid.CreateVersion7();
        var inUse = await world.FlowAsync(organization, form, retired: false);
        var waiting = await world.FlowAsync(organization, form);
        var send = await world.SendAsync(organization, waiting, TimeSpan.FromHours(1));
        await world.ReplyAsync(organization, send);
        await world.ChangeFormAsync(organization, form);
        await world.AssertWaitsUntilAsync(waiting, send.ExpiresAtUtc);
        await world.AdvanceAsync(TimeSpan.FromMinutes(61));
        await world.QuietAsync();
        Assert.Empty(world.Meta.Deprecations);
        var before = (queries.Count, await world.SignalCountAsync());
        Assert.True(before.Count > 0);

        // Ni consultas a los vínculos, ni una señal nueva, ni una agendada para más adelante.
        await Task.Delay(TimeSpan.FromSeconds(10), Ct);
        Assert.Equal(before, (queries.Count, await world.SignalCountAsync()));
        Assert.Empty(await world.SignalsAsync());

        // Con dos envíos abiertos lo único agendado es la mirada del último vencimiento, y mientras tanto tampoco se consulta nada.
        var open = await world.FlowAsync(organization, form);
        await world.SendAsync(organization, open, TimeSpan.FromHours(1));
        var last = await world.SendAsync(organization, open, TimeSpan.FromHours(3));
        await world.ChangeFormAsync(organization, form);
        await world.AssertWaitsUntilAsync(open, last.ExpiresAtUtc);
        before = (queries.Count, await world.SignalCountAsync());
        await Task.Delay(TimeSpan.FromSeconds(10), Ct);
        Assert.Equal(before, (queries.Count, await world.SignalCountAsync()));
        Assert.Single(await world.SignalsAsync());
        Assert.Empty(world.Meta.Deprecations);

        // Si en este momento se vuelve a la versión anterior, que no conoce la espera ni deja señales, lo sigue encontrando su recorrido.
        Assert.Equal(1L, await world.ScalarAsync<long>($"""
            SELECT count(*) FROM tenant."WhatsAppFlowBindings" WHERE "Id" = '{waiting.Id}' AND "DeprecationNextCheckAtUtc" <= now()
              AND "TenantId" IN (SELECT tenant.list_whatsapp_organizations_with_due_flow_deprecations(now()))
            """));

        await world.SettleRepliesAsync();
        await world.AssertRetiredOnceAsync(waiting);
        Assert.Null((await world.ReadAsync(inUse)).DeprecationState);
        Assert.Equal(0, world.AskedFor(open));
    }

    /// <summary>Una copia que todavía conserva las habilitaciones anteriores al cambio.</summary>
    private sealed class StaleFeatures(IReadOnlyList<TenantFeatureRow>? rows = null) : ITenantFeatureCache
    {
        public Task<IReadOnlyList<TenantFeatureRow>> ListAsync(Guid tenantId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<TenantFeatureRow>>(rows ?? []);
    }
}
