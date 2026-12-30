using System.Collections.Concurrent;
using System.Data.Common;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Messaging;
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
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// E14 (B10, §3, §5, §6.6–6.9, §7, K1, decisiones 240/263/285 y ADR 0065): tarjetas <c>form</c> en el hilo del chat con y sin
/// <c>formrecords.read</c>, lectura en lote sin N+1, estados <c>Waiting</c>/<c>Answered</c>/<c>Unanswered</c> (sin worker) y
/// <c>Saving</c>/<c>Saved</c>/<c>Rejected</c> (con <c>OptionWithdrawn</c>)/<c>Late</c>/<c>Unrecognized</c> y aviso
/// <c>WhatsApp.Message.Unavailable</c> tras la retención del chat; <c>lastForm</c> en la fila del listado sin valores y conservando
/// <c>Unconfirmed</c> tras revisarse; tarjeta cifrada en <c>WhatsAppLinkedMessage.FormCard</c> y <c>lastForm</c> en «Mensajes» con
/// lectura vacía al copiar cifrado entre filas, aislamiento RLS, migración <c>WhatsAppFormCards</c> y ejemplos de contrato.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppFormCardsTests
{
    private const string FormsRoot = FormsTestData.Forms;
    private const string CustomersInbox = "/api/organization/whatsapp/customers";
    private const string CustomersListTemplate = CustomersInbox + "/conversations";
    private const string CustomersDetailTemplate = CustomersInbox + "/conversations/{id}";
    private const string CustomersReviewTemplate = CustomersInbox + "/conversations/{id}/messages/{messageId}/review";
    private const string PersonalListTemplate = "/api/me/whatsapp/conversations";
    private const string PersonalDetailTemplate = "/api/me/whatsapp/conversations/{id}";

    private static readonly JsonSerializerOptions FieldMapJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Chat_thread_cards_list_lastForm_states_permission_gating_batch_reads_message_unavailable_and_contract_examples()
    {
        // Base propia: el reloj arranca dos minutos atrás, y en la base de la colección los legales pueden estar sembrados con el
        // reloj real hace menos (FormPublicationsTests los siembra así), con lo que el registro no encontraría términos vigentes.
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        var recorder = new ContractExampleRecorder("whatsapp-form-cards.json");
        var sqlCounter = new SelectCounterInterceptor();
        var clock = new MonotonicTimeProvider(DateTimeOffset.FromUnixTimeSeconds(TimeProvider.System.GetUtcNow().ToUnixTimeSeconds() - 120));
        var graph = new FakeGraph();
        var flowClient = new PublishingFakeFlowClient();
        var cloud = new CapturingCloudHandler();
        await using var host = CreateHost(factory, graph, flowClient, cloud, sqlCounter, clock);

        using var anonymous = WhatsAppAttentionJourney.Client(host);
        using var ownerClient = WhatsAppAttentionJourney.Client(host);
        var (ownerAccount, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, ownerClient, Ct);
        await using (var naming = host.Services.CreateAsyncScope())
        {
            await naming.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users
                .Where(user => user.Id == ownerAccount.UserId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(user => user.DisplayName, "Lucía Fernández"), Ct);
        }
        await FormsTestData.EnableAsync(factory, tenantId);

        // Operador con permiso de atender Clientes pero SIN formrecords.read.
        using var colleagueNoRecordsRead = await MemberClientAsync(factory, host, tenantId, Permissions.WhatsApp.Customers);

        var phoneId = WhatsAppAttentionJourney.NewNumberId();
        string channelDisplayNumber;
        Guid channelId;
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(ownerClient, phoneId, Ct))
        {
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
            var connJson = await WhatsAppAttentionJourney.JsonAsync(connected, Ct);
            channelId = connJson.GetProperty("id").GetGuid();
            channelDisplayNumber = connJson.GetProperty("displayNumber").GetString()!;
        }

        // Activamos «Vincular mi cuenta» en el bot para grabar también los ejemplos reales de «Mensajes» personales.
        using (var botPut = await ownerClient.PutAsJsonAsync($"/api/organization/whatsapp/numbers/{channelId}/bot", BotPayload(), Ct))
        {
            Assert.Equal(HttpStatusCode.OK, botPut.StatusCode);
        }

        var orgName = await ReadTenantNameAsync(host.Services, tenantId);
        recorder.Replace(orgName, "La Clementina");
        recorder.Replace(channelDisplayNumber, "+5491155550100");
        if ((await ownerClient.GetFromJsonAsync<JsonElement>("/api/me", Ct)).TryGetProperty("displayName", out var ownerDisp)
            && ownerDisp.ValueKind == JsonValueKind.String
            && !string.IsNullOrEmpty(ownerDisp.GetString()))
        {
            recorder.Replace(ownerDisp.GetString()!, "Lucía Fernández");
        }
        recorder.Replace(ownerAccount.Email.Value, "lucia@example.test");

        // Publicamos formulario rico (7 tipos de pregunta, con catálogo manual que aporta código y detalle).
        var catalog = await CreateCatalogWithDetailAsync(factory, tenantId);
        var (formId, versionId, fieldMap) = await CreateAndPublishAllTypesFormAsync(ownerClient, host.Services, tenantId, catalog.Id);

        var shortKey = fieldMap.Single(f => f.Type == StructuredQuestionType.ShortText).Key;
        var longKey = fieldMap.Single(f => f.Type == StructuredQuestionType.LongText).Key;
        var numKey = fieldMap.Single(f => f.Type == StructuredQuestionType.Number).Key;
        var dateKey = fieldMap.Single(f => f.Type == StructuredQuestionType.Date).Key;
        var yesNoKey = fieldMap.Single(f => f.Type == StructuredQuestionType.YesNo).Key;
        var choiceKey = fieldMap.Single(f => f.Type == StructuredQuestionType.Choice).Key;
        var multiEntry = fieldMap.Single(f => f.Type == StructuredQuestionType.MultiChoice);
        var frioChoiceKey = multiEntry.Options!.Single(kv => kv.Value == "Frío").Key;
        var ruidoChoiceKey = multiEntry.Options!.Single(kv => kv.Value == "Ruido").Key;

        // Cliente vinculado que responderá el formulario y verá su propia tarjeta en «Mensajes».
        using var linkedPersonClient = WhatsAppAttentionJourney.Client(host);
        var linkedAccount = await AccountJourney.RegisterAsync(host, linkedPersonClient, Ct);
        var linkedPhone = WhatsAppAttentionJourney.NewPhone();
        recorder.Replace(linkedPhone, "+5491155550101");
        recorder.Replace(linkedAccount.Email.Value, "tomas@example.test");
        await VerifyPhoneAsync(factory.Services, linkedAccount.UserId, linkedPhone);

        await ReceiveTextAndDrainAsync(host, anonymous, phoneId, linkedPhone, "Hola, quiero vincular", clock.NextWebhookSecond());
        await ClickLinkAccountButtonAsync(host, anonymous, phoneId, linkedPhone, clock.NextWebhookSecond());
        var mainChatId = await FindChatIdAsync(ownerClient, CustomersInbox, linkedPhone);
        await SeparateBotRepliesAsync(host.Services, tenantId, mainChatId);

        // 1) Envío de formulario -> lastForm: { formName, state: "Sent" }, lastMessagePreview: null, y en el hilo state: "Waiting".
        clock.AdvanceSeconds(2);
        var (sentSessionId, sentMessageId, sentToken) = await SendFormAndExtractTokenAsync(
            ownerClient, host.Services, cloud, CustomersInbox, mainChatId, formId, versionId);

        using (var sentListRes = await ownerClient.GetAsync($"{CustomersInbox}/conversations?search={Uri.EscapeDataString(linkedPhone)}", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, sentListRes.StatusCode);
            var listBody = await recorder.RecordAsync("Conversación con formulario recién enviado", "GET", CustomersListTemplate, sentListRes, Ct);
            var row = Assert.Single(listBody.GetProperty("conversations").GetProperty("items").EnumerateArray());
            Assert.Equal(JsonValueKind.Null, row.GetProperty("lastMessagePreview").ValueKind);
            Assert.Equal("Visita a cliente", row.GetProperty("lastForm").GetProperty("formName").GetString());
            Assert.Equal("Sent", row.GetProperty("lastForm").GetProperty("state").GetString());
        }

        // 2) Cuando el outbox del formulario queda Uncertain («Sin confirmar», 240 y 285):
        //    - lastForm.state es "Unconfirmed";
        //    - revisar el mensaje marca reviewedByName/reviewedAtUtc sin reenviar, y lastForm.state SIGUE en "Unconfirmed".
        await SetMessageOutboxStatusAsync(host.Services, tenantId, sentMessageId, OutboxStatus.Uncertain);
        using (var uncListRes = await ownerClient.GetAsync($"{CustomersInbox}/conversations?search={Uri.EscapeDataString(linkedPhone)}", Ct))
        {
            var uncRow = Assert.Single((await WhatsAppAttentionJourney.JsonAsync(uncListRes, Ct))
                .GetProperty("conversations").GetProperty("items").EnumerateArray());
            Assert.Equal("Unconfirmed", uncRow.GetProperty("lastForm").GetProperty("state").GetString());
        }
        using (var reviewRes = await ownerClient.PostAsync($"{CustomersInbox}/conversations/{mainChatId}/messages/{sentMessageId}/review", content: null, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, reviewRes.StatusCode);
            var reviewedMsg = await recorder.RecordAsync("Revisar formulario sin confirmar", "POST", CustomersReviewTemplate, reviewRes, Ct);
            Assert.Equal("Uncertain", reviewedMsg.GetProperty("status").GetString());
            Assert.False(string.IsNullOrWhiteSpace(reviewedMsg.GetProperty("reviewedByName").GetString()));
            Assert.Equal("Waiting", reviewedMsg.GetProperty("form").GetProperty("state").GetString());
        }
        using (var afterReviewList = await ownerClient.GetAsync($"{CustomersInbox}/conversations?search={Uri.EscapeDataString(linkedPhone)}", Ct))
        {
            var afterRow = Assert.Single((await recorder.RecordAsync(
                "Fila sigue sin confirmar después de revisar el mensaje", "GET", CustomersListTemplate, afterReviewList, Ct))
                .GetProperty("conversations").GetProperty("items").EnumerateArray());
            Assert.Equal("Unconfirmed", afterRow.GetProperty("lastForm").GetProperty("state").GetString());
        }

        // Volvemos el envío a Sent para completar la respuesta del cliente.
        await SetMessageOutboxStatusAsync(host.Services, tenantId, sentMessageId, OutboxStatus.Sent);

        // 3) Capturamos la respuesta con todos los tipos (y una opcional vacía):
        //    - el mensaje saliente pasa a state: "Answered";
        //    - el entrante queda state: "Saved", displayNumber: "VIS-000001";
        //    - la fila muestra lastForm: { formName: "Visita a cliente", state: "Saved" }, lastMessagePreview: null y CERO valores;
        //    - quien NO tiene formrecords.read recibe canReadValues: false, values: null y solo el número;
        //    - «Mensajes» personal recibe lastForm: { formName: "Visita a cliente" } y la tarjeta propia con sus valores.
        var secretShortAnswer = "Ferretería Rosales Confidencial";
        var replyPayload = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["flow_token"] = sentToken,
            [shortKey] = secretShortAnswer,
            [longKey] = "",
            [numKey] = "12,5",
            [dateKey] = "2026-09-26",
            [yesNoKey] = "true",
            [choiceKey] = "o1",
            [multiEntry.Key] = new[] { ruidoChoiceKey, frioChoiceKey },
        });
        await SendNfmReplyWebhookAsync(
            host,
            anonymous,
            phoneId,
            linkedPhone,
            "wamid.b10.saved." + Guid.NewGuid().ToString("N"),
            replyPayload,
            clock.NextWebhookSecond());

        using (var savedListRes = await ownerClient.GetAsync($"{CustomersInbox}/conversations?search={Uri.EscapeDataString(linkedPhone)}", Ct))
        {
            var rawSavedList = await savedListRes.Content.ReadAsStringAsync(Ct);
            Assert.DoesNotContain(secretShortAnswer, rawSavedList, StringComparison.Ordinal);
            Assert.DoesNotContain("Seguimiento", rawSavedList, StringComparison.Ordinal);
            var savedListBody = await recorder.RecordAsync("Conversación con respuesta guardada sin valores en la fila", "GET", CustomersListTemplate, savedListRes, Ct);
            var savedRow = Assert.Single(savedListBody.GetProperty("conversations").GetProperty("items").EnumerateArray());
            Assert.Equal(JsonValueKind.Null, savedRow.GetProperty("lastMessagePreview").ValueKind);
            Assert.Equal("Saved", savedRow.GetProperty("lastForm").GetProperty("state").GetString());
            Assert.Equal("Visita a cliente", savedRow.GetProperty("lastForm").GetProperty("formName").GetString());
        }

        // Vista en español con formrecords.read:
        using (var detailOwnerEs = await GetWithLanguageAsync(ownerClient, $"{CustomersInbox}/conversations/{mainChatId}", "es-AR"))
        {
            Assert.Equal(HttpStatusCode.OK, detailOwnerEs.StatusCode);
            var detailBody = await recorder.RecordAsync("Hilo con formulario respondido y valores visibles", "GET", CustomersDetailTemplate, detailOwnerEs, Ct);
            var msgs = detailBody.GetProperty("messages").GetProperty("items").EnumerateArray().ToArray();

            var inboundSaved = msgs.Single(m => m.GetProperty("kind").GetString() == "Form" && m.GetProperty("direction").GetString() == "Inbound");
            var formCard = inboundSaved.GetProperty("form");
            Assert.Equal("Saved", formCard.GetProperty("state").GetString());
            Assert.Equal("VIS-000001", formCard.GetProperty("displayNumber").GetString());
            Assert.True(formCard.GetProperty("canReadValues").GetBoolean());
            Assert.Equal(formId, formCard.GetProperty("formId").GetGuid());
            Assert.NotEqual(Guid.Empty, formCard.GetProperty("recordId").GetGuid());
            Assert.Empty(formCard.GetProperty("files").EnumerateArray());
            Assert.Equal(JsonValueKind.Null, formCard.GetProperty("errorCode").ValueKind);

            var vals = formCard.GetProperty("values").EnumerateArray().ToArray();
            Assert.Equal(7, vals.Length);
            Assert.Equal(secretShortAnswer, vals[0].GetProperty("value").GetString());
            Assert.Equal(JsonValueKind.Null, vals[1].GetProperty("value").ValueKind);
            Assert.Equal("12,5", vals[2].GetProperty("value").GetString());
            Assert.Equal("2026-09-26", vals[3].GetProperty("value").GetString());
            Assert.Equal("Sí", vals[4].GetProperty("value").GetString());
            Assert.Equal("Seguimiento", vals[5].GetProperty("value").GetString());
            Assert.Equal("SEG", vals[5].GetProperty("code").GetString());
            Assert.Equal("Prioridad alta", vals[5].GetProperty("detail").GetString());
            Assert.Equal("Motivos de visita", vals[5].GetProperty("catalogName").GetString());
            Assert.Equal(["Ruido", "Frío"], vals[6].GetProperty("value").EnumerateArray().Select(x => x.GetString()).ToArray());

            var outboundAnswered = msgs.Single(m => m.GetProperty("id").GetGuid() == sentMessageId);
            Assert.Equal("Answered", outboundAnswered.GetProperty("form").GetProperty("state").GetString());
        }

        // Vista en inglés: «Yes» y «12.5».
        using (var detailOwnerEn = await GetWithLanguageAsync(ownerClient, $"{CustomersInbox}/conversations/{mainChatId}", "en-US"))
        {
            var detailEn = await WhatsAppAttentionJourney.JsonAsync(detailOwnerEn, Ct);
            var inboundEn = detailEn.GetProperty("messages").GetProperty("items").EnumerateArray()
                .Single(m => m.GetProperty("kind").GetString() == "Form" && m.GetProperty("direction").GetString() == "Inbound");
            var valsEn = inboundEn.GetProperty("form").GetProperty("values").EnumerateArray().ToArray();
            Assert.Equal("12.5", valsEn[2].GetProperty("value").GetString());
            Assert.Equal("Yes", valsEn[4].GetProperty("value").GetString());
        }

        // Vista SIN formrecords.read: canReadValues: false, values: null y CERO valores en el JSON.
        using (var detailNoPerm = await colleagueNoRecordsRead.GetAsync($"{CustomersInbox}/conversations/{mainChatId}", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, detailNoPerm.StatusCode);
            var rawNoPerm = await detailNoPerm.Content.ReadAsStringAsync(Ct);
            Assert.DoesNotContain(secretShortAnswer, rawNoPerm, StringComparison.Ordinal);
            Assert.DoesNotContain("Prioridad alta", rawNoPerm, StringComparison.Ordinal);
            var noPermBody = await recorder.RecordAsync("Hilo con respuesta guardada sin permiso formrecords.read", "GET", CustomersDetailTemplate, detailNoPerm, Ct);
            var inboundMasked = noPermBody.GetProperty("messages").GetProperty("items").EnumerateArray()
                .Single(m => m.GetProperty("kind").GetString() == "Form" && m.GetProperty("direction").GetString() == "Inbound");
            Assert.Equal("Saved", inboundMasked.GetProperty("form").GetProperty("state").GetString());
            Assert.Equal("VIS-000001", inboundMasked.GetProperty("form").GetProperty("displayNumber").GetString());
            Assert.False(inboundMasked.GetProperty("form").GetProperty("canReadValues").GetBoolean());
            var maskedForm = inboundMasked.GetProperty("form");
            Assert.Equal(JsonValueKind.Null, maskedForm.GetProperty("values").ValueKind);
            Assert.False(maskedForm.TryGetProperty("formId", out _));
            Assert.False(maskedForm.TryGetProperty("recordId", out _));
            Assert.False(maskedForm.TryGetProperty("files", out _));
        }

        // Deshabilitar Formularios no deshabilita WhatsApp ni elimina el historial anterior del chat.
        using (var platform = WhatsAppAttentionJourney.Client(host))
        {
            var account = await AccountJourney.RegisterAsync(host, platform, Ct);
            await PlatformOperators.GrantAsync(host.Services, account.UserId, PlatformOperators.All, Ct);
            await AccountJourney.AuthorizeAsync(platform, "platform", Ct);
            var featuresPath = $"/api/platform/tenants/{tenantId:D}/features";
            var features = await platform.GetFromJsonAsync<JsonElement>(featuresPath, Ct);
            var forms = Assert.Single(features.EnumerateArray(), feature => feature.GetProperty("key").GetString() == "forms");
            var version = await SetFormsFeatureAsync(platform, featuresPath, false, forms.GetProperty("version").GetUInt32());

            var historical = await ownerClient.GetFromJsonAsync<JsonElement>($"{CustomersInbox}/conversations/{mainChatId}", Ct);
            var inbound = Assert.Single(historical.GetProperty("messages").GetProperty("items").EnumerateArray(),
                message => message.GetProperty("kind").GetString() == "Form" && message.GetProperty("direction").GetString() == "Inbound");
            var card = inbound.GetProperty("form");
            Assert.Equal("VIS-000001", card.GetProperty("displayNumber").GetString());
            Assert.Equal(secretShortAnswer, card.GetProperty("values")[0].GetProperty("value").GetString());
            Assert.False(card.TryGetProperty("formId", out _));
            Assert.False(card.TryGetProperty("recordId", out _));
            Assert.False(card.TryGetProperty("files", out _));

            await SetFormsFeatureAsync(platform, featuresPath, true, version);
        }

        // «Mensajes» en el perfil personal del cliente vinculado:
        Guid linkId;
        using (var personalListRes = await linkedPersonClient.GetAsync(PersonalListTemplate, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, personalListRes.StatusCode);
            var personalList = await recorder.RecordAsync("Listado de Mensajes personales con respuesta propia", "GET", PersonalListTemplate, personalListRes, Ct);
            var personalRow = Assert.Single(personalList.GetProperty("items").EnumerateArray());
            linkId = personalRow.GetProperty("id").GetGuid();
            Assert.Equal(JsonValueKind.Null, personalRow.GetProperty("lastMessagePreview").ValueKind);
            Assert.Equal("Visita a cliente", personalRow.GetProperty("lastForm").GetProperty("formName").GetString());
        }
        using (var personalDetailRes = await linkedPersonClient.GetAsync($"/api/me/whatsapp/conversations/{linkId}", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, personalDetailRes.StatusCode);
            var personalDetail = await recorder.RecordAsync("Conversación personal con tarjeta enviada y respuesta propia", "GET", PersonalDetailTemplate, personalDetailRes, Ct);
            var pMsgs = personalDetail.GetProperty("messages").GetProperty("items").EnumerateArray().ToArray();
            var pReply = pMsgs.Single(m => m.GetProperty("kind").GetString() == "Form" && m.GetProperty("direction").GetString() == "Inbound");
            Assert.Equal("Saved", pReply.GetProperty("form").GetProperty("state").GetString());
            Assert.Equal("VIS-000001", pReply.GetProperty("form").GetProperty("displayNumber").GetString());
            var personalForm = pReply.GetProperty("form");
            Assert.True(personalForm.GetProperty("canReadValues").GetBoolean());
            Assert.False(personalForm.TryGetProperty("formId", out _));
            Assert.False(personalForm.TryGetProperty("recordId", out _));
            Assert.False(personalForm.TryGetProperty("files", out _));
            Assert.Equal(secretShortAnswer, pReply.GetProperty("form").GetProperty("values")[0].GetProperty("value").GetString());

            var pSent = pMsgs.Single(m => m.GetProperty("kind").GetString() == "Form" && m.GetProperty("direction").GetString() == "Outbound");
            Assert.Equal("Answered", pSent.GetProperty("form").GetProperty("state").GetString());
        }

        // 4) Prueba de lectura por lote (sin N+1): capturamos 4 respuestas más (5 guardadas en total en la misma página)
        //    y verificamos que GET /conversations/{id} ejecute exactamente 1 consulta a FormRecords y 1 a FormCatalogs.
        for (var i = 0; i < 4; i++)
        {
            clock.AdvanceSeconds(2);
            var (_, _, extraToken) = await SendFormAndExtractTokenAsync(ownerClient, host.Services, cloud, CustomersInbox, mainChatId, formId, versionId);
            var extraPayload = JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["flow_token"] = extraToken,
                [shortKey] = $"Cliente lote {i + 2}",
                [numKey] = "10",
                [dateKey] = "2026-09-27",
                [yesNoKey] = "false",
                [choiceKey] = "o2",
                [multiEntry.Key] = new[] { frioChoiceKey },
            });
            await SendNfmReplyWebhookAsync(
                host,
                anonymous,
                phoneId,
                linkedPhone,
                "wamid.b10.batch." + Guid.NewGuid().ToString("N"),
                extraPayload,
                clock.NextWebhookSecond());
        }

        sqlCounter.Reset();
        sqlCounter.Enabled = true;
        using (var batchRes = await ownerClient.GetAsync($"{CustomersInbox}/conversations/{mainChatId}?pageSize=50", Ct))
        {
            sqlCounter.Enabled = false;
            Assert.Equal(HttpStatusCode.OK, batchRes.StatusCode);
            var batchJson = await WhatsAppAttentionJourney.JsonAsync(batchRes, Ct);
            var savedCards = batchJson.GetProperty("messages").GetProperty("items").EnumerateArray()
                .Where(m => m.GetProperty("kind").GetString() == "Form" && m.GetProperty("direction").GetString() == "Inbound")
                .ToArray();
            Assert.Equal(5, savedCards.Length);
            Assert.Equal(1, sqlCounter.CountSelects("\"FormRecords\""));
            Assert.Equal(1, sqlCounter.CountSelects("\"FormCatalogs\""));
            Assert.Equal(1, sqlCounter.CountSelects("\"WhatsAppFlowSessions\" AND \"RecordId\" IS NOT NULL", substring: "\"RecordId\" IS NOT NULL"));
        }

        // 5) Resto de estados en otro chat: Unanswered (vencido sin respuesta, sin worker), SendFailed, OptionWithdrawn, Late, Saving y Unrecognized.
        var statesPhone = WhatsAppAttentionJourney.NewPhone();
        recorder.Replace(statesPhone, "+5491155550102");
        await ReceiveTextAndDrainAsync(host, anonymous, phoneId, statesPhone, "Hola estados", clock.NextWebhookSecond());
        var statesChatId = await FindChatIdAsync(ownerClient, CustomersInbox, statesPhone);

        // 5a) Unanswered calculado al leer cuando ExpiresAtUtc ya pasó sin respuesta ni worker:
        clock.AdvanceSeconds(2);
        var (unansweredSessionId, _, _) = await SendFormAndExtractTokenAsync(ownerClient, host.Services, cloud, CustomersInbox, statesChatId, formId, versionId);
        await ExpireSessionInPastAsync(factory.AdminConnectionString, tenantId, unansweredSessionId);

        // 5b) SendFailed cuando falla el envío saliente:
        clock.AdvanceSeconds(2);
        var (_, failedMsgId, _) = await SendFormAndExtractTokenAsync(ownerClient, host.Services, cloud, CustomersInbox, statesChatId, formId, versionId);
        await SetMessageOutboxStatusAsync(host.Services, tenantId, failedMsgId, OutboxStatus.Failed, "WhatsApp.Send.Undeliverable");
        using (var failedListRes = await ownerClient.GetAsync($"{CustomersInbox}/conversations?search={Uri.EscapeDataString(statesPhone)}", Ct))
        {
            var failedRow = Assert.Single((await WhatsAppAttentionJourney.JsonAsync(failedListRes, Ct))
                .GetProperty("conversations").GetProperty("items").EnumerateArray());
            Assert.Equal("SendFailed", failedRow.GetProperty("lastForm").GetProperty("state").GetString());
        }

        // 5c) OptionWithdrawn (opción manual dada de baja después de mandar): Rejected con errorFieldLabel de la pregunta y lastForm NotSaved.
        clock.AdvanceSeconds(2);
        var (_, _, withdrawnToken) = await SendFormAndExtractTokenAsync(ownerClient, host.Services, cloud, CustomersInbox, statesChatId, formId, versionId);
        await DeactivateCatalogOptionByCodeAsync(factory, tenantId, catalog.Id, "SEG");
        await SendNfmReplyWebhookAsync(
            host,
            anonymous,
            phoneId,
            statesPhone,
            "wamid.b10.withdrawn." + Guid.NewGuid().ToString("N"),
            JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["flow_token"] = withdrawnToken,
                [shortKey] = "Intento con opción baja",
                [numKey] = "5",
                [dateKey] = "2026-09-28",
                [yesNoKey] = "true",
                [choiceKey] = "o1",
                [multiEntry.Key] = new[] { frioChoiceKey },
            }),
            clock.NextWebhookSecond());
        using (var notSavedListRes = await ownerClient.GetAsync($"{CustomersInbox}/conversations?search={Uri.EscapeDataString(statesPhone)}", Ct))
        {
            var notSavedRow = Assert.Single((await WhatsAppAttentionJourney.JsonAsync(notSavedListRes, Ct))
                .GetProperty("conversations").GetProperty("items").EnumerateArray());
            Assert.Equal("NotSaved", notSavedRow.GetProperty("lastForm").GetProperty("state").GetString());
        }

        // 5d) Late (respuesta llegada después de ExpiresAtUtc):
        clock.AdvanceSeconds(2);
        var (lateSessionId, _, lateToken) = await SendFormAndExtractTokenAsync(ownerClient, host.Services, cloud, CustomersInbox, statesChatId, formId, versionId);
        await ExpireSessionInPastAsync(factory.AdminConnectionString, tenantId, lateSessionId);
        await SendNfmReplyWebhookAsync(
            host,
            anonymous,
            phoneId,
            statesPhone,
            "wamid.b10.late." + Guid.NewGuid().ToString("N"),
            JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["flow_token"] = lateToken,
                [shortKey] = "Tarde",
                [numKey] = "1",
                [dateKey] = "2026-09-28",
                [yesNoKey] = "false",
                [choiceKey] = "o2",
                [multiEntry.Key] = new[] { frioChoiceKey },
            }),
            clock.NextWebhookSecond());

        // 5e) Unrecognized (nfm_reply sin sesión conocida) -> lastForm: { formName: null, state: "Unrecognized" }:
        await SendNfmReplyWebhookAsync(
            host,
            anonymous,
            phoneId,
            statesPhone,
            "wamid.b10.unrec." + Guid.NewGuid().ToString("N"),
            "{\"flow_token\":\"token-desconocido\"}",
            clock.NextWebhookSecond());
        using (var unrecListRes = await ownerClient.GetAsync($"{CustomersInbox}/conversations?search={Uri.EscapeDataString(statesPhone)}", Ct))
        {
            var unrecRow = Assert.Single((await WhatsAppAttentionJourney.JsonAsync(unrecListRes, Ct))
                .GetProperty("conversations").GetProperty("items").EnumerateArray());
            Assert.Equal("Unrecognized", unrecRow.GetProperty("lastForm").GetProperty("state").GetString());
            Assert.Equal(JsonValueKind.Null, unrecRow.GetProperty("lastForm").GetProperty("formName").ValueKind);
        }

        // 5f) Saving (sesión Pending con mensaje entrante ya asociado mientras se reintenta la captura):
        clock.AdvanceSeconds(2);
        var (savingSessionId, _, _) = await SendFormAndExtractTokenAsync(ownerClient, host.Services, cloud, CustomersInbox, statesChatId, formId, versionId);
        clock.AdvanceSeconds(2);
        await AttachPendingInboundFormAsync(host.Services, tenantId, statesChatId, savingSessionId);
        using (var savingListRes = await ownerClient.GetAsync($"{CustomersInbox}/conversations?search={Uri.EscapeDataString(statesPhone)}", Ct))
        {
            var savingRow = Assert.Single((await WhatsAppAttentionJourney.JsonAsync(savingListRes, Ct))
                .GetProperty("conversations").GetProperty("items").EnumerateArray());
            Assert.Equal("Saving", savingRow.GetProperty("lastForm").GetProperty("state").GetString());
        }

        using (var statesDetailRes = await ownerClient.GetAsync($"{CustomersInbox}/conversations/{statesChatId}?pageSize=50", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, statesDetailRes.StatusCode);
            var statesDetail = await recorder.RecordAsync(
                "Hilo con estados vencido sin respuesta, fallido, opción dada de baja, tardío, no reconocido y guardando",
                "GET",
                CustomersDetailTemplate,
                statesDetailRes,
                Ct);
            var items = statesDetail.GetProperty("messages").GetProperty("items").EnumerateArray().ToArray();

            Assert.Contains(items, m => m.GetProperty("kind").GetString() == "Form"
                && m.GetProperty("form").GetProperty("sessionId").ValueKind == JsonValueKind.String
                && m.GetProperty("form").GetProperty("sessionId").GetGuid() == unansweredSessionId
                && m.GetProperty("form").GetProperty("state").GetString() == "Unanswered");

            var withdrawnCard = items.Single(m => m.GetProperty("kind").GetString() == "Form"
                && m.GetProperty("direction").GetString() == "Inbound"
                && m.GetProperty("form").GetProperty("state").GetString() == "Rejected").GetProperty("form");
            Assert.Equal(FormRecordErrors.OptionWithdrawnCode, withdrawnCard.GetProperty("errorCode").GetString());
            Assert.Equal("Motivo", withdrawnCard.GetProperty("errorFieldLabel").GetString());

            Assert.Contains(items, m => m.GetProperty("kind").GetString() == "Form"
                && m.GetProperty("form").GetProperty("state").GetString() == "Late"
                && m.GetProperty("form").GetProperty("errorCode").GetString() == WhatsAppErrors.FlowSessionExpiredCode);

            Assert.Contains(items, m => m.GetProperty("kind").GetString() == "Form"
                && m.GetProperty("form").GetProperty("state").GetString() == "Unrecognized");

            Assert.Contains(items, m => m.GetProperty("kind").GetString() == "Form"
                && m.GetProperty("form").GetProperty("state").GetString() == "Saving");
        }

        // 6) Estado s7 (WA-Chats-Respuesta): cuando la retención de chats purga los mensajes vencidos de mainChatId,
        //    el texto del envío queda en null, pero FormRecord persiste y la tarjeta Saved informa WhatsApp.Message.Unavailable.
        await AgeChatMessagesForRetentionAsync(factory.AdminConnectionString, tenantId, mainChatId, days: 120);
        // El límite de lectura ya rige aunque el job no haya vaciado todavía los mensajes.
        var expired = await colleagueNoRecordsRead.GetFromJsonAsync<JsonElement>(
            $"{CustomersInbox}/conversations/{mainChatId}?pageSize=50", Ct);
        Assert.DoesNotContain(secretShortAnswer, expired.GetRawText(), StringComparison.Ordinal);
        var receipts = expired.GetProperty("messages").GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(5, receipts.Length);
        Assert.All(receipts, receipt =>
        {
            Assert.Equal("Form", receipt.GetProperty("kind").GetString());
            Assert.Equal("Inbound", receipt.GetProperty("direction").GetString());
            Assert.Equal(JsonValueKind.Null, receipt.GetProperty("text").ValueKind);
            Assert.False(receipt.TryGetProperty("file", out _));
            Assert.False(receipt.TryGetProperty("location", out _));
            var form = receipt.GetProperty("form");
            Assert.Equal("Saved", form.GetProperty("state").GetString());
            Assert.Equal(WhatsAppErrors.MessageUnavailableCode, form.GetProperty("errorCode").GetString());
            Assert.False(form.GetProperty("canReadValues").GetBoolean());
            Assert.Equal(JsonValueKind.Null, form.GetProperty("values").ValueKind);
            Assert.False(form.TryGetProperty("recordId", out _));
            Assert.False(form.TryGetProperty("files", out _));
        });

        await RunOrganizationChatRetentionAsync(host.Services, tenantId);

        using (var afterRetentionDetail = await ownerClient.GetAsync($"{CustomersInbox}/conversations/{mainChatId}?pageSize=50", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, afterRetentionDetail.StatusCode);
            var retainedBody = await recorder.RecordAsync(
                "Hilo cuando el mensaje de WhatsApp venció por retención y la respuesta sigue guardada",
                "GET",
                CustomersDetailTemplate,
                afterRetentionDetail,
                Ct);
            var firstSaved = retainedBody.GetProperty("messages").GetProperty("items").EnumerateArray()
                .Single(m => m.GetProperty("kind").GetString() == "Form"
                    && m.GetProperty("direction").GetString() == "Inbound"
                    && m.GetProperty("form").GetProperty("displayNumber").GetString() == "VIS-000001");
            Assert.Equal("Saved", firstSaved.GetProperty("form").GetProperty("state").GetString());
            Assert.Equal(WhatsAppErrors.MessageUnavailableCode, firstSaved.GetProperty("form").GetProperty("errorCode").GetString());
            Assert.Equal(secretShortAnswer, firstSaved.GetProperty("form").GetProperty("values")[0].GetProperty("value").GetString());
        }

        recorder.Publish();
    }

    [Fact]
    public async Task Logical_form_card_shares_only_the_verified_persons_encrypted_receipt_and_gates_organization_values()
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        var cloud = new CapturingCloudHandler();
        var clock = new MonotonicTimeProvider(TimeProvider.System.GetUtcNow().AddMinutes(-2));
        await using var host = CreateHost(factory, new FakeGraph(), new PublishingFakeFlowClient(), cloud, clock: clock);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (ownerAccount, tenant) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        await FormsTestData.EnableAsync(factory, tenant);
        using var otherOperator = await MemberClientAsync(factory, host, tenant, Permissions.WhatsApp.Customers);

        var phoneNumber = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, phoneNumber, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var connectedInfo = await WhatsAppAttentionJourney.JsonAsync(connected, Ct);
        var channelId = connectedInfo.GetProperty("id").GetGuid();
        using var bot = await owner.PutAsJsonAsync($"/api/organization/whatsapp/numbers/{channelId}/bot", BotPayload(), Ct);
        Assert.Equal(HttpStatusCode.OK, bot.StatusCode);

        var blockAlias = Guid.CreateVersion7();
        object[] questions =
        [
            new { type = "Rows", label = "Productos", required = true, clientFieldId = blockAlias, rows = new { minRows = 2, maxRows = 2 } },
            new { type = "ShortText", label = "Nombre", rowsOf = blockAlias, required = false, maxLength = 80 },
            new
            {
                type = "Calculation", label = "Total", required = false,
                calculation = new { tokens = new[] { new { kind = "number", value = "12.25" } }, currency = "USD", decimals = 2 },
            },
        ];
        var (formId, versionId, fieldMap) = await CreateAndPublishAsync(owner, host.Services, tenant, "Pedido de prueba", "PED", questions);
        var firstItem = Assert.Single(fieldMap, field => field.Key.EndsWith("_r1", StringComparison.Ordinal));

        using var person = WhatsAppAttentionJourney.Client(host);
        var account = await AccountJourney.RegisterAsync(host, person, Ct);
        var personalTenant = (await person.GetFromJsonAsync<JsonElement>("/api/me", Ct)).GetProperty("activeTenantId").GetGuid();
        using var otherPerson = WhatsAppAttentionJourney.Client(host);
        await AccountJourney.RegisterAsync(host, otherPerson, Ct);
        var phone = WhatsAppAttentionJourney.NewPhone();
        await VerifyPhoneAsync(factory.Services, account.UserId, phone);
        await ReceiveTextAndDrainAsync(host, anonymous, phoneNumber, phone, "Quiero vincular", clock.NextWebhookSecond());
        await ClickLinkAccountButtonAsync(host, anonymous, phoneNumber, phone, clock.NextWebhookSecond());
        await ReceiveTextAndDrainAsync(host, anonymous, phoneNumber, phone, "Mensaje común", clock.NextWebhookSecond());
        var chatId = await FindChatIdAsync(owner, CustomersInbox, phone);
        await SeparateBotRepliesAsync(host.Services, tenant, chatId);

        clock.AdvanceSeconds(2);
        var (_, _, token) = await SendFormAndExtractTokenAsync(owner, host.Services, cloud, CustomersInbox, chatId, formId, versionId);
        const string privateItem = "Un ítem del pedido E19";
        var payload = JsonSerializer.Serialize(new Dictionary<string, object?> { ["flow_token"] = token, [firstItem.Key] = privateItem });
        await SendNfmReplyWebhookAsync(host, anonymous, phoneNumber, phone, "wamid.e19.card." + Guid.NewGuid().ToString("N"), payload,
            clock.NextWebhookSecond());

        var customerList = await person.GetFromJsonAsync<JsonElement>(PersonalListTemplate, Ct);
        var linkId = Assert.Single(customerList.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid();
        var personalUrl = $"/api/me/whatsapp/conversations/{linkId}";
        var own = SavedCard(await person.GetFromJsonAsync<JsonElement>(personalUrl, Ct));
        var orgUrl = $"{CustomersInbox}/conversations/{chatId}";
        var organization = SavedCard(await owner.GetFromJsonAsync<JsonElement>(orgUrl, Ct));
        var redacted = SavedCard(await otherOperator.GetFromJsonAsync<JsonElement>(orgUrl, Ct));
        using var otherRead = await otherPerson.GetAsync(personalUrl, Ct);
        Assert.Equal(HttpStatusCode.NotFound, otherRead.StatusCode);

        foreach (var card in new[] { own, organization })
        {
            var values = card.GetProperty("values").EnumerateArray().ToArray();
            Assert.Equal(2, values.Length);
            Assert.Equal("Rows", values[0].GetProperty("type").GetString());
            Assert.Equal([privateItem, ""], values[0].GetProperty("value").EnumerateArray().Select(value => value.GetString()));
            Assert.Equal("Calculation", values[1].GetProperty("type").GetString());
            Assert.Contains('$', values[1].GetProperty("value").GetString()!);
        }

        Assert.Equal("PED-000001", redacted.GetProperty("displayNumber").GetString());
        Assert.False(redacted.GetProperty("canReadValues").GetBoolean());
        Assert.Equal(JsonValueKind.Null, redacted.GetProperty("values").ValueKind);
        var (_, _, cipher) = await ReadLinkedCiphersAsync(factory.AdminConnectionString, personalTenant, linkId);
        Assert.NotEmpty(cipher);
        Assert.True(cipher.AsSpan().IndexOf(Encoding.UTF8.GetBytes(privateItem)) < 0);

        var recorder = new ContractExampleRecorder("whatsapp-form-logic.json");
        recorder.Replace(await ReadTenantNameAsync(host.Services, tenant), "La Clementina");
        recorder.Replace(connectedInfo.GetProperty("displayNumber").GetString()!, "+5491155550100");
        recorder.Replace(phone, "+5491155550101");
        recorder.Replace(ownerAccount.Email.Value, "lucia@example.test");
        recorder.Replace(account.Email.Value, "tomas@example.test");
        var ownerInfo = await owner.GetFromJsonAsync<JsonElement>("/api/me", Ct);
        if (ownerInfo.GetProperty("displayName").GetString() is { Length: > 0 } ownerName)
            recorder.Replace(ownerName, "Lucía Fernández");
        var personInfo = await person.GetFromJsonAsync<JsonElement>("/api/me", Ct);
        if (personInfo.GetProperty("displayName").GetString() is { Length: > 0 } personName)
            recorder.Replace(personName, "Tomás Ríos");

        using var ownExample = await person.GetAsync(personalUrl, Ct);
        await recorder.RecordAsync("Tarjeta propia con bloque e importe", "GET", PersonalDetailTemplate, ownExample, Ct);
        using var organizationExample = await owner.GetAsync(orgUrl, Ct);
        await recorder.RecordAsync("Tarjeta de organización con bloque, ítem vacío y monto", "GET", CustomersDetailTemplate,
            organizationExample, Ct);
        using var redactedExample = await otherOperator.GetAsync(orgUrl, Ct);
        await recorder.RecordAsync("Tarjeta con bloque sin permiso para leer sus valores", "GET", CustomersDetailTemplate,
            redactedExample, Ct);

        var (_, _, invalidToken) = await SendFormAndExtractTokenAsync(owner, host.Services, cloud, CustomersInbox, chatId, formId, versionId);
        var outsideBlock = firstItem.Key[..^3] + "_r3";
        var invalidPayload = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["flow_token"] = invalidToken,
            [outsideBlock] = "Ítem fuera del bloque",
        });
        await SendNfmReplyWebhookAsync(host, anonymous, phoneNumber, phone, "wamid.e19.invalid." + Guid.NewGuid().ToString("N"),
            invalidPayload);
        using var rejectedExample = await owner.GetAsync(orgUrl, Ct);
        var rejected = await recorder.RecordAsync("Tarjeta con una respuesta que supera los ítems del bloque", "GET",
            CustomersDetailTemplate, rejectedExample, Ct);
        Assert.Contains(rejected.GetProperty("messages").GetProperty("items").EnumerateArray(), message =>
            message.TryGetProperty("form", out var form) && form.ValueKind == JsonValueKind.Object
            && form.GetProperty("state").GetString() == "Rejected"
            && form.GetProperty("errorCode").GetString() == FormRecordErrors.RowsInvalidCode);
        recorder.Publish();
    }

    private static JsonElement SavedCard(JsonElement thread) => thread.GetProperty("messages").GetProperty("items").EnumerateArray()
        .Where(message => message.GetProperty("kind").GetString() == "Form")
        .Select(message => message.GetProperty("form"))
        .Single(form => form.GetProperty("state").GetString() == "Saved");

    [Fact]
    public async Task Linked_form_card_encryption_rejects_copied_ciphertext_isolates_parties_clears_on_retention_and_migration_roundtrips()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        var graph = new FakeGraph();
        var flowClient = new PublishingFakeFlowClient();
        var cloud = new CapturingCloudHandler();
        await using var host = CreateHost(isolated, graph, flowClient, cloud);

        using var anonymous = WhatsAppAttentionJourney.Client(host);
        using var ownerA = WhatsAppAttentionJourney.Client(host);
        var (_, tenantA) = await WhatsAppAttentionJourney.OrganizationAsync(isolated, host, ownerA, Ct);
        await FormsTestData.EnableAsync(isolated, tenantA);

        using var ownerB = WhatsAppAttentionJourney.Client(host);
        var (_, tenantB) = await WhatsAppAttentionJourney.OrganizationAsync(isolated, host, ownerB, Ct);
        await FormsTestData.EnableAsync(isolated, tenantB);

        var phoneA = WhatsAppAttentionJourney.NewNumberId();
        Guid channelAId;
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(ownerA, phoneA, Ct))
        {
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
            channelAId = (await WhatsAppAttentionJourney.JsonAsync(connected, Ct)).GetProperty("id").GetGuid();
        }
        using (var botPut = await ownerA.PutAsJsonAsync($"/api/organization/whatsapp/numbers/{channelAId}/bot", BotPayload(), Ct))
        {
            Assert.Equal(HttpStatusCode.OK, botPut.StatusCode);
        }

        var (formId, versionId, fieldMap) = await CreateSimpleFormAsync(ownerA, host.Services, tenantA, "Retiro de pedido", "RET");
        var textKey = fieldMap.Single().Key;

        // Persona A (vincula su cuenta) y Persona B (otra persona consumidora).
        using var personA = WhatsAppAttentionJourney.Client(host);
        var accountA = await AccountJourney.RegisterAsync(host, personA, Ct);
        var personalTenantA = (await personA.GetFromJsonAsync<JsonElement>("/api/me", Ct)).GetProperty("activeTenantId").GetGuid();
        var customerPhoneA = WhatsAppAttentionJourney.NewPhone();
        await VerifyPhoneAsync(isolated.Services, accountA.UserId, customerPhoneA);

        using var personB = WhatsAppAttentionJourney.Client(host);
        await AccountJourney.RegisterAsync(host, personB, Ct);

        await ReceiveTextAndDrainAsync(host, anonymous, phoneA, customerPhoneA, "Quiero vincular");
        await ClickLinkAccountButtonAsync(host, anonymous, phoneA, customerPhoneA);
        await ReceiveTextAndDrainAsync(host, anonymous, phoneA, customerPhoneA, "Mensaje común previo");
        var chatA = await FindChatIdAsync(ownerA, CustomersInbox, customerPhoneA);

        var (_, _, token1) = await SendFormAndExtractTokenAsync(ownerA, host.Services, cloud, CustomersInbox, chatA, formId, versionId);
        var secretValue = "CódigoSecretoRetiro9988";
        await SendNfmReplyWebhookAsync(
            host,
            anonymous,
            phoneA,
            customerPhoneA,
            "wamid.b10.iso." + Guid.NewGuid().ToString("N"),
            JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["flow_token"] = token1,
                [textKey] = secretValue,
            }));

        var linkListA = await personA.GetFromJsonAsync<JsonElement>(PersonalListTemplate, Ct);
        var linkId = Assert.Single(linkListA.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid();

        // Aislamiento cruzado: Persona B y Organización B reciben 404 y ven 0 filas.
        Assert.Equal(0, (await personB.GetFromJsonAsync<JsonElement>(PersonalListTemplate, Ct)).GetProperty("totalCount").GetInt32());
        using (var crossPerson = await personB.GetAsync($"/api/me/whatsapp/conversations/{linkId}", Ct))
        {
            Assert.Equal(HttpStatusCode.NotFound, crossPerson.StatusCode);
        }
        using (var crossOrg = await ownerB.GetAsync($"{CustomersInbox}/conversations/{chatA}", Ct))
        {
            Assert.Equal(HttpStatusCode.NotFound, crossOrg.StatusCode);
        }

        // 1) El SQL crudo en engagement."WhatsAppLinkedMessages"."FormCard" es bytea cifrado y NO contiene ni el formulario ni la respuesta.
        var (replyLinkedId, otherLinkedId, replyCipher) = await ReadLinkedCiphersAsync(isolated.AdminConnectionString, personalTenantA, linkId);
        Assert.NotEmpty(replyCipher);
        Assert.True(replyCipher.AsSpan().IndexOf(Encoding.UTF8.GetBytes(secretValue)) < 0);
        Assert.True(replyCipher.AsSpan().IndexOf(Encoding.UTF8.GetBytes("Retiro de pedido")) < 0);

        // 2) ADR 0065: copiar el cifrado de FormCard a OTRA fila de WhatsAppLinkedMessages se lee vacío (form: null), sin romper la conversación.
        await CopyFormCardToOtherRowAsync(isolated.AdminConnectionString, personalTenantA, otherLinkedId, replyCipher);
        var afterRowCopy = await personA.GetFromJsonAsync<JsonElement>($"/api/me/whatsapp/conversations/{linkId}", Ct);
        var otherMsgJson = afterRowCopy.GetProperty("messages").GetProperty("items").EnumerateArray()
            .Single(m => m.GetProperty("id").GetGuid() == otherLinkedId);
        Assert.Equal(JsonValueKind.Null, otherMsgJson.GetProperty("form").ValueKind);
        Assert.Equal("Text", otherMsgJson.GetProperty("kind").GetString());

        // Y copiar un cifrado de tenant."WhatsAppChatMessages"."Text" sobre FormCard también se lee vacío:
        var orgCipher = await ReadOrgMessageCipherAsync(isolated.AdminConnectionString, tenantA, chatA);
        await CopyFormCardToOtherRowAsync(isolated.AdminConnectionString, personalTenantA, otherLinkedId, orgCipher);
        var afterSchemaCopy = await personA.GetFromJsonAsync<JsonElement>($"/api/me/whatsapp/conversations/{linkId}", Ct);
        var otherAfterSchema = afterSchemaCopy.GetProperty("messages").GetProperty("items").EnumerateArray()
            .Single(m => m.GetProperty("id").GetGuid() == otherLinkedId);
        Assert.Equal(JsonValueKind.Null, otherAfterSchema.GetProperty("form").ValueKind);

        // Mientras tanto, la fila legítima sigue mostrando su tarjeta intacta.
        var legitimateReply = afterSchemaCopy.GetProperty("messages").GetProperty("items").EnumerateArray()
            .Single(m => m.GetProperty("id").GetGuid() == replyLinkedId);
        Assert.Equal("Saved", legitimateReply.GetProperty("form").GetProperty("state").GetString());
        Assert.Equal(secretValue, legitimateReply.GetProperty("form").GetProperty("values")[0].GetProperty("value").GetString());

        // 3) Migración Up/Down de WhatsAppFormCards: mientras haya datos en FormCard / LastFormName / LastFormMessageId, Down se niega sin perder RLS.
        var dbOptions = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        dbOptions.UseOpenIddict<Guid>();
        await using var adminDb = new ApplicationDbContext(dbOptions.Options, new NoTenant());
        var migrations = adminDb.Database.GetMigrations().ToArray();
        var current = Assert.Single(migrations, m => m.EndsWith("_WhatsAppFormCards", StringComparison.Ordinal));
        var previous = migrations[Array.IndexOf(migrations, current) - 1];
        var migrator = adminDb.GetService<IMigrator>();

        // Probamos la migración histórica por separado del esquema más nuevo que necesita la retención.
        var down = migrator.GenerateScript(current, previous, MigrationsSqlGenerationOptions.NoTransactions);
        var up = migrator.GenerateScript(previous, current, MigrationsSqlGenerationOptions.NoTransactions);
        var refused = await Assert.ThrowsAsync<PostgresException>(() => ExecuteMigrationScriptAsync(isolated.AdminConnectionString, down));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.Contains("WhatsApp form cards or linked form summaries", refused.MessageText, StringComparison.Ordinal);
        Assert.True(await AreRlsForcedAsync(isolated.AdminConnectionString));

        // 4) La retención de la organización vacía FormCard y LastFormName; al limpiar también LastFormMessageId en el chat, Down y Up completan limpios.
        await AgeLinkedAndChatForRetentionAsync(isolated.AdminConnectionString, tenantA, chatA, days: 120);
        await RunOrganizationChatRetentionAsync(host.Services, tenantA);

        var afterRetentionList = await personA.GetFromJsonAsync<JsonElement>(PersonalListTemplate, Ct);
        var retainedLinkRow = Assert.Single(afterRetentionList.GetProperty("items").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, retainedLinkRow.GetProperty("lastForm").ValueKind);
        Assert.Equal(JsonValueKind.Null, retainedLinkRow.GetProperty("lastMessagePreview").ValueKind);

        var afterRetentionDetail = await personA.GetFromJsonAsync<JsonElement>($"/api/me/whatsapp/conversations/{linkId}", Ct);
        Assert.All(
            afterRetentionDetail.GetProperty("messages").GetProperty("items").EnumerateArray(),
            msg => Assert.Equal(JsonValueKind.Null, msg.GetProperty("form").ValueKind));

        await ClearLastFormMessageIdAsync(isolated.AdminConnectionString, tenantA, chatA);
        await ExecuteMigrationScriptAsync(isolated.AdminConnectionString, down);
        Assert.DoesNotContain(current, await adminDb.Database.GetAppliedMigrationsAsync(Ct));

        await ExecuteMigrationScriptAsync(isolated.AdminConnectionString, up);
        Assert.Contains(current, await adminDb.Database.GetAppliedMigrationsAsync(Ct));
        Assert.True(await AreRlsForcedAsync(isolated.AdminConnectionString));
        Assert.False(adminDb.Database.HasPendingModelChanges());
    }

    private static async Task ExecuteMigrationScriptAsync(string connectionString, string script)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Ct);
        await using var transaction = await connection.BeginTransactionAsync(Ct);
        // El script lo genera EF a partir de la migración compilada.
        await using var command = new NpgsqlCommand(script, connection, transaction);
        await command.ExecuteNonQueryAsync(Ct);
        await transaction.CommitAsync(Ct);
    }

    private static WebApplicationFactory<Program> CreateHost(
        ApiFactory targetFactory,
        FakeGraph graph,
        PublishingFakeFlowClient flowClient,
        CapturingCloudHandler cloud,
        SelectCounterInterceptor? sqlCounter = null,
        TimeProvider? clock = null) =>
        WhatsAppAttentionJourney.Host(targetFactory, graph, null, new Dictionary<string, string>
        {
            ["Forms:PublicationWorkerEnabled"] = "false",
            ["Forms:ActionWorkerEnabled"] = "false",
        })
            .WithFakeCloud()
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureTestServices(services =>
                {
                    services.RemoveAll<IWhatsAppFlowClient>();
                    services.AddSingleton<IWhatsAppFlowClient>(flowClient);
                    services.AddHttpClient<WhatsAppCloudClient>()
                        .ConfigurePrimaryHttpMessageHandler(() => cloud);
                    if (clock is not null)
                    {
                        services.RemoveAll<TimeProvider>();
                        services.AddSingleton(clock);
                    }
                    if (sqlCounter is not null)
                    {
                        services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(sqlCounter));
                    }
                });
            });

    private static object BotPayload() => new
    {
        welcome = "Bienvenidos",
        outOfHours = "Estamos cerrados",
        schedule = new
        {
            timeZoneId = "America/Argentina/Buenos_Aires",
            days = Enum.GetValues<DayOfWeek>().Select(day => new { day = day.ToString(), from = "00:00:00", to = "23:59:59" }).ToArray(),
        },
        menu = Array.Empty<object>(),
        askPromotions = false,
        offerAccountLink = true,
        employeesTeamId = (Guid?)null,
        version = 0u,
    };

    private static async Task<Application.Modules.Forms.Models.FormCatalogResponse> CreateCatalogWithDetailAsync(ApiFactory targetFactory, Guid tenantId)
    {
        await using var scope = targetFactory.Services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        using var _ = sp.GetRequiredService<ITenantScope>().Enter(tenantId);
        var catalogService = sp.GetRequiredService<Application.Modules.Forms.Interfaces.Services.IFormCatalogService>();
        var created = await catalogService.CreateAsync(
            new Application.Modules.Forms.Models.CreateFormCatalogRequest(
                "Motivos de visita",
                null,
                FormCatalogSource.Manual,
                null,
                [
                    new(null, "n0", "SEG", "Seguimiento", "Prioridad alta", null, true),
                    new(null, "n1", "ENT", "Entrega", "Turno tarde", null, true),
                ],
                Filters: null,
                SampleMemberId: null,
                SampleContactId: null,
                Fields: [],
                Presentation: new Application.Modules.Forms.Models.FormCatalogPresentationInput([FormCatalogPresentation.Text], [FormCatalogPresentation.Detail])),
            Ct);
        Assert.True(created.IsSuccess);
        return created.Value.Catalog;
    }

    private static async Task DeactivateCatalogOptionByCodeAsync(ApiFactory targetFactory, Guid tenantId, Guid catalogId, string code)
    {
        await using var scope = targetFactory.Services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        using var _ = sp.GetRequiredService<ITenantScope>().Enter(tenantId);
        await sp.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var db = sp.GetRequiredService<ApplicationDbContext>();
            var item = await db.Set<FormCatalogItem>().SingleAsync(i => i.CatalogId == catalogId && i.Code == code, ct);
            item.Deactivate();
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
    }

    private static async Task<uint> SetFormsFeatureAsync(HttpClient platform, string featuresPath, bool enabled, uint version)
    {
        using var response = await platform.PutAsJsonAsync(featuresPath + "/forms",
            new { enabled, source = "Manual", version, reason = "Probar el historial en WhatsApp" }, Ct);
        return await SavedVersion.ReadAsync(response, Ct);
    }

    private static async Task<(Guid FormId, Guid VersionId, IReadOnlyList<WhatsAppFlowFieldEntry> FieldMap)> CreateAndPublishAllTypesFormAsync(
        HttpClient client,
        IServiceProvider hostServices,
        Guid tenantId,
        Guid catalogId)
    {
        object[] questions =
        [
            new { type = "ShortText", label = "Cliente", required = true, maxLength = 80 },
            new { type = "LongText", label = "Observaciones", required = false, maxLength = 300 },
            new { type = "Number", label = "Monto estimado", required = true, decimals = 2 },
            new { type = "Date", label = "Fecha de la visita", required = true },
            new { type = "YesNo", label = "¿Se concretó la venta?", required = true },
            new { type = "Choice", label = "Motivo", required = true, catalogId },
            new
            {
                type = "MultiChoice",
                label = "Fallas",
                required = true,
                minSelections = 1,
                maxSelections = 2,
                options = new object[] { new { label = "Frío" }, new { label = "Ruido" } },
            },
        ];

        return await CreateAndPublishAsync(client, hostServices, tenantId, "Visita a cliente", "VIS", questions);
    }

    private static Task<(Guid FormId, Guid VersionId, IReadOnlyList<WhatsAppFlowFieldEntry> FieldMap)> CreateSimpleFormAsync(
        HttpClient client,
        IServiceProvider hostServices,
        Guid tenantId,
        string name,
        string prefix) =>
        CreateAndPublishAsync(client, hostServices, tenantId, name, prefix,
            [new { type = "ShortText", label = "Observación", required = true, maxLength = 80 }]);

    private static async Task<(Guid FormId, Guid VersionId, IReadOnlyList<WhatsAppFlowFieldEntry> FieldMap)> CreateAndPublishAsync(
        HttpClient client,
        IServiceProvider hostServices,
        Guid tenantId,
        string name,
        string prefix,
        object[] questions)
    {
        var createReq = new HttpRequestMessage(HttpMethod.Post, FormsRoot)
        {
            Content = JsonContent.Create(new
            {
                name,
                prefix,
                audience = "Both",
                submitLabel = "Enviar",
                questions,
            }),
        };
        createReq.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        Guid formId;
        using (var created = await client.SendAsync(createReq, Ct))
        {
            Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
            formId = (await WhatsAppAttentionJourney.JsonAsync(created, Ct)).GetProperty("id").GetGuid();
        }

        using var checkRes = await client.PostAsync($"{FormsRoot}/{formId}/publication-checks", content: null, Ct);
        Assert.Equal(HttpStatusCode.OK, checkRes.StatusCode);
        var contentHash = (await WhatsAppAttentionJourney.JsonAsync(checkRes, Ct)).GetProperty("contentHash").GetString()!;

        var pubReq = new HttpRequestMessage(HttpMethod.Post, $"{FormsRoot}/{formId}/publications")
        {
            Content = JsonContent.Create(new { contentHash }),
        };
        pubReq.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using (var pubRes = await client.SendAsync(pubReq, Ct))
        {
            Assert.Equal(HttpStatusCode.Accepted, pubRes.StatusCode);
            await FormPublicationsTests.RunPublicationAsync(hostServices, pubRes);
        }

        var detail = await client.GetFromJsonAsync<JsonElement>($"{FormsRoot}/{formId}", Ct);
        var versionId = detail.GetProperty("activeVersion").GetProperty("id").GetGuid();

        await using var scope = hostServices.CreateAsyncScope();
        using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var binding = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .Set<WhatsAppFlowBinding>().AsNoTracking().SingleAsync(b => b.VersionId == versionId, Ct);
        var map = JsonSerializer.Deserialize<WhatsAppFlowFieldMap>(binding.FieldMap, FieldMapJsonOptions)!;
        return (formId, versionId, map.Fields);
    }

    private static async Task<(Guid SessionId, Guid MessageId, string FlowToken)> SendFormAndExtractTokenAsync(
        HttpClient ownerClient,
        IServiceProvider hostServices,
        CapturingCloudHandler cloud,
        string inboxRoot,
        Guid chatId,
        Guid formId,
        Guid versionId)
    {
        cloud.ClearPayloads();
        using var res = await WhatsAppAttentionJourney.PostAsync(
            ownerClient,
            $"{inboxRoot}/conversations/{chatId}/forms",
            new { definitionId = formId, versionId, text = (string?)null },
            Ct);
        Assert.Equal(HttpStatusCode.Accepted, res.StatusCode);
        var body = await WhatsAppAttentionJourney.JsonAsync(res, Ct);
        var sessionId = body.GetProperty("sessionId").GetGuid();
        var messageId = body.GetProperty("messageId").GetGuid();

        await DrainOutboxAsync(hostServices);
        var payload = await cloud.WaitForFlowPayloadAsync(Ct);
        using var doc = JsonDocument.Parse(payload);
        var token = doc.RootElement
            .GetProperty("interactive")
            .GetProperty("action")
            .GetProperty("parameters")
            .GetProperty("flow_token")
            .GetString()!;
        cloud.ClearPayloads();
        return (sessionId, messageId, token);
    }

    private static async Task SendNfmReplyWebhookAsync(
        WebApplicationFactory<Program> host,
        HttpClient anonymous,
        string phoneNumberId,
        string fromPhone,
        string wamid,
        string responseJson,
        DateTimeOffset? occurredAt = null)
    {
        var timestamp = (occurredAt ?? TimeProvider.System.GetUtcNow()).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        var body = JsonSerializer.Serialize(new
        {
            @object = "whatsapp_business_account",
            entry = new[]
            {
                new
                {
                    id = "waba-" + phoneNumberId,
                    changes = new[]
                    {
                        new
                        {
                            field = "messages",
                            value = new
                            {
                                messaging_product = "whatsapp",
                                metadata = new { display_phone_number = "5491100000000", phone_number_id = phoneNumberId },
                                contacts = new[]
                                {
                                    new { wa_id = fromPhone.TrimStart('+'), profile = new { name = "Cliente Flow" } },
                                },
                                messages = new[]
                                {
                                    new
                                    {
                                        from = fromPhone.TrimStart('+'),
                                        id = wamid,
                                        timestamp,
                                        type = "interactive",
                                        interactive = new
                                        {
                                            type = "nfm_reply",
                                            nfm_reply = new
                                            {
                                                name = "flow",
                                                body = "Sent",
                                                response_json = responseJson,
                                            },
                                        },
                                    },
                                },
                            },
                        },
                    },
                },
            },
        });
        using var response = await WhatsAppAttentionJourney.WebhookAsync(anonymous, body, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await WhatsAppAttentionJourney.ProcessInboundAsync(host, Ct);
    }

    private static async Task ClickLinkAccountButtonAsync(
        WebApplicationFactory<Program> host,
        HttpClient anonymous,
        string phoneNumberId,
        string fromPhone,
        DateTimeOffset? at = null)
    {
        var body = JsonSerializer.Serialize(new
        {
            @object = "whatsapp_business_account",
            entry = new[]
            {
                new
                {
                    id = "waba-" + phoneNumberId,
                    changes = new[]
                    {
                        new
                        {
                            field = "messages",
                            value = new
                            {
                                messaging_product = "whatsapp",
                                metadata = new { display_phone_number = "5491100000000", phone_number_id = phoneNumberId },
                                messages = new[]
                                {
                                    new
                                    {
                                        from = fromPhone.TrimStart('+'),
                                        id = "wamid.link." + Guid.NewGuid().ToString("N"),
                                        type = "interactive",
                                        interactive = new
                                        {
                                            type = "button_reply",
                                            button_reply = new { id = BotButtons.LinkAccount, title = "Vincular mi cuenta" },
                                        },
                                        timestamp = (at ?? TimeProvider.System.GetUtcNow()).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
                                    },
                                },
                            },
                        },
                    },
                },
            },
        });
        using var received = await WhatsAppAttentionJourney.WebhookAsync(anonymous, body, Ct);
        Assert.Equal(HttpStatusCode.OK, received.StatusCode);
        await WhatsAppAttentionJourney.ProcessInboundAsync(host, Ct);
        await DrainOutboxAsync(host.Services);
    }

    private static async Task<HttpResponseMessage> GetWithLanguageAsync(HttpClient client, string url, string language)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Add("Accept-Language", language);
        return await client.SendAsync(req, Ct);
    }

    private static async Task<HttpClient> MemberClientAsync(ApiFactory targetFactory, WebApplicationFactory<Program> host, Guid tenantId,
        params string[] permissions)
    {
        var client = WhatsAppAttentionJourney.Client(host);
        var account = await AccountJourney.RegisterAsync(host, client, Ct);
        var memberId = await OrganizationJourney.AddActiveMemberAsync(targetFactory, tenantId, account.UserId, Ct);
        using (var scope = targetFactory.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            using var _ = sp.GetRequiredService<ITenantScope>().Enter(tenantId);
            await sp.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                var role = Role.Create("Rol " + Guid.NewGuid().ToString("N")[..8], null, RoleScope.Organization, null, permissions).Value;
                var db = sp.GetRequiredService<ApplicationDbContext>();
                db.Add(role);
                db.Add(RoleAssignment.Assign(memberId, role.Id, role.Scope, null, null).Value);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        return client;
    }

    private static async Task VerifyPhoneAsync(IServiceProvider root, Guid userId, string phone)
    {
        await using var scope = root.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var method = LoginMethod.CreatePhone(userId, PhoneNumber.Create(phone).Value);
            method.Verify(scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
            scope.ServiceProvider.GetRequiredService<ILoginMethodRepository>().Add(method);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
    }

    private static async Task<string> ReadTenantNameAsync(IServiceProvider root, Guid tenantId)
    {
        await using var scope = root.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Tenants.AsNoTracking()
            .SingleAsync(t => t.Id == tenantId, Ct)).Name;
    }

    private static async Task SetMessageOutboxStatusAsync(
        IServiceProvider root,
        Guid tenantId,
        Guid messageId,
        OutboxStatus status,
        string? lastErrorCode = null)
    {
        await using var scope = root.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        Guid outboxId;
        using (sp.GetRequiredService<ITenantScope>().Enter(tenantId))
        {
            var msg = await sp.GetRequiredService<ApplicationDbContext>().Set<WhatsAppChatMessage>().AsNoTracking()
                .SingleAsync(m => m.Id == messageId, Ct);
            outboxId = msg.OutboxMessageId!.Value;
        }

        await using var conn = new NpgsqlConnection(sp.GetRequiredService<ApplicationDbContext>().Database.GetConnectionString());
        await conn.OpenAsync(Ct);
        await using var cmd = new NpgsqlCommand(
            """UPDATE platform."OutboxMessages" SET "Status" = @status, "LastErrorCode" = @err WHERE "Id" = @id""",
            conn);
        cmd.Parameters.AddWithValue("status", status.ToString());
        cmd.Parameters.AddWithValue("err", (object?)lastErrorCode ?? DBNull.Value);
        cmd.Parameters.AddWithValue("id", outboxId);
        Assert.Equal(1, await cmd.ExecuteNonQueryAsync(Ct));
    }

    private static async Task ExpireSessionInPastAsync(string adminConnectionString, Guid tenantId, Guid sessionId)
    {
        await using var conn = new NpgsqlConnection(adminConnectionString);
        await conn.OpenAsync(Ct);
        await using var tx = await conn.BeginTransactionAsync(Ct);
        await using (var setScope = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, true)", conn, tx))
        {
            setScope.Parameters.AddWithValue("tenant", tenantId.ToString("D"));
            await setScope.ExecuteScalarAsync(Ct);
        }
        await using (var cmd = new NpgsqlCommand(
            """UPDATE tenant."WhatsAppFlowSessions" SET "SentAtUtc" = "SentAtUtc" - interval '48 hours', "ExpiresAtUtc" = "SentAtUtc" - interval '24 hours' WHERE "Id" = @id""",
            conn, tx))
        {
            cmd.Parameters.AddWithValue("id", sessionId);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync(Ct));
        }
        await tx.CommitAsync(Ct);
    }

    private static async Task AttachPendingInboundFormAsync(IServiceProvider root, Guid tenantId, Guid chatId, Guid sessionId)
    {
        await using var scope = root.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        using var _ = sp.GetRequiredService<ITenantScope>().Enter(tenantId);
        await sp.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var db = sp.GetRequiredService<ApplicationDbContext>();
            var nowUtc = sp.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var chat = await db.Set<WhatsAppChat>().SingleAsync(c => c.Id == chatId, ct);
            var session = await db.Set<WhatsAppFlowSession>().SingleAsync(s => s.Id == sessionId, ct);
            var msg = WhatsAppChatMessage.InboundForm(chatId, "wamid.saving." + Guid.NewGuid().ToString("N"), sessionId, nowUtc);
            db.Set<WhatsAppChatMessage>().Add(msg);
            chat.RecordInboundForm(nowUtc, msg.Id);
            session.AttachResponse(msg.Id);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
    }

    /// <summary>
    /// El bot guarda con la misma hora la bienvenida y el ofrecimiento de vincular la cuenta. Con la hora repetida el hilo ordena
    /// por Id, que es al azar si los dos nacieron en el mismo milisegundo, y el ejemplo grabado los traía a veces al revés. Acá
    /// cada respuesta pasa a la hora de su envío en la cola, que con el reloj de esta prueba nunca se repite.
    /// </summary>
    private static async Task SeparateBotRepliesAsync(IServiceProvider root, Guid tenantId, Guid chatId)
    {
        await using var scope = root.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        using var _ = sp.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = sp.GetRequiredService<ApplicationDbContext>();
        var separated = await sp.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct => Result.Success(
            await db.Set<WhatsAppChatMessage>().Where(message => message.ChatId == chatId && message.OutboxMessageId != null)
                .ExecuteUpdateAsync(setters => setters.SetProperty(message => message.CreatedAtUtc, message => db.OutboxMessages
                    .Where(queued => queued.Id == message.OutboxMessageId).Select(queued => queued.CreatedAtUtc).Single()), ct)),
            CommitPolicy.OnSuccess, Ct);
        Assert.Equal(3, separated.Value);
    }

    private static async Task AgeChatMessagesForRetentionAsync(string adminConnectionString, Guid tenantId, Guid chatId, int days)
    {
        await using var conn = new NpgsqlConnection(adminConnectionString);
        await conn.OpenAsync(Ct);
        await using var tx = await conn.BeginTransactionAsync(Ct);
        await using (var setScope = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, true)", conn, tx))
        {
            setScope.Parameters.AddWithValue("tenant", tenantId.ToString("D"));
            await setScope.ExecuteScalarAsync(Ct);
        }
        await using (var cmd1 = new NpgsqlCommand(
            """UPDATE tenant."WhatsAppChatMessages" SET "CreatedAtUtc" = "CreatedAtUtc" - @days * interval '1 day' WHERE "ChatId" = @chat""",
            conn, tx))
        {
            cmd1.Parameters.AddWithValue("days", days);
            cmd1.Parameters.AddWithValue("chat", chatId);
            await cmd1.ExecuteNonQueryAsync(Ct);
        }
        await using (var cmd2 = new NpgsqlCommand(
            """UPDATE tenant."WhatsAppChats" SET "LastMessageAtUtc" = "LastMessageAtUtc" - @days * interval '1 day' WHERE "Id" = @chat""",
            conn, tx))
        {
            cmd2.Parameters.AddWithValue("days", days);
            cmd2.Parameters.AddWithValue("chat", chatId);
            await cmd2.ExecuteNonQueryAsync(Ct);
        }
        await tx.CommitAsync(Ct);
    }

    private static async Task AgeLinkedAndChatForRetentionAsync(string adminConnectionString, Guid tenantId, Guid chatId, int days)
    {
        await AgeChatMessagesForRetentionAsync(adminConnectionString, tenantId, chatId, days);
        await using var conn = new NpgsqlConnection(adminConnectionString);
        await conn.OpenAsync(Ct);
        await using var tx = await conn.BeginTransactionAsync(Ct);
        await using (var setScope = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, true)", conn, tx))
        {
            setScope.Parameters.AddWithValue("tenant", tenantId.ToString("D"));
            await setScope.ExecuteScalarAsync(Ct);
        }
        await using (var cmd1 = new NpgsqlCommand(
            """UPDATE engagement."WhatsAppConversationLinks" SET "LastMessageAtUtc" = "LastMessageAtUtc" - @days * interval '1 day' WHERE "ChatId" = @chat""",
            conn, tx))
        {
            cmd1.Parameters.AddWithValue("days", days);
            cmd1.Parameters.AddWithValue("chat", chatId);
            await cmd1.ExecuteNonQueryAsync(Ct);
        }
        await using (var cmd2 = new NpgsqlCommand(
            """UPDATE engagement."WhatsAppLinkedMessages" SET "CreatedAtUtc" = "CreatedAtUtc" - @days * interval '1 day' WHERE "BusinessTenantId" = @tenant""",
            conn, tx))
        {
            cmd2.Parameters.AddWithValue("days", days);
            cmd2.Parameters.AddWithValue("tenant", tenantId);
            await cmd2.ExecuteNonQueryAsync(Ct);
        }
        await tx.CommitAsync(Ct);
    }

    private static async Task RunOrganizationChatRetentionAsync(IServiceProvider root, Guid tenantId)
    {
        while (true)
        {
            await using var scope = root.CreateAsyncScope();
            using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var cleared = await scope.ServiceProvider.GetRequiredService<IWhatsAppMessageRetentionService>()
                .ClearExpiredOrganizationChatsAsync(Ct);
            Assert.True(cleared.IsSuccess);
            if (cleared.Value == 0) break;
        }
    }

    private static async Task<(Guid ReplyLinkedId, Guid OtherLinkedId, byte[] ReplyCipher)> ReadLinkedCiphersAsync(
        string adminConnectionString,
        Guid personalTenantId,
        Guid linkId)
    {
        await using var conn = new NpgsqlConnection(adminConnectionString);
        await conn.OpenAsync(Ct);
        await using var tx = await conn.BeginTransactionAsync(Ct);
        await using (var setScope = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, true)", conn, tx))
        {
            setScope.Parameters.AddWithValue("tenant", personalTenantId.ToString("D"));
            await setScope.ExecuteScalarAsync(Ct);
        }

        Guid? replyId = null;
        Guid? otherId = null;
        byte[]? cipher = null;
        await using (var cmd = new NpgsqlCommand(
            """SELECT "Id", "Direction", "Text", "FormCard" FROM engagement."WhatsAppLinkedMessages" WHERE "LinkId" = @link ORDER BY "CreatedAtUtc" ASC""",
            conn, tx))
        {
            cmd.Parameters.AddWithValue("link", linkId);
            await using var reader = await cmd.ExecuteReaderAsync(Ct);
            while (await reader.ReadAsync(Ct))
            {
                var id = reader.GetGuid(0);
                var dir = reader.GetString(1);
                var hasText = !reader.IsDBNull(2);
                var hasCard = !reader.IsDBNull(3);
                if (dir == "Inbound" && hasCard)
                {
                    replyId = id;
                    cipher = reader.GetFieldValue<byte[]>(3);
                }
                else if (hasText && !hasCard)
                {
                    otherId = id;
                }
            }
        }

        await tx.CommitAsync(Ct);
        return (replyId!.Value, otherId!.Value, cipher!);
    }

    private static async Task CopyFormCardToOtherRowAsync(string adminConnectionString, Guid personalTenantId, Guid targetRowId, byte[] cipher)
    {
        await using var conn = new NpgsqlConnection(adminConnectionString);
        await conn.OpenAsync(Ct);
        await using var tx = await conn.BeginTransactionAsync(Ct);
        await using (var setScope = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, true)", conn, tx))
        {
            setScope.Parameters.AddWithValue("tenant", personalTenantId.ToString("D"));
            await setScope.ExecuteScalarAsync(Ct);
        }
        await using (var cmd = new NpgsqlCommand(
            """UPDATE engagement."WhatsAppLinkedMessages" SET "FormCard" = @cipher WHERE "Id" = @id""",
            conn, tx))
        {
            cmd.Parameters.AddWithValue("cipher", cipher);
            cmd.Parameters.AddWithValue("id", targetRowId);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync(Ct));
        }
        await tx.CommitAsync(Ct);
    }

    private static async Task<byte[]> ReadOrgMessageCipherAsync(string adminConnectionString, Guid tenantId, Guid chatId)
    {
        await using var conn = new NpgsqlConnection(adminConnectionString);
        await conn.OpenAsync(Ct);
        await using var tx = await conn.BeginTransactionAsync(Ct);
        await using (var setScope = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, true)", conn, tx))
        {
            setScope.Parameters.AddWithValue("tenant", tenantId.ToString("D"));
            await setScope.ExecuteScalarAsync(Ct);
        }
        await using var cmd = new NpgsqlCommand(
            """SELECT "Text" FROM tenant."WhatsAppChatMessages" WHERE "ChatId" = @chat AND "Text" IS NOT NULL LIMIT 1""",
            conn, tx);
        cmd.Parameters.AddWithValue("chat", chatId);
        var bytes = (byte[])(await cmd.ExecuteScalarAsync(Ct))!;
        await tx.CommitAsync(Ct);
        return bytes;
    }

    private static async Task ClearLastFormMessageIdAsync(string adminConnectionString, Guid tenantId, Guid chatId)
    {
        await using var conn = new NpgsqlConnection(adminConnectionString);
        await conn.OpenAsync(Ct);
        await using var tx = await conn.BeginTransactionAsync(Ct);
        await using (var setScope = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, true)", conn, tx))
        {
            setScope.Parameters.AddWithValue("tenant", tenantId.ToString("D"));
            await setScope.ExecuteScalarAsync(Ct);
        }
        await using (var cmd = new NpgsqlCommand(
            """UPDATE tenant."WhatsAppChats" SET "LastFormMessageId" = NULL WHERE "Id" = @chat""",
            conn, tx))
        {
            cmd.Parameters.AddWithValue("chat", chatId);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync(Ct));
        }
        await tx.CommitAsync(Ct);
    }

    private static async Task<bool> AreRlsForcedAsync(string adminConnectionString)
    {
        await using var conn = new NpgsqlConnection(adminConnectionString);
        await conn.OpenAsync(Ct);
        await using var cmd = new NpgsqlCommand("""
            SELECT bool_and(c.relrowsecurity AND c.relforcerowsecurity)
            FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE (n.nspname = 'tenant' AND c.relname IN ('WhatsAppChats', 'WhatsAppChatMessages'))
               OR (n.nspname = 'engagement' AND c.relname IN ('WhatsAppConversationLinks', 'WhatsAppLinkedMessages'))
            """, conn);
        return (bool)(await cmd.ExecuteScalarAsync(Ct))!;
    }

    private static async Task ReceiveTextAndDrainAsync(
        WebApplicationFactory<Program> host,
        HttpClient anonymous,
        string phoneNumberId,
        string fromPhone,
        string text,
        DateTimeOffset? at = null)
    {
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, phoneNumberId, fromPhone, text, Ct, at);
        await DrainOutboxAsync(host.Services);
    }

    private static async Task DrainOutboxAsync(IServiceProvider services)
    {
        while (true)
        {
            await using var scope = services.CreateAsyncScope();
            var senders = scope.ServiceProvider
                .GetServices<Application.Interfaces.Integrations.Messaging.IChannelSender>()
                .ToArray();
            var processor = scope.ServiceProvider
                .GetRequiredService<Infrastructure.Messaging.OutboxDeliveryProcessor>();
            if (await processor.ProcessOnceAsync(senders, Ct) == 0) break;
        }
    }

    private static async Task<Guid> FindChatIdAsync(HttpClient client, string inboxRoot, string phone)
    {
        using var res = await client.GetAsync($"{inboxRoot}/conversations", Ct);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var list = await WhatsAppAttentionJourney.JsonAsync(res, Ct);
        return list.GetProperty("conversations").GetProperty("items").EnumerateArray()
            .Single(row => row.GetProperty("displayNumber").GetString() == phone)
            .GetProperty("id").GetGuid();
    }

    private sealed class MonotonicTimeProvider(DateTimeOffset startUtc) : TimeProvider
    {
        private long _ticks = startUtc.UtcTicks;

        public override DateTimeOffset GetUtcNow()
        {
            var ticks = Interlocked.Add(ref _ticks, TimeSpan.TicksPerMillisecond);
            return new DateTimeOffset(ticks, TimeSpan.Zero);
        }

        public void AdvanceSeconds(int seconds) =>
            Interlocked.Add(ref _ticks, TimeSpan.TicksPerSecond * seconds);

        public DateTimeOffset NextWebhookSecond()
        {
            var current = Interlocked.Read(ref _ticks);
            var nextWhole = ((current / TimeSpan.TicksPerSecond) + 2) * TimeSpan.TicksPerSecond;
            Interlocked.Exchange(ref _ticks, nextWhole);
            return new DateTimeOffset(nextWhole, TimeSpan.Zero);
        }
    }

    private sealed class SelectCounterInterceptor : DbCommandInterceptor
    {
        private readonly ConcurrentQueue<string> _sql = new();
        public volatile bool Enabled;

        public void Reset() => _sql.Clear();

        public int CountSelects(string tableToken, string? substring = null) =>
            _sql.Count(s => s.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)
                && (substring is not null
                    ? s.Contains(substring, StringComparison.Ordinal)
                    : s.Contains(tableToken, StringComparison.Ordinal)));

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (Enabled) _sql.Enqueue(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class PublishingFakeFlowClient : IWhatsAppFlowClient
    {
        private static long s_nextId = RandomNumberGenerator.GetInt32(10_000_000, 900_000_000);
        private readonly ConcurrentDictionary<string, string> _hashes = new(StringComparer.Ordinal);

        public Task<WhatsAppFlowAccountCheckResult> CheckWabaPhonesAsync(string wabaId, string token, CancellationToken ct) =>
            Task.FromResult(new WhatsAppFlowAccountCheckResult(WhatsAppFlowHttpOutcome.Success));

        public Task<WhatsAppFlowCreateResult> CreateAsync(string wabaId, string token, string flowName, CancellationToken ct) =>
            Task.FromResult(new WhatsAppFlowCreateResult(
                WhatsAppFlowHttpOutcome.Success,
                Interlocked.Increment(ref s_nextId).ToString(CultureInfo.InvariantCulture)));

        public Task<WhatsAppFlowUploadResult> UploadFlowJsonAsync(string metaFlowId, string token, byte[] flowJsonUtf8, CancellationToken ct)
        {
            _hashes[metaFlowId] = Convert.ToHexStringLower(SHA256.HashData(flowJsonUtf8));
            return Task.FromResult(new WhatsAppFlowUploadResult(WhatsAppFlowHttpOutcome.Success, []));
        }

        public Task<WhatsAppFlowPublishResult> PublishAsync(string metaFlowId, string token, CancellationToken ct) =>
            Task.FromResult(new WhatsAppFlowPublishResult(WhatsAppFlowHttpOutcome.Success, []));

        public Task<WhatsAppFlowVerifyResult> VerifyAsync(string wabaId, string metaFlowId, string token, CancellationToken ct) =>
            Task.FromResult(new WhatsAppFlowVerifyResult(
                WhatsAppFlowHttpOutcome.Success,
                WhatsAppFlowRemoteStatus.Published,
                AssetSha256: _hashes[metaFlowId]));

        public Task<WhatsAppFlowPreviewResult> GetPreviewAsync(string metaFlowId, string token, CancellationToken ct) =>
            Task.FromResult(new WhatsAppFlowPreviewResult(WhatsAppFlowHttpOutcome.Uncertain));

        public Task<WhatsAppFlowDeprecationOutcome> DeprecateAsync(string wabaId, string metaFlowId, string flowName, string token,
            CancellationToken ct) => Task.FromResult(WhatsAppFlowDeprecationOutcome.Uncertain);

        public Task<WhatsAppFlowDeprecationCheck> CheckDeprecationAsync(string wabaId, string metaFlowId, string flowName, string token,
            CancellationToken ct) => Task.FromResult(WhatsAppFlowDeprecationCheck.Uncertain);
    }

    private sealed class CapturingCloudHandler : HttpMessageHandler
    {
        private readonly ConcurrentQueue<string> _payloads = new();

        public void ClearPayloads() => _payloads.Clear();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Content is not null)
            {
                _payloads.Enqueue(await request.Content.ReadAsStringAsync(cancellationToken));
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"messages\":[{\"id\":\"wamid.fake." + Guid.NewGuid().ToString("N") + "\"}]}"),
            };
        }

        public async Task<string> WaitForFlowPayloadAsync(CancellationToken ct)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromSeconds(15));
            while (true)
            {
                foreach (var body in _payloads)
                {
                    if (body.Contains("\"flow_token\"", StringComparison.Ordinal)) return body;
                }

                await Task.Delay(50, deadline.Token);
            }
        }
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? TenantId => null;
        public TenantKind? TenantKind => null;
        public Guid RequiredTenantId => throw new InvalidOperationException("No tenant.");
    }
}
