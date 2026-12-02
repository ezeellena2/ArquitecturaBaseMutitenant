using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>B1 de la E11: números de la organización, alta embebida, medio de pago, contador del mes y aislamiento.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppNumbersTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Connecting_is_idempotent_lists_the_month_and_never_exposes_the_token_or_the_code()
    {
        var graph = new FakeGraph(); var logs = new CapturedLogs();
        await using var host = WhatsAppAttentionJourney.Host(factory, graph, logs);
        using var client = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, client, Ct);
        var number = WhatsAppAttentionJourney.NewNumberId(); var key = Guid.NewGuid().ToString();

        using var created = await WhatsAppAttentionJourney.ConnectAsync(client, number, Ct, key);
        Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
        var body = await created.Content.ReadAsStringAsync(Ct);
        var createdId = (await WhatsAppAttentionJourney.JsonAsync(created, Ct)).GetProperty("id").GetGuid();
        using var replayed = await WhatsAppAttentionJourney.ConnectAsync(client, number, Ct, key);
        Assert.Equal(HttpStatusCode.Created, replayed.StatusCode);
        Assert.Equal("true", replayed.Headers.GetValues("Idempotent-Replayed").Single());
        Assert.Equal(1, graph.Signups);
        using var again = await WhatsAppAttentionJourney.ConnectAsync(client, number, Ct);
        Assert.Equal(HttpStatusCode.Created, again.StatusCode);
        Assert.Equal(createdId, (await WhatsAppAttentionJourney.JsonAsync(again, Ct)).GetProperty("id").GetGuid());
        Assert.Equal(2, graph.Signups);

        using var list = await client.GetAsync("/api/organization/whatsapp/numbers", Ct);
        var listed = await list.Content.ReadAsStringAsync(Ct);
        using var json = JsonDocument.Parse(listed);
        var row = Assert.Single(json.RootElement.GetProperty("numbers").GetProperty("items").EnumerateArray());
        Assert.Equal("Connected", row.GetProperty("status").GetString());
        Assert.Equal(0, row.GetProperty("serviceMessagesThisMonth").GetInt32());
        Assert.Equal(1000, row.GetProperty("freeServiceMessages").GetInt32());
        Assert.Equal("config-fixture", json.RootElement.GetProperty("signup").GetProperty("configId").GetString());
        foreach (var text in new[] { body, listed })
        {
            Assert.DoesNotContain(WhatsAppAttentionJourney.Token, text, StringComparison.Ordinal);
            Assert.DoesNotContain("123456", text, StringComparison.Ordinal);
        }
        Assert.DoesNotContain(logs.Entries, entry => entry.Contains(WhatsAppAttentionJourney.Token, StringComparison.Ordinal)
            || entry.Contains("signup-code-", StringComparison.Ordinal));
        await using var scope = host.Services.CreateAsyncScope();
        var channel = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppChannel>().AsNoTracking()
            .SingleAsync(value => value.PhoneNumberId == number, Ct);
        Assert.DoesNotContain(WhatsAppAttentionJourney.Token, Encoding.UTF8.GetString(channel.EncryptedToken), StringComparison.Ordinal);
        Assert.NotNull(channel.EncryptedPin);
        Assert.True(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().SecurityEvents.AnyAsync(value =>
            value.Type == SecurityEventType.TenantFeaturesChanged && value.TargetTenantId == channel.OrganizationId
            && value.ActorKind == AuditActorKind.User, Ct));
    }

    [Fact]
    public async Task A_number_of_another_organization_conflicts_and_stays_invisible()
    {
        var graph = new FakeGraph();
        await using var host = WhatsAppAttentionJourney.Host(factory, graph);
        using var first = WhatsAppAttentionJourney.Client(host);
        using var second = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, first, Ct);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, second, Ct);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using var created = await WhatsAppAttentionJourney.ConnectAsync(first, number, Ct);
        var id = (await WhatsAppAttentionJourney.JsonAsync(created, Ct)).GetProperty("id").GetGuid();

        using var taken = await WhatsAppAttentionJourney.ConnectAsync(second, number, Ct);
        Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);
        using var foreign = await second.GetAsync("/api/organization/whatsapp/numbers/" + id, Ct);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        using var foreignDisconnect = await second.DeleteAsync("/api/organization/whatsapp/numbers/" + id + "?version=1", Ct);
        Assert.Equal(HttpStatusCode.NotFound, foreignDisconnect.StatusCode);
        using var list = await second.GetAsync("/api/organization/whatsapp/numbers", Ct);
        Assert.Equal(0, (await WhatsAppAttentionJourney.JsonAsync(list, Ct)).GetProperty("numbers").GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task A_number_without_payment_shows_in_home_and_disconnecting_leaves_it_out()
    {
        var graph = new FakeGraph();
        await using var host = WhatsAppAttentionJourney.Host(factory, graph);
        using var client = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, client, Ct);
        using var created = await WhatsAppAttentionJourney.ConnectAsync(client, WhatsAppAttentionJourney.NewNumberId(), Ct);
        var number = await WhatsAppAttentionJourney.JsonAsync(created, Ct);
        var id = number.GetProperty("id").GetGuid();

        graph.HasPayment = false;
        using var checkedNumber = await WhatsAppAttentionJourney.PostAsync(client, $"/api/organization/whatsapp/numbers/{id}/check",
            new { version = number.GetProperty("version").GetUInt32() }, Ct);
        var after = await WhatsAppAttentionJourney.JsonAsync(checkedNumber, Ct);
        Assert.Equal("PaymentMissing", after.GetProperty("status").GetString());
        using var stale = await WhatsAppAttentionJourney.PostAsync(client, $"/api/organization/whatsapp/numbers/{id}/check",
            new { version = number.GetProperty("version").GetUInt32() }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        var home = await OrganizationJourney.HomeAsync(client, Ct);
        var group = Assert.Single(home.GetProperty("pendingGroups").EnumerateArray(), value => value.GetProperty("area").GetString() == "whatsapp");
        Assert.Equal("numberPaymentMissing", group.GetProperty("kind").GetString());
        var card = Assert.Single(home.GetProperty("moduleCards").EnumerateArray());
        Assert.Equal(WhatsAppFeature.Key, card.GetProperty("key").GetString());
        Assert.Equal(1, card.GetProperty("total").GetInt32());

        using var disconnected = await client.DeleteAsync($"/api/organization/whatsapp/numbers/{id}?version={after.GetProperty("version").GetUInt32()}", Ct);
        Assert.Equal(HttpStatusCode.NoContent, disconnected.StatusCode);
        using var gone = await client.GetAsync("/api/organization/whatsapp/numbers/" + id, Ct);
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
        home = await OrganizationJourney.HomeAsync(client, Ct);
        Assert.DoesNotContain(home.GetProperty("pendingGroups").EnumerateArray(), value => value.GetProperty("area").GetString() == "whatsapp");
    }

    [Fact]
    public async Task Delivered_service_messages_count_once_and_payment_errors_mark_the_number()
    {
        var graph = new FakeGraph();
        await using var host = WhatsAppAttentionJourney.Host(factory, graph);
        using var client = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, client, Ct);
        var phoneNumberId = WhatsAppAttentionJourney.NewNumberId();
        using var created = await WhatsAppAttentionJourney.ConnectAsync(client, phoneNumberId, Ct);
        var id = (await WhatsAppAttentionJourney.JsonAsync(created, Ct)).GetProperty("id").GetGuid();
        using var anonymous = WhatsAppAttentionJourney.Client(host);

        using var first = await WhatsAppAttentionJourney.WebhookAsync(anonymous, WhatsAppAttentionJourney.Statuses(phoneNumberId,
            WhatsAppAttentionJourney.Status("wamid.free", "delivered", "service", "free_customer_service"),
            WhatsAppAttentionJourney.Status("wamid.free", "read", "service", "free_customer_service"),
            WhatsAppAttentionJourney.Status("wamid.paid", "read", "service", "regular"),
            WhatsAppAttentionJourney.Status("wamid.template", "delivered", "utility", "regular")), Ct);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        using var late = await WhatsAppAttentionJourney.WebhookAsync(anonymous, WhatsAppAttentionJourney.Statuses(phoneNumberId,
            WhatsAppAttentionJourney.Status("wamid.paid", "delivered", "service", "regular")), Ct);
        Assert.Equal(HttpStatusCode.OK, late.StatusCode);
        using var counted = await client.GetAsync("/api/organization/whatsapp/numbers/" + id, Ct);
        var row = await WhatsAppAttentionJourney.JsonAsync(counted, Ct);
        Assert.Equal(2, row.GetProperty("serviceMessagesThisMonth").GetInt32());
        Assert.Equal(1, row.GetProperty("chargedServiceMessagesThisMonth").GetInt32());
        Assert.Equal("Connected", row.GetProperty("status").GetString());

        using var failed = await WhatsAppAttentionJourney.WebhookAsync(anonymous, WhatsAppAttentionJourney.Statuses(phoneNumberId,
            WhatsAppAttentionJourney.Status("wamid.marketing", "failed", error: 131042)), Ct);
        Assert.Equal(HttpStatusCode.OK, failed.StatusCode);
        using var missing = await client.GetAsync("/api/organization/whatsapp/numbers/" + id, Ct);
        Assert.Equal("PaymentMissing", (await WhatsAppAttentionJourney.JsonAsync(missing, Ct)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Coexistence_resolves_the_number_from_the_account_and_company_options_list_active_companies()
    {
        var graph = new FakeGraph();
        await using var host = WhatsAppAttentionJourney.Host(factory, graph);
        using var client = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, client, Ct);
        var waba = "waba" + WhatsAppAttentionJourney.NewNumberId();
        using var created = await WhatsAppAttentionJourney.PostAsync(client, "/api/organization/whatsapp/numbers",
            new { code = "signup-code", wabaId = waba, coexistence = true }, Ct);
        Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
        Assert.True((await WhatsAppAttentionJourney.JsonAsync(created, Ct)).GetProperty("coexistence").GetBoolean());
        using var missing = await WhatsAppAttentionJourney.PostAsync(client, "/api/organization/whatsapp/numbers",
            new { code = "signup-code", wabaId = waba, coexistence = false }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);

        var company = await OrganizationJourney.CreateCompanyAsync(client, "Sucursal Centro", Ct);
        using var options = await client.GetAsync("/api/organization/whatsapp/numbers/company-options?search=Centro", Ct);
        var item = Assert.Single((await WhatsAppAttentionJourney.JsonAsync(options, Ct)).GetProperty("items").EnumerateArray());
        Assert.Equal((company, "Sucursal Centro"), (item.GetProperty("id").GetGuid(), item.GetProperty("name").GetString()));
    }

    [Fact]
    public async Task A_member_without_the_permission_gets_403_and_a_company_of_another_organization_is_not_found()
    {
        var graph = new FakeGraph();
        await using var host = WhatsAppAttentionJourney.Host(factory, graph);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenant) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        using var other = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, other, Ct);
        var foreignCompany = await OrganizationJourney.CreateCompanyAsync(other, "Ajena", Ct);
        using var foreign = await WhatsAppAttentionJourney.ConnectAsync(owner, WhatsAppAttentionJourney.NewNumberId(), Ct, companyId: foreignCompany);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.Equal(0, graph.Signups);

        using var member = WhatsAppAttentionJourney.Client(host);
        var account = await AccountJourney.RegisterAsync(host, member, Ct);
        await OrganizationJourney.AddActiveMemberAsync(factory, tenant, account.UserId, Ct);
        await AccountJourney.AuthorizeAsync(member, "business", Ct, tenant);
        using var forbidden = await member.GetAsync("/api/organization/whatsapp/numbers", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task Reconnecting_the_same_organization_number_in_place_preserves_channel_bot_and_conversations()
    {
        var graph = new FakeGraph { HasPayment = false };
        await using var host = WhatsAppAttentionJourney.Host(factory, graph);
        using var owner = WhatsAppAttentionJourney.Client(host);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var phoneNumberId = WhatsAppAttentionJourney.NewNumberId();

        using var initial = await WhatsAppAttentionJourney.ConnectAsync(owner, phoneNumberId, Ct);
        Assert.Equal(HttpStatusCode.Created, initial.StatusCode);
        var initialId = (await WhatsAppAttentionJourney.JsonAsync(initial, Ct)).GetProperty("id").GetGuid();

        using var botRead = await owner.GetAsync($"/api/organization/whatsapp/numbers/{initialId}/bot", Ct);
        var botBody = await WhatsAppAttentionJourney.JsonAsync(botRead, Ct);
        using (var botUpdate = await System.Net.Http.Json.HttpClientJsonExtensions.PutAsJsonAsync(owner,
            $"/api/organization/whatsapp/numbers/{initialId}/bot", new
            {
                welcome = "Bienvenida personalizada antes de reconectar",
                outOfHours = botBody.GetProperty("outOfHours").GetString(),
                schedule = botBody.GetProperty("schedule"),
                menu = botBody.GetProperty("menu"),
                askPromotions = false,
                offerAccountLink = false,
                employeesTeamId = (Guid?)null,
                version = botBody.GetProperty("version").GetUInt32(),
            }, Ct))
            Assert.Equal(HttpStatusCode.OK, botUpdate.StatusCode);

        var customerPhone = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, phoneNumberId, customerPhone, "Consulta abierta", Ct);

        var companyId = await OrganizationJourney.CreateCompanyAsync(owner, "Sucursal Reconectada", Ct);
        graph.Token = "graph-secret-token-rotated-9999";
        graph.VerifiedName = "Acme Reconectado";
        graph.HasPayment = true;

        using var reconnected = await WhatsAppAttentionJourney.ConnectAsync(owner, phoneNumberId, Ct, companyId: companyId);
        Assert.Equal(HttpStatusCode.Created, reconnected.StatusCode);
        var reconnectedBody = await WhatsAppAttentionJourney.JsonAsync(reconnected, Ct);
        Assert.Equal(initialId, reconnectedBody.GetProperty("id").GetGuid());
        Assert.Equal("Connected", reconnectedBody.GetProperty("status").GetString());
        Assert.Equal("Acme Reconectado", reconnectedBody.GetProperty("verifiedName").GetString());
        Assert.Equal(companyId, reconnectedBody.GetProperty("company").GetProperty("id").GetGuid());

        using var botAfter = await owner.GetAsync($"/api/organization/whatsapp/numbers/{initialId}/bot", Ct);
        Assert.Equal("Bienvenida personalizada antes de reconectar",
            (await WhatsAppAttentionJourney.JsonAsync(botAfter, Ct)).GetProperty("welcome").GetString());

        using var conversations = await owner.GetAsync("/api/organization/whatsapp/customers/conversations", Ct);
        var chatRow = Assert.Single((await WhatsAppAttentionJourney.JsonAsync(conversations, Ct))
            .GetProperty("conversations").GetProperty("items").EnumerateArray());
        Assert.Equal(initialId, chatRow.GetProperty("channel").GetProperty("id").GetGuid());
        Assert.False(chatRow.GetProperty("readOnly").GetBoolean());
    }

    [Fact]
    public async Task Disconnecting_unsubscribes_the_waba_only_for_its_last_active_number_and_never_blocks_on_meta_errors()
    {
        var graph = new FakeGraph();
        var logs = new CapturedLogs();
        await using var host = WhatsAppAttentionJourney.Host(factory, graph, logs);
        using var owner = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);

        var sharedWaba = "waba-shared-" + WhatsAppAttentionJourney.NewNumberId();
        var firstNumber = WhatsAppAttentionJourney.NewNumberId();
        var secondNumber = WhatsAppAttentionJourney.NewNumberId();

        using var firstResp = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/numbers",
            new { code = "code-1", phoneNumberId = firstNumber, wabaId = sharedWaba, coexistence = false }, Ct);
        var firstJson = await WhatsAppAttentionJourney.JsonAsync(firstResp, Ct);
        using var secondResp = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/numbers",
            new { code = "code-2", phoneNumberId = secondNumber, wabaId = sharedWaba, coexistence = false }, Ct);
        var secondJson = await WhatsAppAttentionJourney.JsonAsync(secondResp, Ct);

        // Desconectar el primero deja otro número activo en esa WABA: no se desuscribe la cuenta en Meta.
        using (var firstDisconnected = await owner.DeleteAsync(
            $"/api/organization/whatsapp/numbers/{firstJson.GetProperty("id").GetGuid()}?version={firstJson.GetProperty("version").GetUInt32()}", Ct))
            Assert.Equal(HttpStatusCode.NoContent, firstDisconnected.StatusCode);
        Assert.Empty(graph.Unsubscribed);

        // Desconectar el último activo de esa WABA sí llama a DELETE {wabaId}/subscribed_apps post-commit.
        using (var secondDisconnected = await owner.DeleteAsync(
            $"/api/organization/whatsapp/numbers/{secondJson.GetProperty("id").GetGuid()}?version={secondJson.GetProperty("version").GetUInt32()}", Ct))
            Assert.Equal(HttpStatusCode.NoContent, secondDisconnected.StatusCode);
        Assert.Equal([sharedWaba], graph.Unsubscribed.ToArray());

        // Si Meta rechaza o falla por red en la desuscripción post-commit, la desconexión local igual triunfa y nunca filtra el token.
        var failingNumber = WhatsAppAttentionJourney.NewNumberId();
        using var failingResp = await WhatsAppAttentionJourney.ConnectAsync(owner, failingNumber, Ct);
        var failingJson = await WhatsAppAttentionJourney.JsonAsync(failingResp, Ct);
        graph.ThrowOnUnsubscribe = true;
        using (var disconnectedOnThrow = await owner.DeleteAsync(
            $"/api/organization/whatsapp/numbers/{failingJson.GetProperty("id").GetGuid()}?version={failingJson.GetProperty("version").GetUInt32()}", Ct))
            Assert.Equal(HttpStatusCode.NoContent, disconnectedOnThrow.StatusCode);
        Assert.DoesNotContain(logs.Entries, entry => entry.Contains(WhatsAppAttentionJourney.Token, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Multi_number_coexistence_returns_202_and_step_two_connects_chosen_while_133005_and_mismatch_map_to_409()
    {
        var graph = new FakeGraph { QualityRating = WhatsAppQualityRating.Green };
        await using var host = WhatsAppAttentionJourney.Host(factory, graph);
        using var ownerA = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, ownerA, Ct);
        using var ownerB = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, ownerB, Ct);

        // Otro número perteneciente a B queda activo en su WABA; nunca se revela a A quién es el dueño.
        var takenNumber = WhatsAppAttentionJourney.NewNumberId();
        using (var takenResp = await WhatsAppAttentionJourney.PostAsync(ownerA, "/api/organization/whatsapp/numbers",
            new { code = "taken-code", phoneNumberId = takenNumber, wabaId = "waba-a-" + takenNumber, coexistence = false }, Ct))
            Assert.Equal(HttpStatusCode.Created, takenResp.StatusCode);

        var candidate1 = WhatsAppAttentionJourney.NewNumberId();
        var candidate2 = WhatsAppAttentionJourney.NewNumberId();
        graph.MultiNumbers =
        [
            (takenNumber, "+5491155550011", "Ocupado"),
            (candidate1, "+5491155550022", "Principal"),
            (candidate2, "+5491155550033", "Secundario"),
        ];

        // Paso 1: Coexistencia multi-número -> 202 Accepted sin suscribir ni registrar.
        using var step1 = await WhatsAppAttentionJourney.PostAsync(ownerB, "/api/organization/whatsapp/numbers",
            new { code = "code-multi", phoneNumberId = (string?)null, wabaId = "waba-b-multi", coexistence = true }, Ct);
        Assert.Equal(HttpStatusCode.Accepted, step1.StatusCode);
        var selection = await WhatsAppAttentionJourney.JsonAsync(step1, Ct);
        var token = selection.GetProperty("selectionToken").GetString()!;
        Assert.Equal("Cuenta verificada", selection.GetProperty("wabaName").GetString());
        var candidates = selection.GetProperty("candidates").EnumerateArray().ToArray();
        Assert.Equal(3, candidates.Length);
        Assert.True(candidates[0].GetProperty("alreadyConnected").GetBoolean());
        Assert.False(candidates[1].GetProperty("alreadyConnected").GetBoolean());
        Assert.False(graph.IsSubscribed("waba-b-multi"));

        // Elegir el tomado por otra org sigue respondiendo 409 WhatsApp.Number.AlreadyConnected.
        using (var conflict = await WhatsAppAttentionJourney.PostAsync(ownerB, "/api/organization/whatsapp/numbers",
            new { selectionToken = token, selectedPhoneNumberId = takenNumber }, Ct))
        {
            Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
            Assert.Equal(WhatsAppErrors.NumberAlreadyConnectedCode,
                (await WhatsAppAttentionJourney.JsonAsync(conflict, Ct)).GetProperty("code").GetString());
        }

        // Paso 2 válido con el candidato propio -> 201 Created.
        using var step2 = await WhatsAppAttentionJourney.PostAsync(ownerB, "/api/organization/whatsapp/numbers",
            new { selectionToken = token, selectedPhoneNumberId = candidate1 }, Ct);
        Assert.Equal(HttpStatusCode.Created, step2.StatusCode);
        var connected = await WhatsAppAttentionJourney.JsonAsync(step2, Ct);
        var channelId = connected.GetProperty("id").GetGuid();
        Assert.Equal(("Connected", "+5491155550022", "Green"),
            (connected.GetProperty("status").GetString(), connected.GetProperty("displayNumber").GetString(),
                connected.GetProperty("qualityRating").GetString()));
        Assert.True(graph.IsSubscribed("waba-b-multi"));

        // El paso 2 no puede sumar un número a reconectar que el paso 1 no selló: 400 WhatsApp.Number.SelectionInvalid.
        using (var unsealed = await WhatsAppAttentionJourney.PostAsync(ownerB, "/api/organization/whatsapp/numbers",
            new { selectionToken = token, selectedPhoneNumberId = candidate1, expectedChannelId = channelId }, Ct))
        {
            Assert.Equal(HttpStatusCode.BadRequest, unsealed.StatusCode);
            Assert.Equal(WhatsAppErrors.NumberSelectionInvalidCode,
                (await WhatsAppAttentionJourney.JsonAsync(unsealed, Ct)).GetProperty("code").GetString());
        }

        // ExpectedChannelId con otro candidato en paso 2 -> 409 WhatsApp.Number.ReconnectMismatch con selected/expected.
        using (var step1Reconnect = await WhatsAppAttentionJourney.PostAsync(ownerB, "/api/organization/whatsapp/numbers",
            new { code = "code-rec", phoneNumberId = (string?)null, wabaId = "waba-b-multi", coexistence = true, expectedChannelId = channelId }, Ct))
        {
            Assert.Equal(HttpStatusCode.Accepted, step1Reconnect.StatusCode);
            var recToken = (await WhatsAppAttentionJourney.JsonAsync(step1Reconnect, Ct)).GetProperty("selectionToken").GetString()!;
            using var mismatch = await WhatsAppAttentionJourney.PostAsync(ownerB, "/api/organization/whatsapp/numbers",
                new { selectionToken = recToken, selectedPhoneNumberId = candidate2, expectedChannelId = channelId }, Ct);
            Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);
            var err = await WhatsAppAttentionJourney.JsonAsync(mismatch, Ct);
            Assert.Equal(WhatsAppErrors.NumberReconnectMismatchCode, err.GetProperty("code").GetString());
            Assert.Equal(("+5491155550033", "+5491155550022"),
                (err.GetProperty("selectedNumber").GetString(), err.GetProperty("expectedNumber").GetString()));

            // Paso 2 con el esperado reconecta la fila existente: la sellada en el paso 1, aunque el pedido no la repita.
            using var matched = await WhatsAppAttentionJourney.PostAsync(ownerB, "/api/organization/whatsapp/numbers",
                new { selectionToken = recToken, selectedPhoneNumberId = candidate1 }, Ct);
            Assert.Equal(HttpStatusCode.Created, matched.StatusCode);
            Assert.Equal(channelId, (await WhatsAppAttentionJourney.JsonAsync(matched, Ct)).GetProperty("id").GetGuid());
        }

        // Error 133005 en /register -> 409 WhatsApp.Number.TwoStepVerification con { metaCode: "133005", displayNumber }.
        var pinPhone = WhatsAppAttentionJourney.NewNumberId();
        graph.MultiNumbers = null;
        graph.TwoStepVerification = true;
        graph.RegisteredPins[pinPhone] = "999999";
        using var twoStep = await WhatsAppAttentionJourney.PostAsync(ownerB, "/api/organization/whatsapp/numbers",
            new { code = "code-pin", phoneNumberId = pinPhone, wabaId = "waba-b-pin-" + pinPhone, coexistence = false }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, twoStep.StatusCode);
        var pinErr = await WhatsAppAttentionJourney.JsonAsync(twoStep, Ct);
        Assert.Equal(WhatsAppErrors.NumberTwoStepVerificationCode, pinErr.GetProperty("code").GetString());
        Assert.Equal("133005", pinErr.GetProperty("metaCode").GetString());
    }

    [Fact]
    public async Task Reconnecting_a_coexistence_number_whose_account_has_several_numbers_offers_it_as_free_and_keeps_its_channel()
    {
        var graph = new FakeGraph();
        await using var host = WhatsAppAttentionJourney.Host(factory, graph);
        using var owner = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var number = WhatsAppAttentionJourney.NewNumberId();
        var other = WhatsAppAttentionJourney.NewNumberId();
        var waba = "waba-coex-" + number;
        Guid channelId;
        uint version;
        using (var connected = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/numbers",
            new { code = "code-" + number, phoneNumberId = number, wabaId = waba, coexistence = true }, Ct))
        {
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
            var json = await WhatsAppAttentionJourney.JsonAsync(connected, Ct);
            (channelId, version) = (json.GetProperty("id").GetGuid(), json.GetProperty("version").GetUInt32());
        }
        graph.CheckFailure = WhatsAppErrors.NumberMetaRejected("190");
        using (var checkedNumber = await owner.PostAsJsonAsync($"/api/organization/whatsapp/numbers/{channelId}/check", new { version }, Ct))
            Assert.Equal("ReconnectRequired", (await WhatsAppAttentionJourney.JsonAsync(checkedNumber, Ct)).GetProperty("status").GetString());
        graph.CheckFailure = null;

        // La cuenta tiene dos números y Meta no dice cuál: el que se reconecta se ofrece libre, no como ya conectado.
        graph.MultiNumbers = [(number, WhatsAppAttentionJourney.NewPhone(), "Principal"), (other, WhatsAppAttentionJourney.NewPhone(), "Secundario")];
        using var step1 = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/numbers",
            new { code = "code-again-" + number, phoneNumberId = (string?)null, wabaId = waba, coexistence = true, expectedChannelId = channelId }, Ct);
        Assert.Equal(HttpStatusCode.Accepted, step1.StatusCode);
        var selection = await WhatsAppAttentionJourney.JsonAsync(step1, Ct);
        var candidates = selection.GetProperty("candidates").EnumerateArray()
            .ToDictionary(item => item.GetProperty("phoneNumberId").GetString()!, item => item.GetProperty("alreadyConnected").GetBoolean());
        Assert.Equal(new Dictionary<string, bool> { [number] = false, [other] = false }, candidates);

        using var step2 = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/numbers",
            new { selectionToken = selection.GetProperty("selectionToken").GetString(), selectedPhoneNumberId = number, expectedChannelId = channelId }, Ct);
        Assert.Equal(HttpStatusCode.Created, step2.StatusCode);
        var reconnected = await WhatsAppAttentionJourney.JsonAsync(step2, Ct);
        Assert.Equal((channelId, "Connected"), (reconnected.GetProperty("id").GetGuid(), reconnected.GetProperty("status").GetString()));
    }

    [Fact]
    public async Task Check_marks_reconnect_required_on_token_errors_heals_with_quality_and_home_pending_respects_precedence()
    {
        var graph = new FakeGraph { HasPayment = false };
        var templates = new FakeTemplates();
        await using var host = WhatsAppAttentionJourney.Host(factory, graph, templates: templates).WithFakeCloud();
        using var owner = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);

        // Conecta 3 números propios en WABAs separadas: A quedará ReconnectRequired, B Restricted, C PaymentMissing.
        var pnA = WhatsAppAttentionJourney.NewNumberId();
        var pnB = WhatsAppAttentionJourney.NewNumberId();
        var pnC = WhatsAppAttentionJourney.NewNumberId();
        using var respA = await WhatsAppAttentionJourney.ConnectAsync(owner, pnA, Ct);
        var jsonA = await WhatsAppAttentionJourney.JsonAsync(respA, Ct);
        var idA = jsonA.GetProperty("id").GetGuid();
        var versionA = jsonA.GetProperty("version").GetUInt32();
        graph.HasPayment = true;
        Guid idB;
        using (var respB = await WhatsAppAttentionJourney.ConnectAsync(owner, pnB, Ct))
        {
            Assert.Equal(HttpStatusCode.Created, respB.StatusCode);
            idB = (await WhatsAppAttentionJourney.JsonAsync(respB, Ct)).GetProperty("id").GetGuid();
        }
        graph.HasPayment = false;
        Guid idC;
        using (var respC = await WhatsAppAttentionJourney.ConnectAsync(owner, pnC, Ct))
        {
            Assert.Equal(HttpStatusCode.Created, respC.StatusCode);
            idC = (await WhatsAppAttentionJourney.JsonAsync(respC, Ct)).GetProperty("id").GetGuid();
        }

        // Restringe B y pone un mensaje entrante de A y B para validar permisos de respuesta libre vs plantilla.
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var customerA = WhatsAppAttentionJourney.NewPhone();
        var customerB = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, pnA, customerA, "Hola A", Ct);
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, pnB, customerB, "Hola B", Ct);

        // Meta devuelve 190 en /check de A -> responde 200 con status ReconnectRequired.
        graph.CheckFailure = WhatsAppErrors.NumberMetaRejected("190");
        using var checkedA = await owner.PostAsJsonAsync($"/api/organization/whatsapp/numbers/{idA}/check", new { version = versionA }, Ct);
        Assert.Equal(HttpStatusCode.OK, checkedA.StatusCode);
        var bodyA = await WhatsAppAttentionJourney.JsonAsync(checkedA, Ct);
        Assert.Equal("ReconnectRequired", bodyA.GetProperty("status").GetString());
        versionA = bodyA.GetProperty("version").GetUInt32();

        // Aplica restricción temporal en B por webhook.
        var expiresUnix = new DateTimeOffset(2099, 1, 1, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
        using (var webhookResp = await WhatsAppAttentionJourney.WebhookAsync(anonymous, JsonSerializer.Serialize(new
        {
            @object = "whatsapp_business_account",
            entry = new[] { new { id = "waba-" + pnB, changes = new[] { new { field = "account_update",
                value = new { @event = "ACCOUNT_RESTRICTION", restriction_info = new[] { new { restriction_type = "RESTRICTED_BIZ_INITIATED_MESSAGING", expiration = expiresUnix } } } } } } },
        }), Ct))
            Assert.Equal(HttpStatusCode.OK, webhookResp.StatusCode);

        // Inicio -> "Para resolver" lista los 3 grupos sin repetir canales: A solo en numberReconnectRequired, B solo en numberRestricted, C solo en numberPaymentMissing.
        var home = await WhatsAppAttentionJourney.JsonAsync(await owner.GetAsync("/api/home", Ct), Ct);
        var waGroups = home.GetProperty("pendingGroups").EnumerateArray()
            .Where(g => g.GetProperty("area").GetString() == "whatsapp")
            .ToArray();
        Assert.Equal(["numberPaymentMissing", "numberReconnectRequired", "numberRestricted"],
            waGroups.Select(g => g.GetProperty("kind").GetString()).Order(StringComparer.Ordinal).ToArray());
        Assert.All(waGroups, group => Assert.Equal(1, group.GetProperty("totalCount").GetInt32()));
        Assert.Equal(idA, waGroups.Single(g => g.GetProperty("kind").GetString() == "numberReconnectRequired")
            .GetProperty("items")[0].GetProperty("targetId").GetGuid());
        Assert.Equal(idB, waGroups.Single(g => g.GetProperty("kind").GetString() == "numberRestricted")
            .GetProperty("items")[0].GetProperty("targetId").GetGuid());
        Assert.Equal(idC, waGroups.Single(g => g.GetProperty("kind").GetString() == "numberPaymentMissing")
            .GetProperty("items")[0].GetProperty("targetId").GetGuid());

        // Lista de números expone contadores por estado.
        var list = await WhatsAppAttentionJourney.JsonAsync(await owner.GetAsync("/api/organization/whatsapp/numbers", Ct), Ct);
        Assert.Equal((1, 1, 1), (list.GetProperty("reconnectRequired").GetInt32(),
            list.GetProperty("restricted").GetInt32(), list.GetProperty("paymentMissing").GetInt32()));

        // Chat de A (ReconnectRequired) rechaza respuesta manual con 409 ConversationReconnectRequired.
        var chatsJson = await WhatsAppAttentionJourney.JsonAsync(await owner.GetAsync("/api/organization/whatsapp/customers/conversations", Ct), Ct);
        var chatA = chatsJson.GetProperty("conversations").GetProperty("items").EnumerateArray()
            .Single(item => item.GetProperty("displayNumber").GetString() == customerA).GetProperty("id").GetGuid();
        var chatB = chatsJson.GetProperty("conversations").GetProperty("items").EnumerateArray()
            .Single(item => item.GetProperty("displayNumber").GetString() == customerB).GetProperty("id").GetGuid();
        using (var blockedReply = await WhatsAppAttentionJourney.PostAsync(owner, $"/api/organization/whatsapp/customers/conversations/{chatA}/messages",
            new { text = "No debe salir" }, Ct))
        {
            Assert.Equal(HttpStatusCode.Conflict, blockedReply.StatusCode);
            Assert.Equal(WhatsAppErrors.ConversationReconnectRequiredCode,
                (await WhatsAppAttentionJourney.JsonAsync(blockedReply, Ct)).GetProperty("code").GetString());
        }

        // Chat de B (Restricted) permite respuesta libre dentro de la ventana, pero bloquea plantilla con 409 NumberRestricted.
        using (var freeReply = await WhatsAppAttentionJourney.PostAsync(owner, $"/api/organization/whatsapp/customers/conversations/{chatB}/messages",
            new { text = "Respuesta libre ok" }, Ct))
            Assert.Equal(HttpStatusCode.Created, freeReply.StatusCode);

        using var createdTpl = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/templates",
            new { name = "Aviso restr", category = "Utility", language = "es-AR", body = "Hola", variables = Array.Empty<object>() }, Ct);
        var templateId = (await WhatsAppAttentionJourney.JsonAsync(createdTpl, Ct)).GetProperty("id").GetGuid();
        await WhatsAppTemplateManagementTests.TemplateWebhookAsync(owner, "waba-" + pnB, "message_template_status_update",
            new { @event = "APPROVED", message_template_id = 1L, message_template_name = "aviso_restr", message_template_language = "es_AR", reason = "NONE" });
        using (var blockedTpl = await WhatsAppAttentionJourney.PostAsync(owner, $"/api/organization/whatsapp/customers/conversations/{chatB}/templates",
            new { templateId, variables = Array.Empty<string>() }, Ct))
        {
            Assert.Equal(HttpStatusCode.Conflict, blockedTpl.StatusCode);
            var err = await WhatsAppAttentionJourney.JsonAsync(blockedTpl, Ct);
            Assert.Equal(WhatsAppErrors.ConversationNumberRestrictedCode, err.GetProperty("code").GetString());
            Assert.True(err.TryGetProperty("restrictedUntilUtc", out _));
        }

        // /check sano de A con QualityRating Yellow la recupera a Connected.
        graph.CheckFailure = null;
        graph.HasPayment = true;
        graph.QualityRating = WhatsAppQualityRating.Yellow;
        using var healedA = await owner.PostAsJsonAsync($"/api/organization/whatsapp/numbers/{idA}/check", new { version = versionA }, Ct);
        Assert.Equal(HttpStatusCode.OK, healedA.StatusCode);
        var healedBody = await WhatsAppAttentionJourney.JsonAsync(healedA, Ct);
        Assert.Equal(("Connected", "Yellow"), (healedBody.GetProperty("status").GetString(), healedBody.GetProperty("qualityRating").GetString()));
    }

    [Fact]
    public async Task Corrupt_encrypted_token_on_check_is_transient_and_leaves_the_number_connected()
    {
        var graph = new FakeGraph();
        await using var host = WhatsAppAttentionJourney.Host(factory, graph);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var pn = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, pn, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var node = await WhatsAppAttentionJourney.JsonAsync(connected, Ct);
        var channelId = node.GetProperty("id").GetGuid();

        await using (var scope = host.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using (services.GetRequiredService<ITenantScope>().Enter(tenantId))
            {
                await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
                {
                    var db = services.GetRequiredService<ApplicationDbContext>();
                    var channel = await db.Set<WhatsAppChannel>().SingleAsync(c => c.Id == channelId, ct);
                    channel.ProtectSecrets([9, 9, 9, 9], null);
                    services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(
                        AuditActorKind.System, Guid.Empty, tenantId, "Corrupt WhatsApp token fixture",
                        services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
                    return Result.Success();
                }, CommitPolicy.OnSuccess, Ct);
            }
        }

        var reloaded = await WhatsAppAttentionJourney.JsonAsync(await owner.GetAsync($"/api/organization/whatsapp/numbers/{channelId}", Ct), Ct);
        using var checkedResp = await owner.PostAsJsonAsync($"/api/organization/whatsapp/numbers/{channelId}/check",
            new { version = reloaded.GetProperty("version").GetUInt32() }, Ct);
        // Un token que esta copia no abre es de sus claves, no de Meta: 503 como el envío, y el número no pide reconectar.
        Assert.Equal(HttpStatusCode.ServiceUnavailable, checkedResp.StatusCode);
        Assert.Equal(WhatsAppErrors.NumberMetaRejectedCode,
            (await WhatsAppAttentionJourney.JsonAsync(checkedResp, Ct)).GetProperty("code").GetString());
        var after = await WhatsAppAttentionJourney.JsonAsync(await owner.GetAsync($"/api/organization/whatsapp/numbers/{channelId}", Ct), Ct);
        Assert.Equal("Connected", after.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Counting_numbers_by_status_counts_in_sql_the_status_each_number_shows()
    {
        var commands = new ChannelCommands();
        await using var baseHost = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        await using var host = baseHost.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(commands))));
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var ids = new List<Guid>();
        for (var index = 0; index < 6; index++)
        {
            using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, WhatsAppAttentionJourney.NewNumberId(), Ct);
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
            ids.Add((await WhatsAppAttentionJourney.JsonAsync(connected, Ct)).GetProperty("id").GetGuid());
        }

        await using (var scope = host.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            using (services.GetRequiredService<ITenantScope>().Enter(tenantId))
            {
                await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
                {
                    var channels = await services.GetRequiredService<ApplicationDbContext>().Set<WhatsAppChannel>()
                        .Where(value => ids.Contains(value.Id)).ToDictionaryAsync(value => value.Id, ct);
                    // Conectado; sin medio de pago; para reconectar; restringido hasta mañana; restringido hasta hace una hora (se
                    // guardó «Restringido» y hoy se ve conectado) y restringido para siempre.
                    Assert.True(channels[ids[1]].ApplyPayment(false, nowUtc));
                    Assert.True(channels[ids[2]].MarkReconnectRequired());
                    Assert.True(channels[ids[3]].ApplyRestriction(false, nowUtc.AddDays(1), nowUtc));
                    Assert.True(channels[ids[4]].ApplyRestriction(false, nowUtc.AddHours(-1), nowUtc.AddHours(-2)));
                    Assert.True(channels[ids[5]].ApplyRestriction(true, null, nowUtc));
                    services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(
                        AuditActorKind.System, Guid.Empty, tenantId, "WhatsApp number status fixture", nowUtc));
                    return Result.Success();
                }, CommitPolicy.OnSuccess, Ct);
            }
        }

        await using (var scope = host.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using (services.GetRequiredService<ITenantScope>().Enter(tenantId))
            {
                var reader = services.GetRequiredService<IWhatsAppChannelReader>();
                commands.Target = services.GetRequiredService<ApplicationDbContext>();
                var counts = new Dictionary<WhatsAppNumberStatus, int>();
                foreach (var status in new[] { WhatsAppNumberStatus.Connected, WhatsAppNumberStatus.PaymentMissing,
                    WhatsAppNumberStatus.ReconnectRequired, WhatsAppNumberStatus.Restricted, WhatsAppNumberStatus.Disconnected })
                    counts[status] = await reader.CountOrganizationAsync(status, Ct);

                Assert.Equal((2, 1, 1, 2, 0), (counts[WhatsAppNumberStatus.Connected], counts[WhatsAppNumberStatus.PaymentMissing],
                    counts[WhatsAppNumberStatus.ReconnectRequired], counts[WhatsAppNumberStatus.Restricted],
                    counts[WhatsAppNumberStatus.Disconnected]));
                Assert.Equal(6, await reader.CountOrganizationAsync(null, Ct));
                // Cada conteo es un COUNT en la base, sin traer las filas para contarlas en memoria.
                Assert.Equal(6, commands.Texts.Count);
                Assert.All(commands.Texts, text => Assert.Contains("COUNT(", text, StringComparison.OrdinalIgnoreCase));
            }
        }
    }

    [Fact]
    public async Task Reconnecting_a_disconnected_number_reuses_its_stored_pin_only_for_the_same_organization()
    {
        var graph = new FakeGraph { TwoStepVerification = true };
        await using var host = WhatsAppAttentionJourney.Host(factory, graph);
        using var owner = WhatsAppAttentionJourney.Client(host);
        using var other = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, other, Ct);
        var phoneNumberId = WhatsAppAttentionJourney.NewNumberId();

        using var initial = await WhatsAppAttentionJourney.ConnectAsync(owner, phoneNumberId, Ct);
        Assert.Equal(HttpStatusCode.Created, initial.StatusCode);
        var initialJson = await WhatsAppAttentionJourney.JsonAsync(initial, Ct);
        var initialId = initialJson.GetProperty("id").GetGuid();
        var originalPin = graph.RegisteredPins[phoneNumberId];

        using (var disconnected = await owner.DeleteAsync(
            $"/api/organization/whatsapp/numbers/{initialId}?version={initialJson.GetProperty("version").GetUInt32()}", Ct))
            Assert.Equal(HttpStatusCode.NoContent, disconnected.StatusCode);

        // Otra Organización nunca recibe el PIN histórico del número desconectado: Meta lo pide y responde 133005.
        using (var otherAttempt = await WhatsAppAttentionJourney.ConnectAsync(other, phoneNumberId, Ct))
        {
            Assert.NotEqual(HttpStatusCode.Created, otherAttempt.StatusCode);
            Assert.Equal(WhatsAppErrors.NumberTwoStepVerificationCode,
                (await WhatsAppAttentionJourney.JsonAsync(otherAttempt, Ct)).GetProperty("code").GetString());
        }

        // La misma Organización sí reutiliza el PIN preservado al reconectar su número desconectado en un nuevo canal.
        using var reconnected = await WhatsAppAttentionJourney.ConnectAsync(owner, phoneNumberId, Ct);
        Assert.True(reconnected.StatusCode == HttpStatusCode.Created, await reconnected.Content.ReadAsStringAsync(Ct));
        var reconnectedId = (await WhatsAppAttentionJourney.JsonAsync(reconnected, Ct)).GetProperty("id").GetGuid();
        Assert.NotEqual(initialId, reconnectedId);
        Assert.Equal(originalPin, graph.RegisteredPins[phoneNumberId]);
    }

    /// <summary>Las consultas a los números que hace el contexto que se mide.</summary>
    private sealed class ChannelCommands : DbCommandInterceptor
    {
        public DbContext? Target { get; set; }

        public ConcurrentQueue<string> Texts { get; } = new();

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (Target is not null && ReferenceEquals(eventData.Context, Target)
                && command.CommandText.Contains("\"WhatsAppChannels\"", StringComparison.Ordinal))
                Texts.Enqueue(command.CommandText);
            return ValueTask.FromResult(result);
        }
    }
}
