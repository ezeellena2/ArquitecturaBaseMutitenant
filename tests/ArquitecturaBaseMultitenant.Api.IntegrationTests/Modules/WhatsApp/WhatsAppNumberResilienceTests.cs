using System.Net;
using System.Net.Http.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WhatsAppUniqueKeys = ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence.UniqueKeys;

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

        foreach (var (client, expectedCode) in new[]
        {
            (ownerB, WhatsAppErrors.WabaAlreadyConnectedCode),
            (ownerA, WhatsAppErrors.NumberAlreadyConnectedCode),
        })
        {
            using var resolved = await WhatsAppAttentionJourney.PostAsync(client, "/api/organization/whatsapp/numbers",
                new { code = "code-coex-" + Guid.NewGuid().ToString("N"), phoneNumberId = (string?)null, wabaId = waba, coexistence = true }, Ct);
            Assert.Equal(HttpStatusCode.Conflict, resolved.StatusCode);
            Assert.Equal(expectedCode,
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
    public async Task Reconnecting_the_expected_number_after_it_disconnects_during_the_signup_is_not_found_and_adds_no_number()
    {
        var graph = new FakeGraph();
        await using var host = WhatsAppAttentionJourney.Host(factory, graph);
        using var owner = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var number = WhatsAppAttentionJourney.NewNumberId();
        var waba = "waba-" + number;
        var expected = await ConnectAsync(owner, number, waba);

        // Meta ya canjeó el código de «Reconectar» y, antes del guardado, otra persona desconecta ese número.
        graph.DuringSignup = async _ =>
        {
            graph.DuringSignup = null;
            using var disconnected = await owner.DeleteAsync(
                $"/api/organization/whatsapp/numbers/{expected.Id}?version={expected.Version}", Ct);
            Assert.Equal(HttpStatusCode.NoContent, disconnected.StatusCode);
        };
        using var reconnected = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/numbers",
            new { code = "code-again-" + number, phoneNumberId = number, wabaId = waba, coexistence = false, expectedChannelId = expected.Id }, Ct);

        Assert.Equal(HttpStatusCode.NotFound, reconnected.StatusCode);
        Assert.Equal(WhatsAppErrors.NumberNotFoundCode, (await WhatsAppAttentionJourney.JsonAsync(reconnected, Ct)).GetProperty("code").GetString());
        await using (var scope = host.Services.CreateAsyncScope())
            Assert.False(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppChannel>().AsNoTracking()
                .AnyAsync(value => value.PhoneNumberId == number && value.Status != WhatsAppNumberStatus.Disconnected, Ct));
        Assert.False(graph.IsSubscribed(waba));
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

    [Fact]
    public async Task A_waba_owned_by_one_organization_conflicts_for_others_until_every_active_number_disconnects()
    {
        var graph = new FakeGraph();
        await using var host = WhatsAppAttentionJourney.Host(factory, graph);
        using var ownerA = WhatsAppAttentionJourney.Client(host);
        using var ownerB = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, ownerA, Ct);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, ownerB, Ct);
        var sharedWaba = "waba-exclusive-" + WhatsAppAttentionJourney.NewNumberId();

        var firstA = await ConnectAsync(ownerA, WhatsAppAttentionJourney.NewNumberId(), sharedWaba);
        var signupsAfterFirst = graph.Signups;

        // Otra organización con otro número en la misma WABA: 409 WhatsApp.Waba.AlreadyConnected sin gastar el código en Meta.
        using (var rejected = await WhatsAppAttentionJourney.PostAsync(ownerB, "/api/organization/whatsapp/numbers",
            new { code = "code-other", phoneNumberId = WhatsAppAttentionJourney.NewNumberId(), wabaId = sharedWaba, coexistence = false }, Ct))
        {
            Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
            var body = await WhatsAppAttentionJourney.JsonAsync(rejected, Ct);
            Assert.Equal(WhatsAppErrors.WabaAlreadyConnectedCode, body.GetProperty("code").GetString());
            Assert.Equal(signupsAfterFirst, graph.Signups);
        }

        // La misma organización sí puede sumar un segundo número en esa WABA.
        var secondA = await ConnectAsync(ownerA, WhatsAppAttentionJourney.NewNumberId(), sharedWaba);

        // Desconectar solo el primero mantiene el dueño sobre la WABA.
        using (var partialDisconnect = await ownerA.DeleteAsync(
            $"/api/organization/whatsapp/numbers/{firstA.Id}?version={firstA.Version}", Ct))
            Assert.Equal(HttpStatusCode.NoContent, partialDisconnect.StatusCode);
        using (var stillTaken = await WhatsAppAttentionJourney.PostAsync(ownerB, "/api/organization/whatsapp/numbers",
            new { code = "code-still-taken", phoneNumberId = WhatsAppAttentionJourney.NewNumberId(), wabaId = sharedWaba, coexistence = false }, Ct))
            Assert.Equal(HttpStatusCode.Conflict, stillTaken.StatusCode);

        // Al desconectar el último activo, la WABA queda libre para otra organización.
        using (var lastDisconnect = await ownerA.DeleteAsync(
            $"/api/organization/whatsapp/numbers/{secondA.Id}?version={secondA.Version}", Ct))
            Assert.Equal(HttpStatusCode.NoContent, lastDisconnect.StatusCode);
        await ConnectAsync(ownerB, WhatsAppAttentionJourney.NewNumberId(), sharedWaba);
    }

    [Fact]
    public async Task Database_exclusion_constraint_blocks_two_active_owners_on_the_same_waba()
    {
        var graph = new FakeGraph();
        await using var host = WhatsAppAttentionJourney.Host(factory, graph);
        using var ownerA = WhatsAppAttentionJourney.Client(host);
        using var ownerB = WhatsAppAttentionJourney.Client(host);
        var (_, tenantA) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, ownerA, Ct);
        var (_, tenantB) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, ownerB, Ct);
        var waba = "waba-db-excl-" + WhatsAppAttentionJourney.NewNumberId();

        await using var scope = host.Services.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var channels = scope.ServiceProvider.GetRequiredService<IWhatsAppChannelRepository>();
        var events = scope.ServiceProvider.GetRequiredService<ISecurityEventRepository>();
        var nowUtc = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;

        await unitOfWork.ExecuteInTransactionAsync(_ =>
        {
            var first = WhatsAppChannel.Connect(tenantA, null, WhatsAppAttentionJourney.NewNumberId(), waba,
                PhoneNumber.Create("+5491155551111").Value, "Org A", false, true, WhatsAppChannelSource.Signup,
                WhatsAppChannel.PlatformUsageTimeZoneId, nowUtc);
            first.ProtectSecrets([1, 2, 3], null);
            channels.Add(first);
            events.Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty, tenantA, "KAN-54 test org A", nowUtc));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);

        // Dos organizaciones distintas sobre la misma WABA disparan 23P01 traducida a EX_WhatsAppChannels_WabaId_Owner.
        var orgConflict = await Assert.ThrowsAsync<UniqueConstraintViolationException>(() =>
            unitOfWork.ExecuteInTransactionAsync(_ =>
            {
                var duplicate = WhatsAppChannel.Connect(tenantB, null, WhatsAppAttentionJourney.NewNumberId(), waba,
                    PhoneNumber.Create("+5491155552222").Value, "Org B", false, true, WhatsAppChannelSource.Signup,
                    WhatsAppChannel.PlatformUsageTimeZoneId, nowUtc);
                duplicate.ProtectSecrets([4, 5, 6], null);
                channels.Add(duplicate);
                events.Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty, tenantB, "KAN-54 test org B", nowUtc));
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct));
        Assert.Equal(WhatsAppUniqueKeys.ActiveWabaOwner, orgConflict.ConstraintName);

        // Organización + Plataforma (OrganizationId IS NULL) tampoco pueden compartir la misma WABA.
        var platformConflict = await Assert.ThrowsAsync<UniqueConstraintViolationException>(() =>
            unitOfWork.ExecuteInTransactionAsync(_ =>
            {
                var platformChannel = WhatsAppChannel.Connect(null, null, WhatsAppAttentionJourney.NewNumberId(), waba,
                    PhoneNumber.Create("+5491155553333").Value, "Platform", false, true, WhatsAppChannelSource.Signup,
                    WhatsAppChannel.PlatformUsageTimeZoneId, nowUtc);
                platformChannel.ProtectSecrets([7, 8, 9], null);
                channels.Add(platformChannel);
                events.Add(SecurityEvent.ForPlatformSettings(AuditActorKind.System, Guid.Empty, "KAN-54 test platform", nowUtc));
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct));
        Assert.Equal(WhatsAppUniqueKeys.ActiveWabaOwner, platformConflict.ConstraintName);
    }

    [Fact]
    public async Task Account_updates_ignore_restrictions_that_do_not_block_templates_and_an_older_one_after_a_reinstatement()
    {
        var graph = new FakeGraph();
        await using var host = WhatsAppAttentionJourney.Host(factory, graph);
        using var owner = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var number = WhatsAppAttentionJourney.NewNumberId();
        var waba = "waba-order-" + number;
        await ConnectAsync(owner, number, waba);
        using var meta = WhatsAppAttentionJourney.Client(host);

        // Sumar números no frena las plantillas: el número sigue conectado.
        await AccountUpdateAsync(meta, waba, 1_700_000_200, Restriction("RESTRICTED_ADD_PHONE_NUMBER_ACTION"));
        Assert.Equal(WhatsAppNumberStatus.Connected, (await ChannelAsync(host, number)).Status);

        // La reactivación llega antes que la restricción que Meta mandó primero: esa restricción vieja no cambia nada.
        await AccountUpdateAsync(meta, waba, 1_700_000_300, new { @event = "DISABLED_UPDATE", ban_info = new { waba_ban_state = "REINSTATE" } });
        await AccountUpdateAsync(meta, waba, 1_700_000_100, Restriction("RESTRICTED_BIZ_INITIATED_MESSAGING"));
        var channel = await ChannelAsync(host, number);
        Assert.Equal((WhatsAppNumberStatus.Connected, false), (channel.Status, channel.IsPermanentlyRestricted));

        // Una posterior sí restringe.
        await AccountUpdateAsync(meta, waba, 1_700_000_400, Restriction("RESTRICTED_BIZ_INITIATED_MESSAGING"));
        channel = await ChannelAsync(host, number);
        Assert.Equal((WhatsAppNumberStatus.Restricted, true), (channel.Status, channel.IsPermanentlyRestricted));
    }

    [Fact]
    public async Task An_account_update_waits_for_the_lock_of_each_number_of_its_account()
    {
        var graph = new FakeGraph();
        await using var host = WhatsAppAttentionJourney.Host(factory, graph);
        using var owner = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var number = WhatsAppAttentionJourney.NewNumberId();
        var waba = "waba-locks-" + number;
        await ConnectAsync(owner, number, waba);
        var locked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // Quien cambia un solo número (el webhook de sus estados, el rechazo del outbox, «Comprobar») toma su lock.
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

        using var meta = WhatsAppAttentionJourney.Client(host);
        var update = AccountUpdateAsync(meta, waba, 1_700_000_100, Restriction("RESTRICTED_BIZ_INITIATED_MESSAGING"));
        await Task.Delay(TimeSpan.FromMilliseconds(500), Ct);
        Assert.False(update.IsCompleted);
        release.SetResult();
        await holder;
        await update;
        Assert.Equal(WhatsAppNumberStatus.Restricted, (await ChannelAsync(host, number)).Status);
    }

    private static object Restriction(string type) => new { @event = "ACCOUNT_RESTRICTION", restriction_info = new[] { new { restriction_type = type } } };

    private static async Task AccountUpdateAsync(HttpClient meta, string waba, long time, object value)
    {
        using var response = await WhatsAppAttentionJourney.WebhookAsync(meta, System.Text.Json.JsonSerializer.Serialize(new
        {
            @object = "whatsapp_business_account",
            entry = new[] { new { id = waba, time, changes = new[] { new { field = "account_update", value } } } },
        }), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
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
