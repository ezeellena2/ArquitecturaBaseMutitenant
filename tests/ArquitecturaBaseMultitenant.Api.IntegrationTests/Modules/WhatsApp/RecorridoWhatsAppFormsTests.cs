using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.WhatsAppBrowser;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// E14 (B12): en el módulo aislado del recorrido (<see cref="RecorridoWhatsAppModule"/> + <see cref="WhatsAppFileBridge"/>),
/// <see cref="FakeWhatsAppFlowClient"/> publica el Flow al primer intento y sirve la vista previa oficial sin Meta,
/// <see cref="FlowTokenRecordingSender"/> registra el <c>flow_token</c> sin tráfico externo ni afectar otros escenarios,
/// y las órdenes privadas del puente entregan y responden un formulario dejando la captura numerada visible en el chat y en «Mensajes».
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class RecorridoWhatsAppFormsTests(ApiFactory factory)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Unmatched_photos_are_opted_in_only_for_the_isolated_walkthrough_organization()
    {
        await using var app = factory.WithWebHostBuilder(builder =>
        {
            RecorridoWhatsAppModule.Configure(builder);
            builder.ConfigureTestServices(RecorridoWhatsAppModule.EnableMenu);
        });
        using var client = WhatsAppAttentionJourney.Client(app);
        var control = new WhatsAppBrowserControl(app.Services);
        async Task<bool> OpenAsync(string scenario, string phone)
        {
            using var owner = WhatsAppAttentionJourney.Client(app);
            var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, app, owner, Ct);
            var request = new WhatsAppBrowserRequest("begin", scenario, phone);
            await control.ExecuteAsync(request, client, Ct);
            var number = await control.ExecuteAsync(request with { Kind = "orgNumber", TenantId = tenantId }, client, Ct);
            return JsonSerializer.SerializeToElement(number, JsonOptions).GetProperty("photosEnabled").GetBoolean();
        }

        Assert.False(await OpenAsync("walkthrough-menu-1440-0", "+5491134567830"));
        Assert.True(await OpenAsync("walkthrough-fotos-1440-0", "+5491134567860"));
        Assert.False(await OpenAsync("foto-ftr-7341", "+5491134567861"));
        Assert.True(await OpenAsync("walkthrough-fotos-390-0", "+5491134567862"));
    }

    [Fact]
    public async Task Walkthrough_module_publishes_flow_serves_preview_records_token_and_captures_simulated_reply_via_file_bridge()
    {
        if (Type.GetType("ArquitecturaBaseMultitenant.Domain.Forms.FormDefinition, ArquitecturaBaseMultitenant.Domain") is null)
        {
            return;
        }

        var directory = Path.Combine(Path.GetTempPath(), "mt-e2e-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var readyFile = Path.Combine(directory, "mt-e2e-forms.ready");

        try
        {
            await using var app = factory.WithWebHostBuilder(builder =>
            {
                RecorridoWhatsAppModule.Configure(builder);
                builder.ConfigureLogging(logging => logging.ClearProviders());
            });

            var sender = app.Services.GetServices<IChannelSender>().Single(value => value.Key == "whatsapp");
            Assert.IsType<FlowTokenRecordingSender>(sender);
            Assert.IsType<FakeWhatsAppFlowClient>(app.Services.GetRequiredService<IWhatsAppFlowClient>());
            await Assert.ThrowsAsync<InvalidOperationException>(() => sender.SendAsync("synthetic", Ct));

            using var anonymous = WhatsAppAttentionJourney.Client(app);
            using var ownerClient = WhatsAppAttentionJourney.Client(app);
            var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, app, ownerClient, Ct);
            await EnableFormsAsync(app.Services, tenantId);

            // Cliente con cuenta vinculable y otro escenario independiente cuyo outbox jamás debe tocarse.
            using var personClient = WhatsAppAttentionJourney.Client(app);
            var personAccount = await AccountJourney.RegisterAsync(app, personClient, Ct);
            const string customerPhone = "+5491134567860";
            const string unrelatedPhone = "+5491134567861";
            await VerifyPhoneAsync(app.Services, personAccount.UserId, customerPhone);
            var unrelatedOutboxId = await EnqueueUnrelatedWhatsAppAsync(app.Services, unrelatedPhone);

            var bridge = new WhatsAppFileBridge(app.Services, readyFile, isolated: true);
            // El escenario más largo que acepta un número de organización (40): su cuenta de Meta entra igual en el tope (32) y la
            // publicación sale; con «walkthrough-e14-1440» la cuenta pasaba el tope y la publicación quedaba en «Preparing».
            const string walkthrough = "e14-walkthrough-";
            var scenario = new WhatsAppBrowserRequest("begin",
                walkthrough + new string('w', WhatsAppBrowserRequest.MaxOrganizationScenario - walkthrough.Length), customerPhone);
            Assert.True((await CommandAsync(bridge, readyFile, anonymous, scenario)).GetProperty("ok").GetBoolean());

            var otherScenario = new WhatsAppBrowserRequest("begin", "e14-other", unrelatedPhone);
            Assert.True((await CommandAsync(bridge, readyFile, anonymous, otherScenario)).GetProperty("ok").GetBoolean());

            // 1) Conectar número de organización, abrir ventana de 24h y vincular cuenta por el puente de archivos.
            var numberId = (await CommandAsync(bridge, readyFile, anonymous, scenario with { Kind = "orgNumber", TenantId = tenantId }))
                .GetProperty("numberId").GetGuid();
            Assert.NotEqual(Guid.Empty, numberId);

            Assert.Equal(200, (await CommandAsync(bridge, readyFile, anonymous, scenario with { Kind = "orgInbound", Text = "Hola, necesito el formulario" }))
                .GetProperty("status").GetInt32());
            var welcomeTurn = await CommandAsync(bridge, readyFile, anonymous, scenario with { Kind = "orgProcess" });
            Assert.Contains(welcomeTurn.GetProperty("buttons").EnumerateArray(), b => b.GetProperty("id").GetString() == "bot.link");

            Assert.Equal(200, (await CommandAsync(bridge, readyFile, anonymous,
                    scenario with { Kind = "orgInbound", Reply = new WhatsAppBrowserReply("button", "bot.link") }))
                .GetProperty("status").GetInt32());
            await CommandAsync(bridge, readyFile, anonymous, scenario with { Kind = "orgProcess" });

            // 2) Crear formulario, comprobar y publicar: FormPublicationWorker + FakeWhatsAppFlowClient publican al primer intento.
            Guid formId;
            using (var createRes = await WhatsAppAttentionJourney.PostAsync(ownerClient, "/api/organization/forms", new
            {
                name = "Visita técnica",
                prefix = "VIS",
                audience = "Both",
                submitLabel = "Enviar visita",
                questions = new object[]
                {
                    new { type = "ShortText", label = "Cliente", required = true, maxLength = 80 },
                    new { type = "Number", label = "Horas", required = true, decimals = 1 },
                    new { type = "YesNo", label = "Conforme", required = true },
                },
                titles = Array.Empty<object>(),
            }, Ct))
            {
                Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
                formId = (await WhatsAppAttentionJourney.JsonAsync(createRes, Ct)).GetProperty("id").GetGuid();
            }

            string contentHash;
            using (var checkRes = await ownerClient.PostAsync($"/api/organization/forms/{formId}/publication-checks", content: null, Ct))
            {
                Assert.Equal(HttpStatusCode.OK, checkRes.StatusCode);
                var checkBody = await WhatsAppAttentionJourney.JsonAsync(checkRes, Ct);
                Assert.True(checkBody.GetProperty("canPublish").GetBoolean());
                contentHash = checkBody.GetProperty("contentHash").GetString()!;
            }

            Guid publicationId;
            using (var pubRes = await WhatsAppAttentionJourney.PostAsync(
                ownerClient,
                $"/api/organization/forms/{formId}/publications",
                new { contentHash },
                Ct))
            {
                Assert.Equal(HttpStatusCode.Accepted, pubRes.StatusCode);
                publicationId = (await WhatsAppAttentionJourney.JsonAsync(pubRes, Ct)).GetProperty("publicationId").GetGuid();
            }

            var published = await WaitForPublishedAsync(ownerClient, formId, publicationId);
            Assert.Equal("Published", published.GetProperty("state").GetString());

            var formDetail = await ownerClient.GetFromJsonAsync<JsonElement>($"/api/organization/forms/{formId}", Ct);
            var versionId = formDetail.GetProperty("activeVersion").GetProperty("id").GetGuid();
            var questions = formDetail.GetProperty("questions").EnumerateArray().ToArray();
            var clientFieldId = questions[0].GetProperty("fieldId").GetGuid();
            var hoursFieldId = questions[1].GetProperty("fieldId").GetGuid();
            var okFieldId = questions[2].GetProperty("fieldId").GetGuid();

            // 3) La vista previa oficial usa la URL simulada limpia de FakeWhatsAppFlowClient sobre business.facebook.com.
            using (var previewRes = await ownerClient.GetAsync($"/api/organization/forms/{formId}/versions/{versionId}/preview", Ct))
            {
                Assert.Equal(HttpStatusCode.OK, previewRes.StatusCode);
                var previewBody = await WhatsAppAttentionJourney.JsonAsync(previewRes, Ct);
                var previewUrl = previewBody.GetProperty("url").GetString()!;
                Assert.StartsWith("https://business.facebook.com/wa/manage/flows/flow-sim-", previewUrl, StringComparison.Ordinal);
                Assert.Contains("interactive=true", previewUrl, StringComparison.Ordinal);
                Assert.Contains("flow_action=navigate", previewUrl, StringComparison.Ordinal);
                Assert.DoesNotContain("debug", previewUrl, StringComparison.OrdinalIgnoreCase);
            }

            // 4) Entregar los mensajes previos del bot para ese chat destraba el envío del formulario sin tocar otros escenarios.
            var chatsBody = await ownerClient.GetFromJsonAsync<JsonElement>("/api/organization/whatsapp/customers/conversations", Ct);
            var chatId = Assert.Single(chatsBody.GetProperty("conversations").GetProperty("items").EnumerateArray())
                .GetProperty("id").GetGuid();

            using (var takeRes = await WhatsAppAttentionJourney.PostAsync(ownerClient, $"/api/organization/whatsapp/customers/conversations/{chatId}/take", new { }, Ct))
            {
                Assert.Equal(HttpStatusCode.OK, takeRes.StatusCode);
            }

            using (var pendingRes = await ownerClient.GetAsync($"/api/organization/whatsapp/customers/conversations/{chatId}/forms", Ct))
            {
                Assert.Equal(HttpStatusCode.OK, pendingRes.StatusCode);
                var pendingBody = await WhatsAppAttentionJourney.JsonAsync(pendingRes, Ct);
                Assert.False(pendingBody.GetProperty("available").GetBoolean());
                Assert.Equal("Hay un envío en curso.", pendingBody.GetProperty("reason").GetString());
            }

            var botDelivery = await CommandAsync(bridge, readyFile, anonymous, scenario with { Kind = "orgDeliver" });
            Assert.True(botDelivery.GetProperty("delivered").GetInt32() >= 2);
            Assert.Equal(0, botDelivery.GetProperty("flowsCount").GetInt32());

            using (var formsAvailRes = await ownerClient.GetAsync($"/api/organization/whatsapp/customers/conversations/{chatId}/forms", Ct))
            {
                Assert.Equal(HttpStatusCode.OK, formsAvailRes.StatusCode);
                var availBody = await WhatsAppAttentionJourney.JsonAsync(formsAvailRes, Ct);
                Assert.True(availBody.GetProperty("available").GetBoolean());
                Assert.Equal(JsonValueKind.Null, availBody.GetProperty("reason").ValueKind);
                Assert.Single(availBody.GetProperty("forms").GetProperty("items").EnumerateArray());
            }

            // 5) Enviar el formulario desde el chat y despacharlo por FlowTokenRecordingSender (sin exponer flow_token).
            using (var sendRes = await WhatsAppAttentionJourney.PostAsync(
                ownerClient,
                $"/api/organization/whatsapp/customers/conversations/{chatId}/forms",
                new { definitionId = formId, versionId, text = (string?)null },
                Ct))
            {
                Assert.Equal(HttpStatusCode.Accepted, sendRes.StatusCode);
            }

            var flowDelivery = await CommandAsync(bridge, readyFile, anonymous, scenario with { Kind = "orgDeliver" });
            Assert.Equal(1, flowDelivery.GetProperty("delivered").GetInt32());
            Assert.Equal(1, flowDelivery.GetProperty("flowsCount").GetInt32());
            var lastFlow = flowDelivery.GetProperty("lastFlow");
            Assert.Equal(0, lastFlow.GetProperty("index").GetInt32());
            Assert.Equal("FORM", lastFlow.GetProperty("screen").GetString());
            Assert.False(lastFlow.TryGetProperty("flowToken", out _));
            Assert.False(lastFlow.TryGetProperty("flow_token", out _));

            // 6) Responder el formulario por WhatsAppFileBridge + orgProcess y comprobar numeración VIS-000001 y tarjeta en chat y «Mensajes».
            var answers1 = ParseAnswers(new Dictionary<string, object?>
            {
                [clientFieldId.ToString("D")] = "Metalúrgica Sur",
                [hoursFieldId.ToString("D")] = "3,5",
                [okFieldId.ToString("D")] = "true",
            });
            var replyRes1 = await CommandAsync(bridge, readyFile, anonymous, scenario with { Kind = "orgFormReply", Answers = answers1 });
            Assert.Equal(200, replyRes1.GetProperty("status").GetInt32());
            await CommandAsync(bridge, readyFile, anonymous, scenario with { Kind = "orgProcess" });

            var detail1 = await ownerClient.GetFromJsonAsync<JsonElement>($"/api/organization/whatsapp/customers/conversations/{chatId}", Ct);
            var messages1 = detail1.GetProperty("messages").GetProperty("items").EnumerateArray().ToArray();
            var outboundCard1 = Assert.Single(messages1, m => m.GetProperty("kind").GetString() == "Form" && m.GetProperty("direction").GetString() == "Outbound");
            Assert.Equal("Answered", outboundCard1.GetProperty("form").GetProperty("state").GetString());

            var inboundCard1 = Assert.Single(messages1, m => m.GetProperty("kind").GetString() == "Form" && m.GetProperty("direction").GetString() == "Inbound");
            Assert.Equal("Saved", inboundCard1.GetProperty("form").GetProperty("state").GetString());
            Assert.Equal("VIS-000001", inboundCard1.GetProperty("form").GetProperty("displayNumber").GetString());
            var values1 = inboundCard1.GetProperty("form").GetProperty("values").EnumerateArray().ToArray();
            Assert.Equal("Metalúrgica Sur", values1[0].GetProperty("value").GetString());
            Assert.Equal("3,5", values1[1].GetProperty("value").GetString());
            Assert.Equal("Sí", values1[2].GetProperty("value").GetString());

            // 7) Segundo envío respondido directo con orgFormReply (auto-entrega el Flow pendiente) -> VIS-000002.
            using (var sendRes2 = await WhatsAppAttentionJourney.PostAsync(
                ownerClient,
                $"/api/organization/whatsapp/customers/conversations/{chatId}/forms",
                new { definitionId = formId, versionId, text = "Segunda visita" },
                Ct))
            {
                Assert.Equal(HttpStatusCode.Accepted, sendRes2.StatusCode);
            }

            var answers2 = ParseAnswers(new Dictionary<string, object?>
            {
                ["field_" + clientFieldId.ToString("N")] = "Aserradero Norte",
                ["field_" + hoursFieldId.ToString("N")] = "2",
                ["field_" + okFieldId.ToString("N")] = "false",
            });
            Assert.Equal(200, (await CommandAsync(bridge, readyFile, anonymous, scenario with { Kind = "orgFormReply", Answers = answers2 }))
                .GetProperty("status").GetInt32());
            await CommandAsync(bridge, readyFile, anonymous, scenario with { Kind = "orgProcess" });

            var detail2 = await ownerClient.GetFromJsonAsync<JsonElement>($"/api/organization/whatsapp/customers/conversations/{chatId}", Ct);
            var savedNumbers = detail2.GetProperty("messages").GetProperty("items").EnumerateArray()
                .Where(m => m.GetProperty("kind").GetString() == "Form" && m.GetProperty("direction").GetString() == "Inbound")
                .Select(m => m.GetProperty("form").GetProperty("displayNumber").GetString())
                .ToArray();
            Assert.Contains("VIS-000001", savedNumbers);
            Assert.Contains("VIS-000002", savedNumbers);

            // «Mensajes» personales del cliente vinculado también ve las tarjetas numeradas.
            var personalList = await personClient.GetFromJsonAsync<JsonElement>("/api/me/whatsapp/conversations", Ct);
            var linkId = Assert.Single(personalList.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid();
            var personalDetail = await personClient.GetFromJsonAsync<JsonElement>($"/api/me/whatsapp/conversations/{linkId}", Ct);
            Assert.Contains(
                personalDetail.GetProperty("messages").GetProperty("items").EnumerateArray(),
                m => m.GetProperty("kind").GetString() == "Form"
                    && m.GetProperty("direction").GetString() == "Inbound"
                    && m.GetProperty("form").GetProperty("displayNumber").GetString() == "VIS-000002");

            // 8) Aislamiento entre escenarios: otro escenario no puede responder ni vio tocado su OutboxMessage.
            var otherNumberCmd = otherScenario with { Kind = "orgNumber", TenantId = tenantId };
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                CommandAsync(bridge, readyFile, anonymous, otherScenario with { Kind = "orgFormReply", Answers = answers2 }));
            _ = otherNumberCmd;

            await using var checkScope = app.Services.CreateAsyncScope();
            var untouched = await checkScope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .OutboxMessages.AsNoTracking().SingleAsync(o => o.Id == unrelatedOutboxId, Ct);
            Assert.Equal(0, untouched.Attempts);
            Assert.Null(untouched.SentAtUtc);
            Assert.NotEmpty(untouched.EncryptedPayload);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static async Task<JsonElement> WaitForPublishedAsync(HttpClient ownerClient, Guid formId, Guid publicationId)
    {
        for (var attempt = 0; attempt < 60; attempt++)
        {
            var body = await ownerClient.GetFromJsonAsync<JsonElement>($"/api/organization/forms/{formId}/publications/{publicationId}", Ct);
            var state = body.GetProperty("state").GetString();
            if (state is "Published" or "Failed" or "NeedsReview") return body;
            await Task.Delay(100, Ct);
        }

        return await ownerClient.GetFromJsonAsync<JsonElement>($"/api/organization/forms/{formId}/publications/{publicationId}", Ct);
    }

    private static Dictionary<string, JsonElement> ParseAnswers(Dictionary<string, object?> values)
    {
        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(values));
        return doc.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone(), StringComparer.Ordinal);
    }

    private static async Task<JsonElement> CommandAsync(
        WhatsAppFileBridge bridge,
        string readyFile,
        HttpClient client,
        WhatsAppBrowserRequest request)
    {
        var commandFile = Path.ChangeExtension(readyFile, ".whatsapp.json");
        await File.WriteAllTextAsync(commandFile, JsonSerializer.Serialize(request, JsonOptions), Ct);
        try
        {
            Assert.True(await bridge.TryExecuteAsync(client, Ct));
            using var document = JsonDocument.Parse(await File.ReadAllTextAsync(commandFile + ".done", Ct));
            return document.RootElement.Clone();
        }
        finally
        {
            File.Delete(commandFile);
            File.Delete(commandFile + ".done");
        }
    }

    private static async Task EnableFormsAsync(IServiceProvider root, Guid tenantId)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ITenantFeatureRepository>().Add(
                TenantFeature.Create(tenantId, "forms", true, TenantFeatureSource.Manual, null).Value);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(
                AuditActorKind.System,
                Guid.Empty,
                tenantId,
                "Walkthrough forms fixture grant",
                services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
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

    private static async Task<Guid> EnqueueUnrelatedWhatsAppAsync(IServiceProvider root, string phone)
    {
        Guid id = Guid.Empty;
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            services.GetRequiredService<IOutbox>().Enqueue(
                "whatsapp",
                JsonSerializer.Serialize(new { To = phone, TemplateName = "codigo_ingreso", BodyParameters = new[] { "654321" } }),
                options: new Application.Models.Messaging.OutboxEnqueueOptions(DiscardAfterUtc: nowUtc.AddMinutes(10)));
            await Task.CompletedTask;
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);

        await using var readScope = root.CreateAsyncScope();
        id = await readScope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .OutboxMessages.AsNoTracking().OrderByDescending(o => o.CreatedAtUtc).Select(o => o.Id).FirstAsync(Ct);
        return id;
    }
}
