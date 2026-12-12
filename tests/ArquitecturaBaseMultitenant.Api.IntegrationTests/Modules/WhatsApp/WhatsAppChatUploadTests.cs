using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Globalization;
using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using SkiaSharp;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Filters;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppChatUploadTests
{
    private const string UnreadBodyHeader = "X-Test-Upload-Do-Not-Read";
    private const string Customers = "/api/organization/whatsapp/customers";
    private static readonly byte[] Png = CreatePng();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_accepted_audio_and_its_rejected_caption_have_independent_history_and_only_the_caption_retries(bool platform)
    {
        const string caption = "Este es el horario";
        const string nextText = "Atendemos mañana";
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        var number = NewNumericNumberId();
        var settings = new Dictionary<string, string>
        {
            ["Messaging:Outbox:Channels:whatsapp:MaxAttempts"] = "2",
        };
        if (platform)
        {
            settings["WhatsApp:PhoneNumberId"] = number;
            settings["WhatsApp:AccessToken"] = "configured-token";
            settings["WhatsApp:BusinessAccountId"] = "waba-" + number;
        }
        await using var fixture = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), settings: settings);
        await using var host = WithMeta(fixture, new MetaReplies(), services => services.AddSingleton<TimeProvider>(clock));
        using var attendant = WhatsAppAttentionJourney.Client(host);
        var inboxPath = platform ? "/api/platform/whatsapp" : Customers;
        if (platform)
        {
            var account = await AccountJourney.RegisterAsync(host, attendant, Ct);
            await PlatformOperators.GrantAsync(host.Services, account.UserId,
                [PlatformPermissions.WhatsApp.Manage, PlatformPermissions.WhatsApp.Attend], Ct);
            await AccountJourney.AuthorizeAsync(attendant, "platform", Ct);
            var numberSettings = await attendant.GetFromJsonAsync<JsonElement>($"{inboxPath}/number", Ct);
            var version = numberSettings.GetProperty("number").GetProperty("version").GetUInt32();
            using var enabled = await attendant.PutAsJsonAsync($"{inboxPath}/number", new { consultationsEnabled = true, version }, Ct);
            Assert.Equal(HttpStatusCode.OK, enabled.StatusCode);
        }
        else
        {
            await WhatsAppAttentionJourney.OrganizationAsync(factory, host, attendant, Ct);
            using var connected = await WhatsAppAttentionJourney.ConnectAsync(attendant, number, Ct);
            Assert.True(connected.IsSuccessStatusCode, await connected.Content.ReadAsStringAsync(Ct));
        }
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var customer = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, number, customer, "Hola", Ct);
        var list = await attendant.GetFromJsonAsync<JsonElement>($"{inboxPath}/conversations", Ct);
        var path = $"{inboxPath}/conversations/{ChatId(list, customer)}";

        var sender = new AudioCaptionSender(caption);
        var drain = host.Services.GetRequiredService<IOutboxDrain>();
        await drain.ProcessOnceAsync([sender], Ct); // Respuesta automática de la apertura.
        sender.Calls.Clear();

        var key = Guid.NewGuid();
        byte[] audio = [.. "#!AMR\n"u8, 0x7c];
        using var accepted = await UploadAsync(attendant, $"{path}/attachments", key, caption, audio,
            mediaType: "audio/amr", fileName: "audio.amr");
        Assert.True(accepted.StatusCode == HttpStatusCode.Accepted, await accepted.Content.ReadAsStringAsync(Ct));
        var audioId = (await WhatsAppAttentionJourney.JsonAsync(accepted, Ct)).GetProperty("messageId").GetGuid();
        clock.Advance(TimeSpan.FromSeconds(1));
        using var next = await WhatsAppAttentionJourney.PostAsync(attendant, $"{path}/messages", new { text = nextText }, Ct);
        Assert.True(next.IsSuccessStatusCode, await next.Content.ReadAsStringAsync(Ct));

        Assert.Equal(1, await drain.ProcessOnceAsync([sender], Ct));
        using var replay = await UploadAsync(attendant, $"{path}/attachments", key, caption, audio,
            mediaType: "audio/amr", fileName: "audio.amr");
        Assert.Equal(HttpStatusCode.Accepted, replay.StatusCode);
        Assert.Equal("true", Assert.Single(replay.Headers.GetValues("Idempotent-Replayed")));
        Assert.Equal(audioId, (await WhatsAppAttentionJourney.JsonAsync(replay, Ct)).GetProperty("messageId").GetGuid());

        for (var delivery = 0; delivery < 3; delivery++)
        {
            clock.Advance(TimeSpan.FromMinutes(2));
            Assert.Equal(1, await drain.ProcessOnceAsync([sender], Ct));
        }
        Assert.Equal(0, await drain.ProcessOnceAsync([sender], Ct));

        var detail = await attendant.GetFromJsonAsync<JsonElement>(path, Ct);
        var messages = detail.GetProperty("messages").GetProperty("items").EnumerateArray().ToArray();
        var storedCaption = Assert.Single(messages, message => message.GetProperty("text").GetString() == caption);
        Assert.Equal("Failed", storedCaption.GetProperty("status").GetString());
        Assert.Equal("Text", storedCaption.GetProperty("kind").GetString());
        Assert.False(string.IsNullOrWhiteSpace(storedCaption.GetProperty("failureReason").GetString()));
        var storedAudio = Assert.Single(messages, message => message.GetProperty("id").GetGuid() == audioId);
        Assert.Equal("Sent", storedAudio.GetProperty("status").GetString());
        Assert.Equal("Audio", storedAudio.GetProperty("mediaKind").GetString());
        Assert.Null(storedAudio.GetProperty("text").GetString());
        Assert.Equal([nameof(WhatsAppMediaKind.Audio), caption, caption, nextText], sender.Calls);

        using var delivered = await WhatsAppAttentionJourney.WebhookAsync(anonymous, WhatsAppAttentionJourney.Statuses(number,
            WhatsAppAttentionJourney.Status(AudioCaptionSender.AudioProviderId, "delivered")), Ct);
        Assert.Equal(HttpStatusCode.OK, delivered.StatusCode);
        await WhatsAppAttentionJourney.ProcessInboundAsync(host, Ct);

        var afterCallback = await attendant.GetFromJsonAsync<JsonElement>(path, Ct);
        var updated = afterCallback.GetProperty("messages").GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal("Delivered", Assert.Single(updated, message => message.GetProperty("id").GetGuid() == audioId)
            .GetProperty("status").GetString());
        Assert.Equal("Failed", Assert.Single(updated, message => message.GetProperty("text").GetString() == caption)
            .GetProperty("status").GetString());
    }

    [Fact]
    public async Task A_valid_file_returns_its_pending_message_and_the_key_replays_only_that_message()
    {
        // PickupCodeReader procesa pendientes de todos los canales al registrar una cuenta.
        // Cada escenario conserva sus propios mensajes pendientes hasta su despacho manual.
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        var replies = new MetaReplies();
        await using var fixture = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        await using var host = WithMeta(fixture, replies);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (person, tenant) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var number = NewNumericNumberId();
        (await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct)).Dispose();
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var customer = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, number, customer, "Hola", Ct);
        var expiredCustomer = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, number, expiredCustomer, "Hola", Ct,
            host.Services.GetRequiredService<TimeProvider>().GetUtcNow().AddHours(-25));
        var list = await owner.GetFromJsonAsync<JsonElement>($"{Customers}/conversations", Ct);
        var chat = ChatId(list, customer);
        var expired = ChatId(list, expiredCustomer);
        var path = $"{Customers}/conversations/{chat}/attachments";

        using (var unauthorized = await UploadAsync(anonymous, path, Guid.NewGuid(), "Una foto", mustNotRead: true))
            Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
        await using (var admission = host.Services.CreateAsyncScope())
        {
            var slots = admission.ServiceProvider.GetRequiredService<IExclusiveSlots>();
            await using var held = await slots.TryTakeAsync(WhatsAppChatUploadSlotAttribute.Scope, person.UserId, Ct);
            Assert.NotNull(held);
            using var busy = await UploadAsync(owner, path, Guid.NewGuid(), "Una foto", mustNotRead: true);
            Assert.Equal(HttpStatusCode.TooManyRequests, busy.StatusCode);
            Assert.Equal(TimeSpan.FromSeconds(1), busy.Headers.RetryAfter?.Delta);
        }

        using (var closed = await UploadAsync(owner, $"{Customers}/conversations/{expired}/attachments", Guid.NewGuid(), "Una foto"))
        {
            Assert.True(closed.StatusCode == HttpStatusCode.Conflict, await closed.Content.ReadAsStringAsync(Ct));
            var closedProblem = await closed.Content.ReadFromJsonAsync<JsonElement>(Ct);
            Assert.Equal(WhatsAppErrors.ConversationWindowClosedCode, closedProblem.GetProperty("code").GetString());
        }

        var key = Guid.NewGuid();
        using var first = await UploadAsync(owner, path, key, "Una foto");
        Assert.True(first.StatusCode == HttpStatusCode.Accepted, await first.Content.ReadAsStringAsync(Ct));
        var reference = await first.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var messageId = reference.GetProperty("messageId").GetGuid();

        using var replay = await UploadAsync(owner, path, key, "Una foto");
        Assert.Equal(HttpStatusCode.Accepted, replay.StatusCode);
        Assert.Equal("true", Assert.Single(replay.Headers.GetValues("Idempotent-Replayed")));
        Assert.Equal(messageId, (await replay.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("messageId").GetGuid());

        using var different = await UploadAsync(owner, path, key, "Una foto distinta");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, different.StatusCode);
        using var otherInbox = await UploadAsync(owner,
            $"/api/organization/whatsapp/internal/conversations/{chat}/attachments", Guid.NewGuid(), "Una foto");
        Assert.Equal(HttpStatusCode.NotFound, otherInbox.StatusCode);

        var detail = await owner.GetFromJsonAsync<JsonElement>($"{Customers}/conversations/{chat}", Ct);
        var message = Assert.Single(detail.GetProperty("messages").GetProperty("items").EnumerateArray(),
            item => item.GetProperty("id").GetGuid() == messageId);
        Assert.Equal("Media", message.GetProperty("kind").GetString());
        Assert.Equal("Image", message.GetProperty("mediaKind").GetString());
        Assert.Equal("Una foto", message.GetProperty("text").GetString());

        // Meta cuenta en MB decimales y el rechazo ocurre antes de intentar reconocer la imagen.
        using var oversized = await UploadAsync(owner, path, Guid.NewGuid(), "Una foto", new byte[5_000_001]);
        Assert.Equal(HttpStatusCode.BadRequest, oversized.StatusCode);
        var problem = await oversized.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(WhatsAppErrors.ChatFileTooLargeCode, problem.GetProperty("code").GetString());
        Assert.Equal(5_000_000, problem.GetProperty("limit").GetInt32());

        var malformedKey = Guid.NewGuid();
        using var malformed = await SendTruncatedAsync(owner, path, malformedKey, "file bytes A");
        using var malformedReplay = await SendTruncatedAsync(owner, path, malformedKey, "file bytes A");
        using var malformedMismatch = await SendTruncatedAsync(owner, path, malformedKey, "file bytes B");
        Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, malformedReplay.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, malformedMismatch.StatusCode);

        // El drenaje sale de Plataforma y entra al tenant solo para abrir el archivo. Los dos transportes son HTTP simulado.
        await using var worker = host.Services.CreateAsyncScope();
        var sender = worker.ServiceProvider.GetServices<IChannelSender>().OfType<WhatsAppChannelSender>().Single();
        var payload = await FindPayloadAsync(host.Services, tenant, messageId);

        replies.MediaStatus = HttpStatusCode.ServiceUnavailable;
        Assert.Equal(OutboxAttemptOutcome.Retry, (await sender.SendWithReceiptAsync(payload, Ct)).Outcome);
        Assert.Equal(["media"], replies.Calls);

        replies.Calls.Clear();
        replies.MediaStatus = HttpStatusCode.OK;
        replies.MessageStatus = HttpStatusCode.BadGateway;
        Assert.Equal(OutboxAttemptOutcome.Uncertain, (await sender.SendWithReceiptAsync(payload, Ct)).Outcome);
        Assert.Equal(["media", "messages"], replies.Calls);

        replies.Calls.Clear();
        replies.MessageStatus = HttpStatusCode.OK;
        var accepted = await sender.SendWithReceiptAsync(payload, Ct);
        Assert.Equal(OutboxAttemptOutcome.Accepted, accepted.Outcome);
        Assert.Equal("wamid.upload-fixture", accepted.ProviderMessageId);
        Assert.Equal(["media", "messages"], replies.Calls);
        Assert.Equal("Una foto", replies.Caption);
    }

    [Fact]
    public async Task A_file_without_a_specific_mime_uses_its_verified_type_and_limit()
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph()).WithFakeCloud();
        using var owner = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var number = NewNumericNumberId();
        (await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct)).Dispose();
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var customer = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, number, customer, "Hola", Ct);
        var list = await owner.GetFromJsonAsync<JsonElement>($"{Customers}/conversations", Ct);
        var chat = ChatId(list, customer);
        var path = $"{Customers}/conversations/{chat}/attachments";

        foreach (var genericMime in new[] { "application/octet-stream", null })
        {
            using var accepted = await UploadAsync(owner, path, Guid.NewGuid(), "Una foto", mediaType: genericMime);
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
            var messageId = (await accepted.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("messageId").GetGuid();
            var detail = await owner.GetFromJsonAsync<JsonElement>($"{Customers}/conversations/{chat}", Ct);
            var message = Assert.Single(detail.GetProperty("messages").GetProperty("items").EnumerateArray(),
                item => item.GetProperty("id").GetGuid() == messageId);
            Assert.Equal("Image", message.GetProperty("mediaKind").GetString());
        }

        var largePhoto = new byte[5_000_001];
        Png.CopyTo(largePhoto, 0);
        using var tooLarge = await UploadAsync(owner, path, Guid.NewGuid(), "Una foto", largePhoto, mediaType: "application/octet-stream");
        Assert.Equal(HttpStatusCode.BadRequest, tooLarge.StatusCode);
        var sizeProblem = await tooLarge.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(WhatsAppErrors.ChatFileTooLargeCode, sizeProblem.GetProperty("code").GetString());
        Assert.Equal(5_000_000, sizeProblem.GetProperty("limit").GetInt32());

        using var wrongType = await UploadAsync(owner, path, Guid.NewGuid(), "Una foto", mediaType: "application/pdf");
        Assert.Equal(HttpStatusCode.BadRequest, wrongType.StatusCode);
        var typeProblem = await wrongType.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(WhatsAppErrors.ChatFileUnsupportedCode, typeProblem.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Pending_files_and_audio_captions_wait_while_their_organization_disables_whatsapp()
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        var replies = new MetaReplies();
        await using var fixture = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        await using var host = WithMeta(fixture, replies);
        using var platform = WhatsAppAttentionJourney.Client(host);
        var operatorAccount = await AccountJourney.RegisterAsync(host, platform, Ct);
        await PlatformOperators.GrantAsync(host.Services, operatorAccount.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(platform, "platform", Ct);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenant) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct, enable: false);
        var features = $"/api/platform/tenants/{tenant:D}/features/{WhatsAppFeature.Key}";
        var version = await TurnWhatsAppAsync(platform, features, enabled: true, 0);
        var number = NewNumericNumberId();
        (await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct)).Dispose();
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var customer = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, number, customer, "Hola", Ct);
        var list = await owner.GetFromJsonAsync<JsonElement>($"{Customers}/conversations", Ct);
        using var accepted = await UploadAsync(owner, $"{Customers}/conversations/{ChatId(list, customer)}/attachments", Guid.NewGuid(), "Una foto");
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        var messageId = (await accepted.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("messageId").GetGuid();
        var payload = await FindPayloadAsync(host.Services, tenant, messageId);

        version = await TurnWhatsAppAsync(platform, features, enabled: false, version);
        await using var worker = host.Services.CreateAsyncScope();
        var sender = worker.ServiceProvider.GetServices<IChannelSender>().OfType<WhatsAppChannelSender>().Single();
        Assert.Equal(OutboxAttemptOutcome.Deferred, (await sender.SendWithReceiptAsync(payload, Ct)).Outcome);
        Assert.Empty(replies.Calls);

        var caption = JsonSerializer.Deserialize<WhatsAppOutboundMessage>(payload)! with
        {
            FileId = null,
            FileKind = null,
            FileCaption = null,
            Body = "Un epígrafe",
        };
        Assert.Equal(OutboxAttemptOutcome.Deferred, (await sender.SendWithReceiptAsync(JsonSerializer.Serialize(caption), Ct)).Outcome);
        Assert.Empty(replies.Calls);

        version = await TurnWhatsAppAsync(platform, features, enabled: true, version);
        replies.AfterMedia = async () => { version = await TurnWhatsAppAsync(platform, features, enabled: false, version); };
        Assert.Equal(OutboxAttemptOutcome.Deferred, (await sender.SendWithReceiptAsync(payload, Ct)).Outcome);
        Assert.Equal(["media"], replies.Calls);

        await TurnWhatsAppAsync(platform, features, enabled: true, version);
        replies.AfterMedia = null;
        replies.Calls.Clear();
        Assert.Equal(OutboxAttemptOutcome.Accepted, (await sender.SendWithReceiptAsync(payload, Ct)).Outcome);
        Assert.Equal(["media", "messages"], replies.Calls);
    }

    [Fact]
    public async Task Attachments_and_audio_captions_expiring_during_the_module_check_do_not_send()
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        var module = new ModuleStateWithClock(clock);
        var replies = new MetaReplies();
        await using var fixture = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        await using var host = WithMeta(fixture, replies, services =>
        {
            services.AddSingleton<TimeProvider>(clock);
            services.AddSingleton<IWhatsAppModuleState>(module);
        });
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenant) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var number = NewNumericNumberId();
        (await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct)).Dispose();
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var customer = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, number, customer, "Hola", Ct);
        var list = await owner.GetFromJsonAsync<JsonElement>($"{Customers}/conversations", Ct);
        var path = $"{Customers}/conversations/{ChatId(list, customer)}/attachments";
        using var accepted = await UploadAsync(owner, path, Guid.NewGuid(), "Una foto");
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        var messageId = (await accepted.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("messageId").GetGuid();
        var payload = await FindPayloadAsync(host.Services, tenant, messageId);
        var file = JsonSerializer.Deserialize<WhatsAppOutboundMessage>(payload)! with
        {
            DeliveryExpiresAtUtc = clock.GetUtcNow().AddSeconds(1).UtcDateTime,
        };

        await using var worker = host.Services.CreateAsyncScope();
        var sender = worker.ServiceProvider.GetServices<IChannelSender>().OfType<WhatsAppChannelSender>().Single();
        replies.AfterMedia = () =>
        {
            module.AdvanceOnNextCheck = true;
            return Task.CompletedTask;
        };
        var expiredFile = await sender.SendWithReceiptAsync(JsonSerializer.Serialize(file), Ct);
        var fileCalls = replies.Calls.ToArray();

        var caption = file with
        {
            FileId = null,
            FileKind = null,
            FileCaption = null,
            Body = "Un epígrafe",
            DeliveryExpiresAtUtc = clock.GetUtcNow().AddSeconds(1).UtcDateTime,
        };
        replies.Calls.Clear();
        replies.AllowCaption = true;
        module.AdvanceOnNextCheck = true;
        var expiredCaption = await sender.SendWithReceiptAsync(JsonSerializer.Serialize(caption), Ct);
        Assert.All(new[] { expiredFile, expiredCaption }, receipt =>
            Assert.Equal((OutboxAttemptOutcome.Rejected, WhatsAppSendFailures.WindowClosed), (receipt.Outcome, receipt.SafeCode)));
        Assert.Equal(["media"], fileCalls);
        Assert.Empty(replies.Calls);
    }

    private static async Task<uint> TurnWhatsAppAsync(HttpClient platform, string features, bool enabled, uint version)
    {
        using var response = await platform.PutAsJsonAsync(features,
            new { enabled, source = "Manual", version, reason = "Probar despachos pendientes" }, Ct);
        return await SavedVersion.ReadAsync(response, Ct);
    }

    [Fact]
    public async Task Platform_uploads_and_replays_in_the_global_scope_and_delivers_from_platform_stored_files()
    {
        const string platformPath = "/api/platform/whatsapp";
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        await PlatformWhatsAppNumberReset.DisconnectAsync(factory, Ct);
        var numberId = NewNumericNumberId();
        var settings = new Dictionary<string, string>
        {
            ["WhatsApp:PhoneNumberId"] = numberId,
            ["WhatsApp:AccessToken"] = "configured-token",
            ["WhatsApp:BusinessAccountId"] = "waba-" + numberId,
        };
        var replies = new MetaReplies();
        await using var fixture = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), settings: settings);
        await using var host = WithMeta(fixture, replies);
        try
        {
            using var attendant = WhatsAppAttentionJourney.Client(host);
            var account = await AccountJourney.RegisterAsync(host, attendant, Ct);
            await PlatformOperators.GrantAsync(host.Services, account.UserId,
                [PlatformPermissions.WhatsApp.Manage, PlatformPermissions.WhatsApp.Attend], Ct);
            await AccountJourney.AuthorizeAsync(attendant, "platform", Ct);
            var settingsResponse = await attendant.GetFromJsonAsync<JsonElement>($"{platformPath}/number", Ct);
            var version = settingsResponse.GetProperty("number").GetProperty("version").GetUInt32();
            using var enabled = await attendant.PutAsJsonAsync($"{platformPath}/number", new { consultationsEnabled = true, version }, Ct);
            Assert.Equal(HttpStatusCode.OK, enabled.StatusCode);

            using var anonymous = WhatsAppAttentionJourney.Client(host);
            var customer = WhatsAppAttentionJourney.NewPhone();
            await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, numberId, customer, "Hola", Ct);
            var list = await attendant.GetFromJsonAsync<JsonElement>($"{platformPath}/conversations", Ct);
            var path = $"{platformPath}/conversations/{ChatId(list, customer)}/attachments";
            var key = Guid.NewGuid();

            using var first = await UploadAsync(attendant, path, key, "Una foto");
            Assert.True(first.StatusCode == HttpStatusCode.Accepted, await first.Content.ReadAsStringAsync(Ct));
            var messageId = (await first.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("messageId").GetGuid();
            using var replay = await UploadAsync(attendant, path, key, "Una foto");
            Assert.Equal(HttpStatusCode.Accepted, replay.StatusCode);
            Assert.Equal(messageId, (await replay.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("messageId").GetGuid());

            var payload = await FindPayloadAsync(host.Services, null, messageId);
            await using var worker = host.Services.CreateAsyncScope();
            var sender = worker.ServiceProvider.GetServices<IChannelSender>().OfType<WhatsAppChannelSender>().Single();
            Assert.Equal(OutboxAttemptOutcome.Accepted, (await sender.SendWithReceiptAsync(payload, Ct)).Outcome);
            Assert.Equal(["media", "messages"], replies.Calls);
        }
        finally
        {
            await PlatformWhatsAppNumberReset.DisconnectAsync(factory, Ct);
        }
    }

    private static WebApplicationFactory<Program> WithMeta(WebApplicationFactory<Program> fixture, MetaReplies replies,
        Action<IServiceCollection>? configure = null) =>
        fixture.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IStartupFilter, UnreadBody>();
            services.AddHttpClient<IWhatsAppMediaClient, WhatsAppMediaClient>()
                .ConfigurePrimaryHttpMessageHandler(() => new MetaHandler(replies));
            services.AddHttpClient<WhatsAppCloudClient>().ConfigurePrimaryHttpMessageHandler(() => new MetaHandler(replies));
            configure?.Invoke(services);
        }));

    private static string NewNumericNumberId() =>
        RandomNumberGenerator.GetInt32(100_000_000, int.MaxValue).ToString(CultureInfo.InvariantCulture);

    private static byte[] CreatePng()
    {
        using var bitmap = new SKBitmap(20, 20);
        bitmap.Erase(SKColors.Coral);
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }

    private static Guid ChatId(JsonElement list, string phone) =>
        list.GetProperty("conversations").GetProperty("items").EnumerateArray()
            .Single(row => row.GetProperty("displayNumber").GetString() == phone).GetProperty("id").GetGuid();

    private static async Task<string> FindPayloadAsync(IServiceProvider services, Guid? tenant, Guid messageId)
    {
        await using var scope = services.CreateAsyncScope();
        using var entered = tenant is { } id ? scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(id) : null;
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var outboxId = tenant is null
            ? await database.Set<PlatformWhatsAppChatMessage>().Where(message => message.Id == messageId)
                .Select(message => message.OutboxMessageId).SingleAsync(Ct)
            : await database.Set<WhatsAppChatMessage>().Where(message => message.Id == messageId)
                .Select(message => message.OutboxMessageId).SingleAsync(Ct);
        var encrypted = await database.OutboxMessages.Where(message => message.Id == outboxId)
            .Select(message => message.EncryptedPayload).SingleAsync(Ct);
        return scope.ServiceProvider.GetRequiredService<IPayloadProtector>().Unprotect(encrypted);
    }

    private static async Task<HttpResponseMessage> SendTruncatedAsync(HttpClient client, string path, Guid key, string ending)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        using var body = new StringContent("--broken-form\r\nContent-Disposition: form-data; name=\"file\"; filename=\"foto.png\""
            + "\r\nContent-Type: image/png\r\n\r\n" + ending);
        body.Headers.ContentType = MediaTypeHeaderValue.Parse("multipart/form-data; boundary=broken-form");
        request.Content = body;
        request.Headers.Add("Idempotency-Key", key.ToString());
        return await client.SendAsync(request, Ct);
    }

    private sealed class ModuleStateWithClock(FakeTimeProvider clock) : IWhatsAppModuleState
    {
        public bool AdvanceOnNextCheck { get; set; }

        public Task<bool> IsEnabledAsync(Guid organizationId, CancellationToken ct)
        {
            if (AdvanceOnNextCheck)
            {
                AdvanceOnNextCheck = false;
                clock.Advance(TimeSpan.FromSeconds(2));
            }
            return Task.FromResult(true);
        }
    }

    private sealed class MetaReplies
    {
        public HttpStatusCode MediaStatus { get; set; } = HttpStatusCode.OK;
        public HttpStatusCode MessageStatus { get; set; } = HttpStatusCode.OK;
        public List<string> Calls { get; } = [];
        public string? Caption { get; set; }
        public bool AllowCaption { get; set; }
        public Func<Task>? AfterMedia { get; set; }
    }

    private sealed class AudioCaptionSender(string caption) : IChannelReceiptSender
    {
        internal const string AudioProviderId = "wamid.fixture-audio";
        public string Key => "whatsapp";
        public List<string> Calls { get; } = [];

        public Task SendAsync(string payload, CancellationToken ct) => SendWithReceiptAsync(payload, ct);

        public Task<OutboxDeliveryReceipt> SendWithReceiptAsync(string payload, CancellationToken ct)
        {
            var message = JsonSerializer.Deserialize<WhatsAppOutboundMessage>(payload)!;
            message.Validate();
            Calls.Add(message.FileKind?.ToString() ?? message.Body ?? message.TemplateName);
            if (message.Body == caption)
                return Task.FromResult(OutboxDeliveryReceipt.Rejected(WhatsAppSendFailures.RateLimited, retryable: true,
                    providerScope: message.PhoneNumberId));

            var providerId = message.FileKind == WhatsAppMediaKind.Audio ? AudioProviderId : $"wamid.fixture-{Guid.NewGuid():N}";
            return Task.FromResult(OutboxDeliveryReceipt.Accepted(providerId, message.PhoneNumberId, message.Kind.ToString()));
        }
    }

    private sealed class MetaHandler(MetaReplies replies) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var endpoint = request.RequestUri!.Segments[^1];
            replies.Calls.Add(endpoint);
            Assert.Equal("Bearer", request.Headers.Authorization!.Scheme);
            if (endpoint == "media")
            {
                Assert.IsType<MultipartFormDataContent>(request.Content);
                if (replies.AfterMedia is { } afterMedia) await afterMedia();
                return new HttpResponseMessage(replies.MediaStatus) { Content = new StringContent("{\"id\":\"456789\"}") };
            }

            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            if (replies.AllowCaption)
            {
                Assert.Equal("Un epígrafe", json.RootElement.GetProperty("text").GetProperty("body").GetString());
            }
            else
            {
                var image = json.RootElement.GetProperty("image");
                Assert.Equal("456789", image.GetProperty("id").GetString());
                replies.Caption = image.GetProperty("caption").GetString();
            }
            return new HttpResponseMessage(replies.MessageStatus)
            {
                Content = new StringContent(replies.MessageStatus == HttpStatusCode.OK
                    ? "{\"messages\":[{\"id\":\"wamid.upload-fixture\"}]}" : "{}"),
            };
        }
    }

    private sealed class UnreadBody : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, proceed) =>
            {
                if (context.Request.Headers.ContainsKey(UnreadBodyHeader)) context.Request.Body = new RefusingStream();
                await proceed(context);
            });
            next(app);
        };

        private sealed class RefusingStream : MemoryStream
        {
            public override int Read(byte[] buffer, int offset, int count) => throw UnexpectedRead();
            public override int Read(Span<byte> buffer) => throw UnexpectedRead();
            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
                throw UnexpectedRead();
            public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
                throw UnexpectedRead();

            private static InvalidOperationException UnexpectedRead() => new("The upload body was read before admission.");
        }
    }

    private static async Task<HttpResponseMessage> UploadAsync(HttpClient client, string path, Guid key, string text,
        byte[]? bytes = null, bool mustNotRead = false, string? mediaType = "image/png", string fileName = "foto.png")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        using var multipart = new MultipartFormDataContent();
        using var file = new ByteArrayContent(bytes ?? Png);
        if (mediaType is not null) file.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        multipart.Add(file, "file", fileName);
        multipart.Add(new StringContent(text), "text");
        request.Content = multipart;
        request.Headers.Add("Idempotency-Key", key.ToString());
        if (mustNotRead) request.Headers.Add(UnreadBodyHeader, "true");
        return await client.SendAsync(request, Ct);
    }
}
