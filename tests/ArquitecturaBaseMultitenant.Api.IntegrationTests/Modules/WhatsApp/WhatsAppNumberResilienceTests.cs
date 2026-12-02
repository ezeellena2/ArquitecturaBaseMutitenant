using System.Net;
using System.Net.Http.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// Tanda 10A (KAN-107, KAN-42): reconectar un número con el PIN que ya tiene en Meta, la coexistencia que resuelve otro número,
/// el cambio de cuenta, la baja que Meta rechaza y las carreras de una misma cuenta: la baja y el alta, dos bajas, y la baja y
/// el cambio de cuenta.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppNumberResilienceTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reconnecting_a_number_registers_it_again_with_the_pin_it_already_has()
    {
        var graph = new FakeGraph { TwoStepVerification = true };
        await using var host = WhatsAppAttentionJourney.Host(factory, graph);
        using var owner = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var number = WhatsAppAttentionJourney.NewNumberId();

        using var first = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var pin = graph.RegisteredPins[number];

        // Con otro PIN, Meta respondería 133005 y la reconexión fallaría.
        using var again = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct);
        Assert.True(again.StatusCode == HttpStatusCode.Created, await again.Content.ReadAsStringAsync(Ct));
        Assert.Equal((await WhatsAppAttentionJourney.JsonAsync(first, Ct)).GetProperty("id").GetGuid(),
            (await WhatsAppAttentionJourney.JsonAsync(again, Ct)).GetProperty("id").GetGuid());
        Assert.Equal(pin, graph.RegisteredPins[number]);
    }

    [Fact]
    public async Task A_coexistence_signup_that_resolves_an_active_number_is_409_and_leaves_it_untouched()
    {
        var graph = new FakeGraph();
        await using var host = WhatsAppAttentionJourney.Host(factory, graph);
        using var ownerA = WhatsAppAttentionJourney.Client(host);
        using var ownerB = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, ownerA, Ct);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, ownerB, Ct);
        var companyId = await OrganizationJourney.CreateCompanyAsync(ownerA, "Sucursal Coexistencia", Ct);
        // El doble resuelve la coexistencia sin número como «pn» y los dígitos de la cuenta: es el número de A.
        var digits = WhatsAppAttentionJourney.NewNumberId()[2..];
        var (number, waba) = ("pn" + digits, "waba-coex-" + digits);
        using (var connected = await WhatsAppAttentionJourney.PostAsync(ownerA, "/api/organization/whatsapp/numbers",
            new { code = "code-a", phoneNumberId = number, wabaId = waba, companyId, coexistence = false }, Ct))
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var before = await ChannelAsync(host, number);
        graph.Token = "graph-secret-token-other-org";

        foreach (var client in new[] { ownerB, ownerA })
        {
            using var resolved = await WhatsAppAttentionJourney.PostAsync(client, "/api/organization/whatsapp/numbers",
                new { code = "code-coex-" + Guid.NewGuid().ToString("N"), phoneNumberId = (string?)null, wabaId = waba, coexistence = true }, Ct);
            Assert.Equal(HttpStatusCode.Conflict, resolved.StatusCode);
            Assert.Equal(WhatsAppErrors.NumberAlreadyConnectedCode,
                (await WhatsAppAttentionJourney.JsonAsync(resolved, Ct)).GetProperty("code").GetString());
        }

        var after = await ChannelAsync(host, number);
        Assert.Equal(before.EncryptedToken, after.EncryptedToken);
        Assert.Equal(companyId, after.CompanyId);
        Assert.Equal((before.Id, before.OrganizationId, before.WabaId, before.Coexistence, before.Version),
            (after.Id, after.OrganizationId, after.WabaId, after.Coexistence, after.Version));
    }

    [Fact]
    public async Task Reconnecting_with_another_account_moves_the_number_and_unsubscribes_the_account_it_left()
    {
        var graph = new FakeGraph();
        await using var host = WhatsAppAttentionJourney.Host(factory, graph);
        using var owner = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var number = WhatsAppAttentionJourney.NewNumberId();
        var (oldWaba, newWaba) = ("waba-old-" + number, "waba-new-" + number);

        using var first = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/numbers",
            new { code = "code-1", phoneNumberId = number, wabaId = oldWaba, coexistence = false }, Ct);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        using var moved = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/numbers",
            new { code = "code-2", phoneNumberId = number, wabaId = newWaba, coexistence = false }, Ct);
        Assert.Equal(HttpStatusCode.Created, moved.StatusCode);

        var channelId = (await WhatsAppAttentionJourney.JsonAsync(first, Ct)).GetProperty("id").GetGuid();
        Assert.Equal(channelId, (await WhatsAppAttentionJourney.JsonAsync(moved, Ct)).GetProperty("id").GetGuid());
        Assert.Equal(newWaba, (await ChannelAsync(host, number)).WabaId);
        Assert.Equal([oldWaba], graph.Unsubscribed.ToArray());
        Assert.True(graph.IsSubscribed(newWaba));
        Assert.False(graph.IsSubscribed(oldWaba));
        await using var scope = host.Services.CreateAsyncScope();
        var organizationId = (await ChannelAsync(host, number)).OrganizationId;
        var evidence = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().SecurityEvents.AsNoTracking()
            .Where(value => value.Reason == "WhatsApp number reconnected" && value.TargetTenantId == organizationId)
            .Select(value => value.Changes).ToArrayAsync(Ct);
        // Las marcas de lo que cambió, nunca la cuenta.
        var changes = Assert.Single(evidence);
        Assert.Contains("whatsappAccountChanged", changes, StringComparison.Ordinal);
        Assert.DoesNotContain(newWaba, changes, StringComparison.Ordinal);
        Assert.DoesNotContain(oldWaba, changes, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_disconnection_that_meta_rejects_or_cuts_still_succeeds_and_only_warns()
    {
        var graph = new FakeGraph { UnsubscribeFailure = WhatsAppErrors.NumberMetaRejected("190") };
        var logs = new CapturedLogs();
        await using var host = WhatsAppAttentionJourney.Host(factory, graph, logs);
        using var owner = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);

        foreach (var cut in new[] { false, true })
        {
            graph.ThrowOnUnsubscribe = cut;
            var number = WhatsAppAttentionJourney.NewNumberId();
            using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct);
            var body = await WhatsAppAttentionJourney.JsonAsync(connected, Ct);
            using var disconnected = await owner.DeleteAsync(
                $"/api/organization/whatsapp/numbers/{body.GetProperty("id").GetGuid()}?version={body.GetProperty("version").GetUInt32()}", Ct);
            Assert.Equal(HttpStatusCode.NoContent, disconnected.StatusCode);
        }

        Assert.Empty(graph.Unsubscribed);
        Assert.Contains(logs.Records, record => record.Level == LogLevel.Warning
            && record.Text.Contains("unsubscribe", StringComparison.Ordinal) && record.Text.Contains("190", StringComparison.Ordinal));
        Assert.Contains(logs.Records, record => record.Level == LogLevel.Warning
            && record.Text.Contains(nameof(HttpRequestException), StringComparison.Ordinal));
        // Es best-effort: nada sube a Error por la baja en Meta, ni con la excepción.
        Assert.DoesNotContain(logs.Records, record => record.Level >= LogLevel.Error
            && record.Text.Contains("Failed WhatsAppChannelCreator", StringComparison.Ordinal));
        Assert.DoesNotContain(logs.Entries, entry => entry.Contains(WhatsAppAttentionJourney.Token, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_number_of_the_same_account_connected_while_meta_unsubscribes_it_gets_the_account_back()
    {
        var graph = new FakeGraph();
        await using var host = WhatsAppAttentionJourney.Host(factory, graph);
        using var owner = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var waba = "waba-race-" + WhatsAppAttentionJourney.NewNumberId();
        var leaving = await ConnectAsync(owner, WhatsAppAttentionJourney.NewNumberId(), waba);

        // Entre la baja y su desuscripción en Meta, otro número de la misma cuenta se conecta y se confirma.
        graph.BeforeUnsubscribe = async _ =>
        {
            graph.BeforeUnsubscribe = null;
            await ConnectAsync(owner, WhatsAppAttentionJourney.NewNumberId(), waba);
        };
        using (var disconnected = await owner.DeleteAsync(
            $"/api/organization/whatsapp/numbers/{leaving.Id}?version={leaving.Version}", Ct))
            Assert.Equal(HttpStatusCode.NoContent, disconnected.StatusCode);

        Assert.Equal([waba], graph.Unsubscribed.ToArray());
        Assert.True(graph.IsSubscribed(waba));
    }

    [Fact]
    public async Task A_number_connected_while_the_last_one_of_its_account_leaves_subscribes_the_account_after_its_commit()
    {
        var graph = new FakeGraph();
        await using var host = WhatsAppAttentionJourney.Host(factory, graph);
        using var owner = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var waba = "waba-race-" + WhatsAppAttentionJourney.NewNumberId();
        var leaving = await ConnectAsync(owner, WhatsAppAttentionJourney.NewNumberId(), waba);
        var arriving = WhatsAppAttentionJourney.NewNumberId();

        // El alta ya suscribió la cuenta y todavía no se confirmó: la baja del último número la desuscribe en el medio.
        graph.DuringSignup = async input =>
        {
            if (input.PhoneNumberId != arriving) return;
            graph.DuringSignup = null;
            using var disconnected = await owner.DeleteAsync(
                $"/api/organization/whatsapp/numbers/{leaving.Id}?version={leaving.Version}", Ct);
            Assert.Equal(HttpStatusCode.NoContent, disconnected.StatusCode);
        };
        await ConnectAsync(owner, arriving, waba);

        Assert.Equal([waba], graph.Unsubscribed.ToArray());
        Assert.True(graph.IsSubscribed(waba));
    }

    [Fact]
    public async Task The_last_two_numbers_of_an_account_disconnected_at_once_unsubscribe_it()
    {
        var graph = new FakeGraph();
        var (first, second) = (WhatsAppAttentionJourney.NewNumberId(), WhatsAppAttentionJourney.NewNumberId());
        // La baja del primero queda retenida antes de su commit, con lo suyo ya escrito, mientras la del segundo corre entera.
        var hold = new CommitHold(context => context.ChangeTracker.Entries<WhatsAppChannel>()
            .Any(entry => entry.Entity.PhoneNumberId == first && entry.Entity.Status == WhatsAppNumberStatus.Disconnected));
        await using var host = WhatsAppAttentionJourney.Host(factory, graph).WithWebHostBuilder(hold.Install);
        using var owner = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var waba = "waba-race-" + first;
        var one = await ConnectAsync(owner, first, waba);
        var two = await ConnectAsync(owner, second, waba);

        // Dentro de su transacción cada baja ve al otro número vigente (KAN-107): la que se confirma última la desuscribe.
        var (leftOne, leftTwo) = await hold.RaceAsync(host.Services,
            () => owner.DeleteAsync($"/api/organization/whatsapp/numbers/{one.Id}?version={one.Version}", Ct),
            () => owner.DeleteAsync($"/api/organization/whatsapp/numbers/{two.Id}?version={two.Version}", Ct), Ct);
        using (var response = await leftOne) Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        using (var response = await leftTwo) Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        Assert.Contains(waba, graph.Unsubscribed);
        Assert.False(graph.IsSubscribed(waba));
    }

    [Fact]
    public async Task A_number_moved_to_another_account_while_the_other_one_leaves_unsubscribes_the_old_account()
    {
        var graph = new FakeGraph();
        var (moving, leaving) = (WhatsAppAttentionJourney.NewNumberId(), WhatsAppAttentionJourney.NewNumberId());
        var (oldWaba, newWaba) = ("waba-old-" + moving, "waba-new-" + moving);
        // El cambio de cuenta queda retenido antes de su commit mientras la baja del otro número de la cuenta vieja corre entera.
        var hold = new CommitHold(context => context.ChangeTracker.Entries<WhatsAppChannel>()
            .Any(entry => entry.Entity.PhoneNumberId == moving && entry.Entity.WabaId == newWaba));
        await using var host = WhatsAppAttentionJourney.Host(factory, graph).WithWebHostBuilder(hold.Install);
        using var owner = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        await ConnectAsync(owner, moving, oldWaba);
        var other = await ConnectAsync(owner, leaving, oldWaba);

        var (moved, left) = await hold.RaceAsync(host.Services,
            () => WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/numbers",
                new { code = "code-again-" + moving, phoneNumberId = moving, wabaId = newWaba, coexistence = false }, Ct),
            () => owner.DeleteAsync($"/api/organization/whatsapp/numbers/{other.Id}?version={other.Version}", Ct), Ct);
        using (var response = await moved) Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using (var response = await left) Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        Assert.Contains(oldWaba, graph.Unsubscribed);
        Assert.False(graph.IsSubscribed(oldWaba));
        Assert.True(graph.IsSubscribed(newWaba));
    }

    [Fact]
    public async Task Changing_the_company_waits_for_the_number_lock_that_the_webhook_and_the_outbox_take()
    {
        var graph = new FakeGraph();
        await using var host = WhatsAppAttentionJourney.Host(factory, graph);
        using var owner = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var number = WhatsAppAttentionJourney.NewNumberId();
        var connected = await ConnectAsync(owner, number, "waba-" + number);
        var locked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var holder = Task.Run(async () =>
        {
            await using var scope = host.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                await scope.ServiceProvider.GetRequiredService<IWhatsAppChannelRepository>().LockNumberAsync(number, ct);
                locked.SetResult();
                await release.Task.WaitAsync(ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }, Ct);
        await locked.Task.WaitAsync(Ct);

        var update = owner.PutAsJsonAsync($"/api/organization/whatsapp/numbers/{connected.Id}",
            new { companyId = (Guid?)null, version = connected.Version }, Ct);
        await Task.Delay(TimeSpan.FromMilliseconds(500), Ct);
        Assert.False(update.IsCompleted);
        release.SetResult();
        await holder;
        using var updated = await update;
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
    }

    private static async Task<(Guid Id, uint Version)> ConnectAsync(HttpClient owner, string number, string waba)
    {
        using var connected = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/numbers",
            new { code = "code-" + number, phoneNumberId = number, wabaId = waba, coexistence = false }, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var body = await WhatsAppAttentionJourney.JsonAsync(connected, Ct);
        return (body.GetProperty("id").GetGuid(), body.GetProperty("version").GetUInt32());
    }

    private static async Task<WhatsAppChannel> ChannelAsync(WebApplicationFactory<Program> host, string number)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppChannel>().AsNoTracking()
            .SingleAsync(value => value.PhoneNumberId == number && value.Status != WhatsAppNumberStatus.Disconnected, Ct);
    }
}
