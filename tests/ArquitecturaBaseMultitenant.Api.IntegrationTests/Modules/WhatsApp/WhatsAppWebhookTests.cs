using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.AspNetCore.TestHost;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

public sealed class WhatsAppWebhookTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Secret = "webhook-fixture-secret";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private WebApplicationFactory<Program> Host(CommitProbe? probe = null, Action<IWebHostBuilder>? configure = null) =>
        factory.WithWebHostBuilder(builder =>
    {
        configure?.Invoke(builder);
        builder.UseSetting("WhatsApp:PhoneNumberId", "fixture-number");
        builder.UseSetting("WhatsApp:AccessToken", "fixture-access");
        builder.UseSetting("WhatsApp:AppSecret", Secret);
        builder.UseSetting("WhatsApp:VerifyToken", "fixture-verify");
        builder.UseSetting("WhatsApp:ProcessInboundInBackground", "false");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IWhatsAppInboundConsumer>();
            if (probe is not null)
            {
                services.RemoveAll<IUnitOfWork>();
                services.AddScoped<IUnitOfWork>(provider => new ObservedUnitOfWork(
                    ActivatorUtilities.CreateInstance<UnitOfWork>(provider),
                    provider.GetRequiredService<ApplicationDbContext>(), probe));
            }
        });
    });

    [Fact]
    public async Task Exact_bytes_require_their_own_signature_and_invalid_challenges_are_rejected()
    {
        await using var app = Host(); using var client = app.CreateClient();
        const string original = "{\"object\":\"whatsapp_business_account\",\"entry\":[],\"ignored\":\"\\u00e1\"}";
        using var request = new HttpRequestMessage(HttpMethod.Post, "/webhooks/whatsapp") { Content = new StringContent(original + " ", Encoding.UTF8, "application/json") };
        request.Headers.Add("X-Hub-Signature-256", "sha256=" + Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), Encoding.UTF8.GetBytes(original))));
        using var altered = await client.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, altered.StatusCode);
        using var exact = await SendAsync(client, original, true); Assert.Equal(HttpStatusCode.OK, exact.StatusCode);
        foreach (var query in new[] { "hub.mode=subscribe&hub.verify_token=wrong&hub.challenge=ok", "hub.mode=other&hub.verify_token=fixture-verify&hub.challenge=ok", "hub.mode=subscribe&hub.verify_token=fixture-verify" })
        { using var response = await client.GetAsync("/webhooks/whatsapp?" + query, Ct); Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode); }
    }

    [Fact]
    public async Task Ack_waits_for_commit_and_real_unique_rollback_replays_other_new_items_in_fresh_scope()
    {
        var probe = new CommitProbe();
        await using var app = Host(probe); using var client = app.CreateClient();
        var existingId = Guid.NewGuid().ToString("N");
        using var existing = await SendAsync(client, Envelope([Message(existingId, "Primero")]), true);
        Assert.Equal(HttpStatusCode.OK, existing.StatusCode);
        var newId = Guid.NewGuid().ToString("N");
        probe.DuplicateWamid = existingId; probe.Enabled = true;
        var responseTask = SendAsync(client, Envelope([Message(existingId, "Repetido"), Message(newId, "Nuevo")]), true);
        await probe.BeforeCommit.Task.WaitAsync(Ct);
        Assert.False(responseTask.IsCompleted);
        await using (var read = app.Services.CreateAsyncScope())
            Assert.False(await read.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppMessage>().AnyAsync(value => value.Wamid == newId, Ct));
        probe.Release.SetResult();
        using var response = await responseTask; Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, probe.ContextIds.Distinct().Count());
        await using var final = app.Services.CreateAsyncScope();
        Assert.Equal(2, await final.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppMessage>().CountAsync(value => value.Wamid == existingId || value.Wamid == newId, Ct));
    }

    [Fact]
    public async Task Webhook_rate_limit_uses_module_code_localized_detail_and_retry_metadata()
    {
        var clock = TestRateLimits.BeforeWindowEnd(factory.Services, RateLimitProfile.WhatsAppWebhook);
        // E9: el webhook cuenta en su cuota compartida, de arranque en esta base, y conserva su código al llegar al tope.
        await using var app = Host(configure: builder =>
        {
            builder.UseSetting("RateLimiting:WhatsAppWebhook:PermitLimit", "2");
            builder.ConfigureTestServices(services => services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock)));
            builder.UseSetting("Cache:Environment", "wh-" + Guid.NewGuid().ToString("N")[..20]);
        });
        using var client = app.CreateClient();
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en");
        for (var index = 0; index < 2; index++)
        {
            using var response = await SendAsync(client, Envelope([]), true);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        using var rejected = await SendAsync(client, Envelope([]), true);
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        var problem = await rejected.Content.ReadFromJsonAsync<JsonObject>(Ct);
        Assert.Equal("WhatsApp.Webhook.TooManyRequests", problem?["code"]?.GetValue<string>());
        Assert.NotNull(problem?["traceId"]);
        Assert.Equal(1, problem?["retryAfter"]?.GetValue<int>());
        Assert.Equal(TimeSpan.FromSeconds(1), rejected.Headers.RetryAfter?.Delta);
        Assert.Contains("requests", problem?["detail"]?.GetValue<string>(), StringComparison.OrdinalIgnoreCase);

        clock.Advance(TimeSpan.FromMilliseconds(1));
        using var renewed = await SendAsync(client, Envelope([]), true);
        Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
    }

    [Fact]
    public async Task Webhook_verify_get_enforces_login_verify_quota_with_module_rejection()
    {
        var clock = TestRateLimits.BeforeWindowEnd(factory.Services, RateLimitProfile.LoginVerify);
        await using var app = Host(configure: builder =>
        {
            builder.UseSetting("RateLimiting:LoginVerify:PermitLimit", "2");
            builder.ConfigureTestServices(services => services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock)));
            builder.UseSetting("Cache:Environment", "wh-get-" + Guid.NewGuid().ToString("N")[..16]);
        });
        using var client = app.CreateClient();
        const string path = "/webhooks/whatsapp?hub.mode=subscribe&hub.verify_token=fixture-verify&hub.challenge=ok";
        for (var index = 0; index < 2; index++)
        {
            using var response = await client.GetAsync(path, Ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("ok", await response.Content.ReadAsStringAsync(Ct));
        }

        using var rejected = await client.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        var problem = await rejected.Content.ReadFromJsonAsync<JsonObject>(Ct);
        Assert.Equal("WhatsApp.Webhook.TooManyRequests", problem?["code"]?.GetValue<string>());
        Assert.NotNull(problem?["traceId"]);
        Assert.Equal(1, problem?["retryAfter"]?.GetValue<int>());
        Assert.Equal(TimeSpan.FromSeconds(1), rejected.Headers.RetryAfter?.Delta);

        clock.Advance(TimeSpan.FromMilliseconds(1));
        using var renewed = await client.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
        Assert.Equal("ok", await renewed.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Signature_is_checked_before_json_binding_and_challenge_opens_no_session()
    {
        await using var application = Host();
        using var client = application.CreateClient(new() { HandleCookies = false });
        using var invalid = await SendAsync(client, "{broken", signed: false);
        Assert.Equal(HttpStatusCode.Unauthorized, invalid.StatusCode);
        Assert.Equal("WhatsApp.Webhook.InvalidSignature", (await invalid.Content.ReadFromJsonAsync<JsonObject>(Ct))?["code"]?.GetValue<string>());
        using var malformed = await SendAsync(client, "{broken", signed: true);
        Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
        Assert.Equal("WhatsApp.Webhook.InvalidPayload", (await malformed.Content.ReadFromJsonAsync<JsonObject>(Ct))?["code"]?.GetValue<string>());
        using var valid = await SendAsync(client, " { \"object\" : \"whatsapp_business_account\", \"entry\":[] } ", signed: true);
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        Assert.False(valid.Headers.Contains("Set-Cookie"));
        using var challenge = await client.GetAsync("/webhooks/whatsapp?hub.mode=subscribe&hub.verify_token=fixture-verify&hub.challenge=12345", Ct);
        Assert.Equal(HttpStatusCode.OK, challenge.StatusCode);
        Assert.Equal("12345", await challenge.Content.ReadAsStringAsync(Ct));
        Assert.False(challenge.Headers.Contains("Set-Cookie"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(1L)]
    [InlineData(6L * 1024 * 1024)]
    public async Task Real_byte_limit_precedes_json_even_when_length_is_missing_or_false(long? reportedLength)
    {
        await using var application = Host();
        using var client = application.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/webhooks/whatsapp") { Content = new LyingContent(new byte[5 * 1024 * 1024 + 1], reportedLength) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        using var response = await client.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonObject>(Ct);
        Assert.Equal("WhatsApp.Webhook.PayloadTooLarge", problem?["code"]?.GetValue<string>());
        Assert.NotNull(problem?["traceId"]);
    }

    [Fact]
    public async Task Batch_is_durable_deduplicated_and_uses_only_the_configured_destination()
    {
        await using var application = Host(); using var client = application.CreateClient();
        var prefix = Guid.NewGuid().ToString("N");
        var body = Envelope([Message(prefix + "-safe", "Hola, qué tal"), Message(prefix + "-otp", "123 456"),
            Message(prefix + "-url", "https://example.test/auth?token=private"), Message(prefix + "-token", new string('a', 43)),
            new { unexpected = true }, Message(prefix + "-safe", "duplicate")]);
        using var first = await SendAsync(client, body, true);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var replays = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => SendAsync(client, body, true)));
        foreach (var replay in replays) { using (replay) Assert.Equal(HttpStatusCode.OK, replay.StatusCode); }
        using var foreign = await SendAsync(client, Envelope([Message(prefix + "-foreign", "Hola")], number: "foreign-number"), true);
        Assert.Equal(HttpStatusCode.OK, foreign.StatusCode);
        await using var scope = application.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var rows = await context.Set<WhatsAppMessage>().AsNoTracking().Where(value => value.Wamid.StartsWith(prefix)).ToArrayAsync(Ct);
        Assert.Equal(4, rows.Length);
        var safe = Assert.Single(rows, value => value.Wamid == prefix + "-safe");
        Assert.Equal("Hola, qué tal", scope.ServiceProvider.GetRequiredService<IPayloadProtector>().Unprotect(safe.EncryptedText!));
        Assert.All(rows.Where(value => value != safe), row => { Assert.Null(row.EncryptedText); Assert.Equal(WhatsAppMessageKind.Authentication, row.Kind); });
        Assert.All(rows, row => { Assert.Null(row.OriginalUserId); Assert.Null(row.OriginalMethodId); Assert.Equal(0, row.Attempts); Assert.Null(row.ProcessedAtUtc); });
        Assert.Null((await scope.ServiceProvider.GetRequiredService<IWhatsAppInboundService>().ClaimAsync(Ct)).Value);
    }

    [Fact]
    public async Task Received_owner_is_captured_from_verified_phone_and_replay_cannot_reassign_it()
    {
        await using var app = Host(); using var client = app.CreateClient();
        Guid owner = Guid.Empty; Guid methodId = Guid.Empty;
        await using (var scope = app.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                owner = (await scope.ServiceProvider.GetRequiredService<IUserRepository>().CreateAsync(null, "es-AR", "America/Argentina/Buenos_Aires", ct)).Id;
                var method = LoginMethod.CreatePhone(owner, PhoneNumber.Create("+5491134567891").Value);
                method.Verify(scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime); methodId = method.Id;
                scope.ServiceProvider.GetRequiredService<ILoginMethodRepository>().Add(method); return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        var id = Guid.NewGuid().ToString("N");
        var body = Envelope([new { id, from = "5491134567891", timestamp = "1791400000", type = "text", text = new { body = "Hola" } }]);
        using var received = await SendAsync(client, body, true); Assert.Equal(HttpStatusCode.OK, received.StatusCode);
        await using (var scope = app.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                context.LoginMethods.Remove(await context.LoginMethods.SingleAsync(value => value.Id == methodId, ct));
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        using var replay = await SendAsync(client, body, true); Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        await using var read = app.Services.CreateAsyncScope();
        var row = await read.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppMessage>().AsNoTracking().SingleAsync(value => value.Wamid == id, Ct);
        Assert.Equal(owner, row.OriginalUserId); Assert.Equal(methodId, row.OriginalMethodId);
    }

    [Fact]
    public async Task Early_callbacks_are_retained_and_reconciled_without_contact_or_owner_transfer()
    {
        await using var application = Host(); using var client = application.CreateClient();
        var id = Guid.NewGuid().ToString("N"); var owner = Guid.NewGuid();
        using var callbacks = await SendAsync(client, Envelope([], [Status(id, "read", "1791400003"), Status(id, "delivered", "1791400002")]), true);
        Assert.Equal(HttpStatusCode.OK, callbacks.StatusCode);
        await using (var scope = application.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(ct =>
            {
                var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var sentAtUtc = new DateTime(2026, 10, 8, 12, 0, 0, DateTimeKind.Utc);
                var outbox = OutboxMessage.Enqueue("observer-fixture", "ciphertext", sentAtUtc, owner, discardAfterUtc: sentAtUtc.AddHours(24));
                context.OutboxMessages.Add(outbox);
                // Guardar primero como lo hace Complete en un caso posterior.
                return Task.FromResult(Result.Success(outbox.Id));
            }, CommitPolicy.OnSuccess, Ct);
        }
        await using (var scope = application.Services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var outbox = await context.OutboxMessages.AsNoTracking().SingleAsync(value => value.UserId == owner, Ct);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                await scope.ServiceProvider.GetServices<IOutboxDeliveryObserver>().Single(value => value.Key == "whatsapp").RecordAcceptedAsync(outbox.Id,
                    OutboxDeliveryReceipt.Accepted(id, "fixture-number", "Authentication"), new DateTime(2026, 10, 8, 12, 0, 0, DateTimeKind.Utc), ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }
        using var late = await SendAsync(client, Envelope([], [Status(id, "sent", "1791400010")]), true);
        Assert.Equal(HttpStatusCode.OK, late.StatusCode);
        await using var read = application.Services.CreateAsyncScope();
        var rows = await read.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppMessage>().AsNoTracking().Where(value => value.Wamid == id).ToArrayAsync(Ct);
        Assert.Equal(4, rows.Length);
        var accepted = Assert.Single(rows, value => value.EventType == "accepted");
        Assert.Equal(WhatsAppMessageStatus.Read, accepted.Status);
        Assert.Equal(owner, accepted.OriginalUserId);
        Assert.All(rows.Where(value => value.EventType is "read" or "delivered"), value => Assert.Null(value.OriginalUserId));
        Assert.All(rows, value => { Assert.Null(value.ContactId); Assert.Null(value.EncryptedText); Assert.NotNull(value.ProcessedAtUtc); });
    }

    [Theory]
    [InlineData("123456")]
    [InlineData("12-34-56")]
    [InlineData("1 2 3 4 5 6")]
    [InlineData("Bearer abc")]
    public async Task Common_credentials_are_metadata_only(string text)
    {
        await using var application = Host(); using var client = application.CreateClient();
        var id = Guid.NewGuid().ToString("N");
        using var response = await SendAsync(client, Envelope([Message(id, text)]), true);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var scope = application.Services.CreateAsyncScope();
        var message = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppMessage>().AsNoTracking().SingleAsync(value => value.Wamid == id, Ct);
        Assert.Null(message.EncryptedText); Assert.Equal(WhatsAppMessageKind.Authentication, message.Kind);
    }

    [Fact]
    public async Task The_platform_number_reads_the_profile_name_but_does_not_keep_it()
    {
        await using var application = Host(); using var client = application.CreateClient();
        var id = Guid.NewGuid().ToString("N");
        var body = JsonSerializer.Serialize(new
        {
            @object = "whatsapp_business_account",
            entry = new[] { new { changes = new[] { new { field = "messages", value = new
            {
                metadata = new { phone_number_id = "fixture-number" },
                contacts = new[] { new { profile = new { name = "Ana Pérez" }, wa_id = "5491134567890" } },
                messages = new[] { Message(id, "Hola, qué tal") },
            } } } } },
        });
        using var response = await SendAsync(client, body, true);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var scope = application.Services.CreateAsyncScope();
        var message = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppMessage>().AsNoTracking().SingleAsync(value => value.Wamid == id, Ct);
        // El número de Plataforma no crea contactos de una organización (C14 de la E12): el nombre no se guarda.
        Assert.NotNull(message.EncryptedText); Assert.Null(message.EncryptedProfileName);
    }

    [Fact]
    public async Task Inbound_messages_and_echoes_for_an_organization_with_whatsapp_off_return_200_without_saving_contacts_or_messages_while_statuses_are_kept()
    {
        var orgNumberId = WhatsAppAttentionJourney.NewNumberId();
        var wabaId = "waba-" + orgNumberId;
        var graph = new FakeGraph();
        await using var isolatedFactory = new ApiFactory();
        await isolatedFactory.InitializeAsync();
        await using var app = isolatedFactory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("WhatsApp:PhoneNumberId", "fixture-number");
            builder.UseSetting("WhatsApp:AccessToken", "fixture-access");
            builder.UseSetting("WhatsApp:AppSecret", Secret);
            builder.UseSetting("WhatsApp:VerifyToken", "fixture-verify");
            builder.UseSetting("WhatsApp:AppId", "app-fixture");
            builder.UseSetting("WhatsApp:EmbeddedSignupConfigId", "config-fixture");
            builder.UseSetting("WhatsApp:ProcessInboundInBackground", "false");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IWhatsAppInboundConsumer>();
                services.RemoveAll<IWhatsAppGraphClient>();
                services.AddSingleton<IWhatsAppGraphClient>(graph);
                services.RemoveAll<IWhatsAppTemplateClient>();
                services.AddSingleton<IWhatsAppTemplateClient>(new FakeTemplates());
            });
        });

        using var platform = app.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var operatorAccount = await AccountJourney.RegisterAsync(app, platform, Ct);
        await PlatformOperators.GrantAsync(app.Services, operatorAccount.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(platform, "platform", Ct);

        using var ownerClient = app.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(app, ownerClient, Ct);
        var tenantId = await OrganizationJourney.StageAsync(isolatedFactory, owner, "WA Off " + Guid.NewGuid().ToString("N")[..8], Ct);
        await AccountJourney.AuthorizeAsync(ownerClient, "business", Ct, tenantId);

        // Prendemos WhatsApp, conectamos el número de la organización y dejamos un envío aceptado previo para probar el callback de estado.
        uint version;
        using (var enable = await platform.PutAsJsonAsync($"/api/platform/tenants/{tenantId:D}/features/{WhatsAppFeature.Key}",
            new { enabled = true, source = "Manual", version = 0u, reason = "Habilitar para conectar" }, Ct))
            version = await SavedVersion.ReadAsync(enable, Ct);
        using (var connected = await WhatsAppAttentionJourney.PostAsync(ownerClient, "/api/organization/whatsapp/numbers",
            new { code = "signup-code", phoneNumberId = orgNumberId, wabaId, coexistence = true }, Ct))
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);

        var priorWamid = "wamid.prior." + Guid.NewGuid().ToString("N");
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            Guid outboxId = Guid.Empty;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                var outbox = OutboxMessage.Enqueue("whatsapp", "ciphertext", nowUtc, owner.UserId, discardAfterUtc: nowUtc.AddHours(24));
                db.OutboxMessages.Add(outbox);
                outboxId = outbox.Id;
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                await services.GetServices<IOutboxDeliveryObserver>().Single(value => value.Key == "whatsapp")
                    .RecordAcceptedAsync(outboxId, OutboxDeliveryReceipt.Accepted(priorWamid, orgNumberId, "Utility"), nowUtc, ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }

        // Apagamos el módulo de WhatsApp de la organización.
        using (var disable = await platform.PutAsJsonAsync($"/api/platform/tenants/{tenantId:D}/features/{WhatsAppFeature.Key}",
            new { enabled = false, source = "Manual", version, reason = "Apagar WhatsApp" }, Ct))
            Assert.Equal(HttpStatusCode.OK, disable.StatusCode);

        // Con el módulo apagado llegan un mensaje entrante de un remitente nuevo, un eco en coexistencia y un status del envío previo.
        var inboundSender = WhatsAppAttentionJourney.NewPhone();
        var echoRecipient = WhatsAppAttentionJourney.NewPhone();
        var inboundWamid = "wamid.in.off." + Guid.NewGuid().ToString("N");
        var echoWamid = "wamid.echo.off." + Guid.NewGuid().ToString("N");
        var platformWamid = "wamid.plat." + Guid.NewGuid().ToString("N");
        var batchBody = JsonSerializer.Serialize(new
        {
            @object = "whatsapp_business_account",
            entry = new[]
            {
                new
                {
                    id = wabaId,
                    changes = new object[]
                    {
                        new
                        {
                            field = "messages",
                            value = new
                            {
                                messaging_product = "whatsapp",
                                metadata = new { display_phone_number = "5491100000000", phone_number_id = orgNumberId },
                                contacts = new[] { new { profile = new { name = "Remitente Nuevo" }, wa_id = inboundSender[1..] } },
                                messages = new[] { new { id = inboundWamid, from = inboundSender[1..], timestamp = "1791400000", type = "text", text = new { body = "Texto privado que no debe guardarse" } } },
                                statuses = new[] { Status(priorWamid, "delivered", "1791400005") },
                            },
                        },
                        new
                        {
                            field = "smb_message_echoes",
                            value = new
                            {
                                messaging_product = "whatsapp",
                                metadata = new { display_phone_number = "5491100000000", phone_number_id = orgNumberId },
                                message_echoes = new[] { new { from = "5491100000000", to = echoRecipient[1..], id = echoWamid, timestamp = "1791400001", type = "text", text = new { body = "Eco que no debe guardarse" } } },
                            },
                        },
                    },
                },
            },
        });

        using var anonymous = app.CreateClient();
        using var offResponse = await SendAsync(anonymous, batchBody, signed: true);
        Assert.Equal(HttpStatusCode.OK, offResponse.StatusCode);

        // El número de Plataforma sigue atendiendo mensajes aunque otra organización tenga el módulo apagado.
        using var platformResponse = await SendAsync(anonymous, Envelope([Message(platformWamid, "Hola plataforma")]), signed: true);
        Assert.Equal(HttpStatusCode.OK, platformResponse.StatusCode);

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.False(await db.Set<WhatsAppContact>().AsNoTracking()
                .AnyAsync(contact => contact.WaId == inboundSender || contact.WaId == echoRecipient, Ct));
            Assert.False(await db.Set<WhatsAppMessage>().AsNoTracking()
                .AnyAsync(row => row.Wamid == inboundWamid || row.Wamid == echoWamid, Ct));

            var deliveryRows = await db.Set<WhatsAppMessage>().AsNoTracking()
                .Where(row => row.Wamid == priorWamid).ToArrayAsync(Ct);
            Assert.Contains(deliveryRows, row => row.EventType == "delivered");
            Assert.Equal(WhatsAppMessageStatus.Delivered, Assert.Single(deliveryRows, row => row.EventType == "accepted").Status);

            Assert.True(await db.Set<WhatsAppMessage>().AsNoTracking().AnyAsync(row => row.Wamid == platformWamid, Ct));
        }

        await using (var orgScope = app.Services.CreateAsyncScope())
        {
            using var entered = orgScope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var db = orgScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(0, await db.Set<WhatsAppChat>().CountAsync(Ct));
            Assert.Equal(0, await db.Set<WhatsAppChatMessage>().CountAsync(Ct));
            Assert.Equal(0, await db.Set<WhatsAppCustomer>().CountAsync(Ct));
        }
    }

    [Fact]
    public async Task Status_190_account_restriction_quality_and_full_phrase_opt_out_work_end_to_end()
    {
        await using var isolatedFactory = new ApiFactory();
        await isolatedFactory.InitializeAsync();
        await using var app = WhatsAppAttentionJourney.Host(isolatedFactory, new FakeGraph(), templates: new FakeTemplates()).WithFakeCloud();
        using var owner = WhatsAppAttentionJourney.Client(app);
        await WhatsAppAttentionJourney.OrganizationAsync(isolatedFactory, app, owner, Ct);
        var phoneNumberId = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, phoneNumberId, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var channelJson = await WhatsAppAttentionJourney.JsonAsync(connected, Ct);
        var channelId = channelJson.GetProperty("id").GetGuid();
        var wabaId = "waba-" + phoneNumberId;

        using var anonymous = WhatsAppAttentionJourney.Client(app);
        var customerPhone = WhatsAppAttentionJourney.NewPhone();
        var employeePhone = WhatsAppAttentionJourney.NewPhone();
        // Registra contacto externo y luego opt-out por frase completa ("no recibir más") vs empleado interno.
        await WhatsAppAttentionJourney.ReceiveAsync(app, anonymous, phoneNumberId, customerPhone, "Hola quiero info", Ct);
        using var employeeClient = WhatsAppAttentionJourney.Client(app);
        var employee = await AccountJourney.RegisterAsync(app, employeeClient, Ct);
        Guid tenantId;
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            tenantId = (await services.GetRequiredService<ApplicationDbContext>().Set<WhatsAppChannel>().SingleAsync(c => c.Id == channelId, Ct)).OrganizationId!.Value;
            await OrganizationJourney.AddActiveMemberAsync(isolatedFactory, tenantId, employee.UserId, Ct);
            using (services.GetRequiredService<ITenantScope>().Enter(tenantId))
            {
                await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(ct =>
                {
                    var db = services.GetRequiredService<ApplicationDbContext>();
                    var waId = PhoneNumber.Create(customerPhone).Value.Value;
                    var customer = db.Set<WhatsAppCustomer>().Single(c => c.WaId == waId);
                    customer.ChangeConsent(WhatsAppConsent.Accepted, WhatsAppConsentSource.Manual, services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
                    var phoneMethod = LoginMethod.CreatePhone(employee.UserId, PhoneNumber.Create(employeePhone).Value);
                    Assert.True(phoneMethod.Verify(services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime).IsSuccess);
                    db.Set<LoginMethod>().Add(phoneMethod);
                    return Task.FromResult(Result.Success());
                }, CommitPolicy.OnSuccess, Ct);
            }
        }

        // Frase parcial NO da de baja; frase completa SÍ da de baja y contesta confirmación; empleado NO activa opt-out.
        await WhatsAppAttentionJourney.ReceiveAsync(app, anonymous, phoneNumberId, customerPhone, "No quiero saber de baja hoy", Ct);
        var afterPartial = await WhatsAppAttentionJourney.JsonAsync(await owner.GetAsync($"/api/organization/whatsapp/contacts?search={Uri.EscapeDataString(customerPhone)}", Ct), Ct);
        Assert.Equal("Accepted", afterPartial.GetProperty("contacts").GetProperty("items")[0].GetProperty("consent").GetString());

        await WhatsAppAttentionJourney.ReceiveAsync(app, anonymous, phoneNumberId, customerPhone, "  no recibir más  ", Ct);
        var afterOptOut = await WhatsAppAttentionJourney.JsonAsync(await owner.GetAsync($"/api/organization/whatsapp/contacts?search={Uri.EscapeDataString(customerPhone)}", Ct), Ct);
        Assert.Equal("Unsubscribed", afterOptOut.GetProperty("contacts").GetProperty("items")[0].GetProperty("consent").GetString());
        await WhatsAppAttentionJourney.ReceiveAsync(app, anonymous, phoneNumberId, employeePhone, "STOP", Ct);
        // El empleado va a Internos: su STOP no crea un contacto dado de baja.
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using (services.GetRequiredService<ITenantScope>().Enter(tenantId))
            {
                var employeeWaId = PhoneNumber.Create(employeePhone).Value.Value;
                Assert.False(await services.GetRequiredService<ApplicationDbContext>().Set<WhatsAppCustomer>()
                    .AnyAsync(customer => customer.WaId == employeeWaId, Ct));
            }
        }

        // Webhook account_update (DISABLE / REINSTATE) y quality_update.
        using (var hook1 = await WhatsAppAttentionJourney.WebhookAsync(anonymous, JsonSerializer.Serialize(new
        {
            @object = "whatsapp_business_account",
            entry = new[]
            {
                new
                {
                    id = wabaId,
                    changes = new object[]
                    {
                        new { field = "account_update", value = new { @event = "DISABLED_UPDATE", ban_info = new { waba_ban_state = "DISABLE" } } },
                        new { field = "phone_number_quality_update", value = new { phone_number_id = phoneNumberId, @event = "FLAGGED", new_quality_score = "RED" } },
                    },
                },
            },
        }), Ct))
            Assert.Equal(HttpStatusCode.OK, hook1.StatusCode);

        var restrictedView = await WhatsAppAttentionJourney.JsonAsync(await owner.GetAsync($"/api/organization/whatsapp/numbers/{channelId}", Ct), Ct);
        Assert.Equal(("Restricted", "Red", true, true), (
            restrictedView.GetProperty("status").GetString(),
            restrictedView.GetProperty("qualityRating").GetString(),
            restrictedView.GetProperty("qualityFlagged").GetBoolean(),
            restrictedView.GetProperty("isPermanentlyRestricted").GetBoolean()));

        using (var hook2 = await WhatsAppAttentionJourney.WebhookAsync(anonymous, JsonSerializer.Serialize(new
        {
            @object = "whatsapp_business_account",
            entry = new[]
            {
                new
                {
                    id = wabaId,
                    changes = new object[]
                    {
                        new { field = "account_update", value = new { @event = "DISABLED_UPDATE", ban_info = new { waba_ban_state = "REINSTATE" } } },
                        new { field = "phone_number_quality_update", value = new { phone_number_id = phoneNumberId, @event = "UNFLAGGED", new_quality_score = "GREEN" } },
                    },
                },
            },
        }), Ct))
            Assert.Equal(HttpStatusCode.OK, hook2.StatusCode);

        var healedView = await WhatsAppAttentionJourney.JsonAsync(await owner.GetAsync($"/api/organization/whatsapp/numbers/{channelId}", Ct), Ct);
        Assert.Equal(("Connected", "Green", false), (
            healedView.GetProperty("status").GetString(),
            healedView.GetProperty("qualityRating").GetString(),
            healedView.GetProperty("qualityFlagged").GetBoolean()));

        // Estado 190 pasa el canal a ReconnectRequired.
        using (var hook190 = await WhatsAppAttentionJourney.WebhookAsync(anonymous, Envelope([], [new { id = "wamid.190." + Guid.NewGuid().ToString("N"), status = "failed", timestamp = "1791400100", errors = new[] { new { code = 190 } } }], phoneNumberId), Ct))
            Assert.Equal(HttpStatusCode.OK, hook190.StatusCode);
        var reconnectView = await WhatsAppAttentionJourney.JsonAsync(await owner.GetAsync($"/api/organization/whatsapp/numbers/{channelId}", Ct), Ct);
        Assert.Equal("ReconnectRequired", reconnectView.GetProperty("status").GetString());
    }

    [Fact]
    public async Task A_newer_quality_notice_with_the_same_rating_is_saved_with_its_security_event()
    {
        // KAN-676 (revisión del #76): GREEN de las 300 después de GREEN de las 200 solo mueve la hora. Ese guardado también
        // registra su evento de seguridad; sin él la auditoría rechaza el guardado y el aviso falla en cada reintento.
        // Base propia: el alta siembra la configuración de Plataforma, y en la base de la clase eso fijaría las cuotas que las
        // pruebas de cuota toman de arranque.
        await using var isolatedFactory = new ApiFactory();
        await isolatedFactory.InitializeAsync();
        await using var host = WhatsAppAttentionJourney.Host(isolatedFactory, new FakeGraph());
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(isolatedFactory, host, owner, Ct);
        var phoneNumberId = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, phoneNumberId, Ct))
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        using var anonymous = WhatsAppAttentionJourney.Client(host);

        foreach (var time in new[] { 1_800_000_200L, 1_800_000_300L })
        {
            using var hook = await WhatsAppAttentionJourney.WebhookAsync(anonymous, JsonSerializer.Serialize(new
            {
                @object = "whatsapp_business_account",
                entry = new[]
                {
                    new
                    {
                        id = "waba-" + phoneNumberId,
                        time,
                        changes = new object[]
                        {
                            new { field = "phone_number_quality_update", value = new { phone_number_id = phoneNumberId, @event = "UNFLAGGED", new_quality_score = "GREEN" } },
                        },
                    },
                },
            }), Ct);
            Assert.Equal(HttpStatusCode.OK, hook.StatusCode);
        }

        await using var scope = host.Services.CreateAsyncScope();
        using (scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId))
        {
            var channel = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppChannel>().AsNoTracking()
                .SingleAsync(row => row.PhoneNumberId == phoneNumberId, Ct);
            Assert.Equal((WhatsAppQualityRating.Green, DateTimeOffset.FromUnixTimeSeconds(1_800_000_300).UtcDateTime),
                (channel.QualityRating, channel.QualityRatingEventAtUtc));
        }
    }

    private static object Message(string id, string text) => new { id, from = "5491134567890", timestamp = "1791400000", type = "text", text = new { body = text } };
    private static object Status(string id, string state, string time) => new { id, status = state, timestamp = time };
    private static string Envelope(object[] messages, object[]? statuses = null, string number = "fixture-number") => JsonSerializer.Serialize(new
    {
        @object = "whatsapp_business_account",
        entry = new[] { new { changes = new[] { new { field = "messages", value = new { metadata = new { phone_number_id = number }, messages, statuses = statuses ?? [] } } } } },
    });

    private sealed class LyingContent(byte[] bytes, long? length) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => stream.WriteAsync(bytes).AsTask();
        protected override bool TryComputeLength(out long value) { value = length ?? 0; return length.HasValue; }
    }

    private sealed class CommitProbe
    {
        internal bool Enabled { get; set; }
        internal string? DuplicateWamid { get; set; }
        internal TaskCompletionSource BeforeCommit { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal List<Guid> ContextIds { get; } = [];
    }
    private sealed class ObservedUnitOfWork(IUnitOfWork inner, ApplicationDbContext context, CommitProbe probe) : IUnitOfWork
    {
        public Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CommitPolicy policy, CancellationToken ct) where T : Result =>
            inner.ExecuteInTransactionAsync(async cancellationToken =>
            {
                var result = await work(cancellationToken);
                if (probe.Enabled && context.ChangeTracker.Entries<WhatsAppMessage>().Any(value => value.State == EntityState.Added))
                {
                    probe.ContextIds.Add(context.ContextId.InstanceId);
                    if (probe.DuplicateWamid is { } duplicate)
                    {
                        probe.DuplicateWamid = null;
                        probe.BeforeCommit.SetResult(); await probe.Release.Task.WaitAsync(cancellationToken);
                        // Una violación real de PostgreSQL revierte también el otro elemento nuevo del lote.
                        context.Set<WhatsAppMessage>().Add(WhatsAppMessage.Create("fixture-number", duplicate, "inbound", WhatsAppMessageDirection.Inbound,
                            WhatsAppMessageKind.Text, WhatsAppMessageStatus.Pending, new DateTime(2026, 10, 8, 12, 0, 0, DateTimeKind.Utc), new DateTime(2026, 10, 8, 12, 0, 0, DateTimeKind.Utc)));
                    }
                }
                return result;
            }, policy, ct);
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string body, bool signed)
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/webhooks/whatsapp") { Content = new ByteArrayContent(bytes) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        if (signed) request.Headers.Add("X-Hub-Signature-256", "sha256=" + Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), bytes)));
        return await client.SendAsync(request, Ct);
    }
}
