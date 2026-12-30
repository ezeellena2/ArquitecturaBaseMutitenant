using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using SkiaSharp;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// E14 (B9, §3, §6.7, §14, §16, decisión 207 y ADR 0060): recepción por webhook de <c>interactive.nfm_reply</c> (<c>ProtectedFlowResponse</c>
/// hasta 96 KiB, con presupuestos de respuesta de 16 KiB sin archivos y 64 KiB con archivos), captura para clientes sin cuenta y sin <c>ExecutionActor</c> fuera de la UoW del
/// procesador y sin pasar por el bot, lectura regional de números, vencimiento por la hora firmada de Meta, revocación de permisos/módulo,
/// mensaje trabado sin frenar a los demás, reintentos 30/90/210/450/930 s hasta 15 min, perfil desconocido conservado 24 h para otra copia
/// y migración <c>WhatsAppFlowReplies</c>.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class WhatsAppFlowRepliesTests(ApiFactory factory)
{
    private const string FormsRoot = FormsTestData.Forms;
    private const string CustomersInbox = "/api/organization/whatsapp/customers";
    private const string InternalInbox = "/api/organization/whatsapp/internal";

    private static readonly JsonSerializerOptions FieldMapJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("keep", false, "before")]
    [InlineData("remove", false, "before")]
    [InlineData("transfer", false, "before")]
    [InlineData("keep", true, "before")]
    [InlineData("transfer", true, "before")]
    [InlineData("remove", true, "download")]
    [InlineData("transfer", true, "download")]
    [InlineData("remove", false, "committed")]
    [InlineData("transfer", true, "committed")]
    [InlineData("remove", false, "uncommitted")]
    [InlineData("transfer", true, "uncommitted")]
    [InlineData("remove", false, "purged")]
    [InlineData("transfer", true, "purged")]
    public async Task Internal_flow_requires_the_same_verified_owner_at_capture_and_redelivery(
        string change, bool photo, string whenChanged)
    {
        var cloud = new CapturingCloudHandler();
        var media = new OwnershipMedia();
        var interrupted = whenChanged is "committed" or "uncommitted" or "purged";
        var clock = interrupted ? new AdvancingTimeProvider(TimeProvider.System.GetUtcNow()) : null;
        var gate = interrupted ? new ControllableSinkGate
        {
            InterruptAfterCommit = whenChanged != "uncommitted",
            FailNextWithTechnicalError = whenChanged == "uncommitted",
        } : null;
        await using var host = CreateHost(factory, new FakeGraph(), new PublishingFakeFlowClient(), cloud: cloud, clock: clock, sinkGate: gate)
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IWhatsAppMediaClient>();
                services.AddSingleton<IWhatsAppMediaClient>(media);
            }));
        using var owner = WhatsAppAttentionJourney.Client(host);
        using var employee = WhatsAppAttentionJourney.Client(host);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        await FormsTestData.EnableAsync(factory, tenantId);
        clock?.SyncToAtLeast(TimeProvider.System.GetUtcNow().AddSeconds(2));
        var numberId = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, numberId, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var (formId, versionId, fields) = await CreateAndPublishRichFormAsync(owner, host.Services, tenantId, null, photo: photo);

        var userId = (await AccountJourney.RegisterAsync(host, employee, Ct)).UserId;
        var phone = WhatsAppAttentionJourney.NewPhone();
        var method = LoginMethod.CreatePhone(userId, PhoneNumber.Create(phone).Value);
        await using (var setup = factory.Services.CreateAsyncScope())
        {
            var sp = setup.ServiceProvider;
            var added = await sp.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                method.Verify(sp.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
                sp.GetRequiredService<ILoginMethodRepository>().Add(method);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(added.IsSuccess);
        }
        await AddMemberWithPermissionsAsync(factory, tenantId, userId, Permissions.Forms.RecordsCreate);
        await ReceiveTextAndDrainAsync(host, anonymous, numberId, phone, "Presente");
        var chatId = await FindChatIdAsync(owner, InternalInbox, phone);
        var (sessionId, token) = await SendFormAndExtractTokenAsync(owner, host.Services, cloud, InternalInbox, chatId, formId, versionId);
        Assert.Equal(userId, (await ReadSessionAsync(host.Services, tenantId, sessionId)).RecipientUserId);

        Guid? current = userId;
        async Task ChangeOwnerAsync()
        {
            if (whenChanged is "committed" or "uncommitted")
            {
                // Aislamos el cambio de titularidad con el mensaje original aún disponible en la cola.
                await WhatsAppPrivacyFixture.TransactionAsync(host.Services, async (services, ct) =>
                {
                    var db = services.GetRequiredService<ApplicationDbContext>();
                    db.LoginMethods.Remove(await db.LoginMethods.SingleAsync(row => row.Id == method.Id, ct));
                }, Ct);
            }
            else
            {
                using var removed = await employee.DeleteAsync($"/api/me/login-methods/{method.Id}", Ct);
                Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
            }
            current = change == "transfer"
                ? await CreateVerifiedPhoneUserAsync(factory.Services, "Nuevo titular", "es-AR", phone)
                : null;
        }

        if (change != "keep")
        {
            if (whenChanged == "download") media.BeforeContent = ChangeOwnerAsync;
            else if (!interrupted) await ChangeOwnerAsync();
        }
        var answers = new Dictionary<string, object?>
        {
            ["flow_token"] = token,
            [fields.Single(f => f.Type == StructuredQuestionType.ShortText).Key] = "Control",
            [fields.Single(f => f.Type == StructuredQuestionType.Number).Key] = "4",
        };
        if (photo)
            answers[fields.Single(f => f.Type == StructuredQuestionType.Photo).Key] =
                new[] { new { id = 11, file_name = "foto.png", mime_type = "image/png", sha256 = media.Hash } };

        var wamid = "wamid.nfm." + Guid.NewGuid().ToString("N");
        var payload = JsonSerializer.Serialize(answers);
        var at = clock?.GetUtcNow() ?? TimeProvider.System.GetUtcNow();
        if (interrupted)
        {
            await SendNfmReplyWebhookAsync(host, anonymous, numberId, phone, wamid, payload, at);
            var pending = await ReadSessionAsync(host.Services, tenantId, sessionId);
            Assert.Equal(photo ? WhatsAppFlowSessionState.Receiving : WhatsAppFlowSessionState.Pending, pending.State);
            Assert.Null(pending.RecordId);
            Assert.Equal(whenChanged != "uncommitted", gate!.CommittedRecordId.HasValue);
            gate.FailNextWithTechnicalError = false;
            await ChangeOwnerAsync();
            var queued = await ReadWhatsAppMessageAsync(host.Services, wamid);
            Assert.Equal(whenChanged != "purged", queued.IsFlowReply);
            Assert.Equal(whenChanged != "purged", queued.ContactId.HasValue);
            clock!.Advance(TimeSpan.FromSeconds(31));
            await WhatsAppAttentionJourney.ProcessInboundAsync(host, Ct);
            if (whenChanged == "purged")
            {
                await SendNfmReplyWebhookAsync(host, anonymous, numberId, phone, wamid, payload, at);
                Assert.Null((await ReadWhatsAppMessageAsync(host.Services, wamid)).ProtectedFlowResponse);
                Assert.Equal(0, gate.Replays);
                Assert.Equal(1, gate.Captures);
                Assert.Equal(photo ? 1 : 0, media.Downloads);
                return;
            }
        }
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            await SendNfmReplyWebhookAsync(host, anonymous, numberId, phone, wamid, payload, at);
            var session = await ReadSessionAsync(host.Services, tenantId, sessionId);
            await using var read = host.Services.CreateAsyncScope();
            var sp = read.ServiceProvider;
            Assert.Equal(current, await sp.GetRequiredService<IUserLookup>().FindVerifiedUserIdAsync(LoginMethodType.Phone, phone, Ct));
            if (change == "transfer") Assert.True(current.HasValue && current != userId);
            if (change == "remove") Assert.Null(current);
            using var entered = sp.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
            Assert.Equal(UserStatus.Active, await sp.GetRequiredService<IUserStatusReader>().GetStatusAsync(userId, Ct));
            Assert.Equal(MemberStatus.Active, (await sp.GetRequiredService<IMemberReader>().FindByUserIdAsync(userId, Ct))?.Status);
            Assert.True(await sp.GetRequiredService<IPermissionService>().HasPermissionAsync(userId, Permissions.Forms.RecordsCreate, Ct));

            var db = sp.GetRequiredService<ApplicationDbContext>();
            var records = await db.Set<FormRecord>().AsNoTracking().Where(r => r.DefinitionId == formId)
                .Select(r => new { r.Id, r.RespondentUserId, r.SourceKey }).ToArrayAsync(Ct);
            var ids = records.Select(r => r.Id).ToArray();
            var files = await db.Set<FormRecordFile>().CountAsync(f => ids.Contains(f.RecordId), Ct);
            var actions = await db.Set<FormActionExecution>().CountAsync(a => a.DefinitionId == formId, Ct);
            Assert.Equal(photo && (change == "keep" || whenChanged != "before") ? 1 : 0, media.Downloads);
            if (change == "keep" || whenChanged == "committed")
            {
                var record = Assert.Single(records);
                Assert.Equal(userId, record.RespondentUserId);
                Assert.Equal($"whatsapp:{sessionId:D}", record.SourceKey);
                Assert.Equal(WhatsAppFlowSessionState.Completed, session.State);
                Assert.Equal(record.Id, session.RecordId);
                Assert.Equal(photo ? 1 : 0, files);
                if (interrupted) Assert.Equal(gate!.CommittedRecordId, record.Id);
            }
            else
            {
                Assert.Empty(records);
                Assert.Null(session.RecordId);
                Assert.Equal(WhatsAppFlowSessionState.Rejected, session.State);
                Assert.Equal(0, files);
                Assert.Equal(0, actions);
            }
            if (interrupted)
            {
                Assert.Equal(1, gate!.Captures);
                Assert.Equal(1, gate.Replays);
            }
        }
    }

    private sealed class OwnershipMedia : IWhatsAppMediaClient
    {
        private readonly byte[] _content = MakePhoto();
        internal string Hash => Convert.ToHexStringLower(SHA256.HashData(_content));
        internal Func<Task>? BeforeContent { get; set; }
        internal int Downloads { get; private set; }

        private static byte[] MakePhoto()
        {
            using var bitmap = new SKBitmap(20, 20);
            bitmap.Erase(SKColors.Blue);
            using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            return png.ToArray();
        }

        public async Task<WhatsAppMediaDownloadResult<T>> DownloadAsync<T>(string mediaId, string phoneNumberId, string token,
            Func<WhatsAppMediaDownload, CancellationToken, Task<T>> consume, CancellationToken ct)
        {
            Downloads++;
            if (BeforeContent is { } change)
            {
                BeforeContent = null;
                await change();
            }
            await using var stream = new MemoryStream(_content);
            var value = await consume(new WhatsAppMediaDownload(mediaId, "image/png", stream.Length, Hash, stream), ct);
            return new(WhatsAppMediaOutcome.Success, value);
        }

        public Task<WhatsAppMediaUploadResult> UploadAsync(string phoneNumberId, string token, Stream content, string mediaType,
            string fileName, CancellationToken ct) => throw new NotSupportedException();
    }


    [Fact]
    public async Task Sent_document_card_reads_only_sealed_prefill_in_the_authorized_chat_and_retention_window()
    {
        var cloud = new CapturingCloudHandler();
        await using var host = CreateHost(factory, new FakeGraph(), new PublishingFakeFlowClient(), cloud: cloud);
        using var owner = WhatsAppAttentionJourney.Client(host);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        await FormsTestData.EnableAsync(factory, tenantId);

        var phoneId = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, phoneId, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var catalog = await FormsTestData.CreateManualAsync(factory, tenantId, "Insumos", ("I-01", "Semilla"));
        var (formId, versionId, fields) = await CreateAndPublishRichFormAsync(owner, host.Services, tenantId, catalog.Id);
        var customerPhone = WhatsAppAttentionJourney.NewPhone();
        await ReceiveTextAndDrainAsync(host, anonymous, phoneId, customerPhone, "Hola");
        var chatId = await FindChatIdAsync(owner, CustomersInbox, customerPhone);
        var (sessionId, _) = await SendFormAndExtractTokenAsync(owner, host.Services, cloud, CustomersInbox, chatId, formId, versionId);
        var question = fields.Single(field => field.Type == StructuredQuestionType.ShortText);
        var documentId = Guid.NewGuid();
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var stored = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            var session = await db.Set<WhatsAppFlowSession>().SingleAsync(item => item.Id == sessionId, token);
            session.SealSourceDocument(documentId, question.FieldId);
            var serialized = JsonSerializer.Serialize(new[]
            {
                new { fieldId = question.FieldId, value = "Detalle privado del comprobante", label = "Detalle sellado" },
            });
            session.SetProtectedPrefill(services.GetRequiredService<IPayloadProtector>().Protect(serialized, tenantId));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(stored.IsSuccess);

        await AgeInboundWindowAsync(factory.AdminConnectionString, tenantId, chatId, 25);
        var path = $"{CustomersInbox}/conversations/{chatId}";
        var visible = await ReadSentFormAsync(owner, path, sessionId);
        var summary = visible.GetProperty("documentPrefill");
        Assert.True(summary.GetProperty("originalAttached").GetBoolean());
        Assert.Equal(1, summary.GetProperty("fieldCount").GetInt32());
        Assert.Equal("Detalle sellado", Assert.Single(summary.GetProperty("fieldLabels").EnumerateArray()).GetString());
        Assert.DoesNotContain("Detalle privado del comprobante", visible.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain(documentId.ToString("D"), visible.GetRawText(), StringComparison.Ordinal);

        using var noRecords = await FormsTestData.MemberAsync(factory, tenantId, Permissions.WhatsApp.Customers);
        Assert.False((await ReadSentFormAsync(noRecords, path, sessionId)).TryGetProperty("documentPrefill", out _));
        using var noInbox = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.RecordsRead);
        using var denied = await noInbox.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var wrongInbox = await owner.GetAsync($"{InternalInbox}/conversations/{chatId}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, wrongInbox.StatusCode);
        using var foreign = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, foreign, Ct);
        using var foreignChat = await foreign.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.NotFound, foreignChat.StatusCode);

        var outsideRetention = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddDays(-4000);
        var aged = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            await db.Set<WhatsAppFlowSession>().Where(item => item.Id == sessionId)
                .ExecuteUpdateAsync(update => update.SetProperty(item => item.SentAtUtc, outsideRetention), token);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(aged.IsSuccess);
        Assert.False((await ReadSentFormAsync(owner, path, sessionId)).TryGetProperty("documentPrefill", out _));
    }

    private static async Task<JsonElement> ReadSentFormAsync(HttpClient client, string path, Guid sessionId)
    {
        using var response = await client.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var chat = await response.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        return Assert.Single(chat!.RootElement.GetProperty("messages").GetProperty("items").EnumerateArray(),
            item => item.TryGetProperty("form", out var form) && form.ValueKind == JsonValueKind.Object
                && form.TryGetProperty("sessionId", out var session) && session.ValueKind == JsonValueKind.String
                && session.GetGuid() == sessionId).GetProperty("form").Clone();
    }

    [Fact]
    public async Task Webhook_nfm_reply_captures_customer_without_account_never_invokes_bot_handles_regional_numbers_oversize_expiry_and_permissions()
    {
        var logs = new CapturedLogs();
        var graph = new FakeGraph();
        var flowClient = new PublishingFakeFlowClient();
        var cloud = new CapturingCloudHandler();
        await using var host = CreateHost(factory, graph, flowClient, logs, cloud);

        using var anonymous = WhatsAppAttentionJourney.Client(host);
        using var ownerClient = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, ownerClient, Ct);
        await FormsTestData.EnableAsync(factory, tenantId);

        var phoneId = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(ownerClient, phoneId, Ct))
        {
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        }

        // Creamos catálogo y formulario con texto, número con 2 decimales y catálogo («Both»).
        var catalog = await FormsTestData.CreateManualAsync(factory, tenantId, "Insumos", ("I-01", "Glifosato 48%"), ("I-02", "Atrazina 90%"));
        var (formId, versionId, bindingFieldMap) = await CreateAndPublishRichFormAsync(ownerClient, host.Services, tenantId, catalog.Id);

        var textFieldKey = bindingFieldMap.Single(f => f.Type == StructuredQuestionType.ShortText).Key;
        var numberFieldKey = bindingFieldMap.Single(f => f.Type == StructuredQuestionType.Number).Key;
        var choiceFieldKey = bindingFieldMap.Single(f => f.Type == StructuredQuestionType.Choice).Key;

        // 1) Cliente SIN cuenta de usuario (cultura por defecto es-AR): el texto inicial dispara el saludo del bot de fábrica,
        // pero el nfm_reply posterior (incluso con ventana vencida) NUNCA pasa por el bot.
        var anonymousCustomerPhone = WhatsAppAttentionJourney.NewPhone();
        await ReceiveTextAndDrainAsync(host, anonymous, phoneId, anonymousCustomerPhone, "Buenas tardes");
        Assert.NotEmpty(cloud.Payloads);
        var anonChatId = await FindChatIdAsync(ownerClient, CustomersInbox, anonymousCustomerPhone);

        var (anonSessionId, anonToken) = await SendFormAndExtractTokenAsync(ownerClient, host.Services, cloud, CustomersInbox, anonChatId, formId, versionId);

        // Simulamos que la ventana de 24h se cerró antes de que llegue el nfm_reply, para comprobar que TAMPOCO reinicia el chat con el bot.
        await AgeInboundWindowAsync(factory.AdminConnectionString, tenantId, anonChatId, 25);
        cloud.ClearPayloads();

        var secretAnswerText = "Respuesta confidencial lote 42";
        var wamidCustomer1 = "wamid.nfm." + Guid.NewGuid().ToString("N");
        var validSpanishReplyJson = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["flow_token"] = anonToken,
            [textFieldKey] = secretAnswerText,
            [numberFieldKey] = "1,5",
            [choiceFieldKey] = "o1",
        });

        await SendNfmReplyWebhookAsync(host, anonymous, phoneId, anonymousCustomerPhone, wamidCustomer1, validSpanishReplyJson);
        // Un reenvío duplicado de Meta con el mismo wamid se descarta sin duplicar nada.
        await SendNfmReplyWebhookAsync(host, anonymous, phoneId, anonymousCustomerPhone, wamidCustomer1, validSpanishReplyJson);
        await DrainOutboxAsync(host.Services);

        // El bot jamás respondió al nfm_reply.
        Assert.Empty(cloud.Payloads);

        var completedAnonSession = await ReadSessionAsync(host.Services, tenantId, anonSessionId);
        Assert.Equal(WhatsAppFlowSessionState.Completed, completedAnonSession.State);
        Assert.Equal("VIS-000001", completedAnonSession.RecordNumber);
        Assert.NotNull(completedAnonSession.RecordId);
        Assert.Null(completedAnonSession.ProtectedOffer);

        // ProtectedFlowResponse sigue cifrado en WhatsAppMessages hasta la retención de WhatsApp (B11), y los logs jamás exponen el token ni valores.
        await AssertProtectedResponseAndRedactedLogsAsync(host.Services, tenantId, wamidCustomer1, anonToken, secretAnswerText, logs);

        // 2) Número ambiguo en español («1.500») -> Rejected con WhatsApp.Flow.NumberAmbiguous y ErrorFieldLabel de la pregunta.
        var (ambigEsSessionId, ambigEsToken) = await SendFormAndExtractTokenAsync(ownerClient, host.Services, cloud, CustomersInbox, anonChatId, formId, versionId);
        await SendNfmReplyWebhookAsync(
            host,
            anonymous,
            phoneId,
            anonymousCustomerPhone,
            "wamid.nfm." + Guid.NewGuid().ToString("N"),
            JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["flow_token"] = ambigEsToken,
                [textFieldKey] = "Prueba ambigua",
                [numberFieldKey] = "1.500",
                [choiceFieldKey] = "o1",
            }));
        var ambigEsSession = await ReadSessionAsync(host.Services, tenantId, ambigEsSessionId);
        Assert.Equal(WhatsAppFlowSessionState.Rejected, ambigEsSession.State);
        Assert.Equal(WhatsAppErrors.FlowNumberAmbiguousCode, ambigEsSession.ErrorCode);
        Assert.Equal("Dosis (L)", ambigEsSession.ErrorFieldLabel);

        // 3) Cliente con cuenta en inglés (en-US): «1.5» y «1500» se capturan; «1,500» se rechaza como NumberAmbiguous.
        var englishPhone = WhatsAppAttentionJourney.NewPhone();
        await CreateVerifiedPhoneUserAsync(factory.Services, " Jane Doe ", "en-US", englishPhone);
        await ReceiveTextAndDrainAsync(host, anonymous, phoneId, englishPhone, "Hi there");
        var englishChatId = await FindChatIdAsync(ownerClient, CustomersInbox, englishPhone);

        var (enValidSessionId, enValidToken) = await SendFormAndExtractTokenAsync(ownerClient, host.Services, cloud, CustomersInbox, englishChatId, formId, versionId);
        await SendNfmReplyWebhookAsync(
            host,
            anonymous,
            phoneId,
            englishPhone,
            "wamid.nfm." + Guid.NewGuid().ToString("N"),
            JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["flow_token"] = enValidToken,
                [textFieldKey] = "North field",
                [numberFieldKey] = "1.5",
                [choiceFieldKey] = "o2",
            }));
        var enValidSession = await ReadSessionAsync(host.Services, tenantId, enValidSessionId);
        Assert.Equal(WhatsAppFlowSessionState.Completed, enValidSession.State);
        Assert.Equal("VIS-000002", enValidSession.RecordNumber);

        // 4) Respuesta > 16 KiB (18 KiB) y > 24 KiB (28 KiB, acotada por el lector del webhook): ambas quedan Rejected con ResponseTooLarge y visibles.
        var (over16SessionId, over16Token) = await SendFormAndExtractTokenAsync(ownerClient, host.Services, cloud, CustomersInbox, englishChatId, formId, versionId);
        var over16Json = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["flow_token"] = over16Token,
            [textFieldKey] = new string('x', 18_000),
            [numberFieldKey] = "10",
            [choiceFieldKey] = "o1",
        });
        await SendNfmReplyWebhookAsync(host, anonymous, phoneId, englishPhone, "wamid.nfm." + Guid.NewGuid().ToString("N"), over16Json);
        var over16Session = await ReadSessionAsync(host.Services, tenantId, over16SessionId);
        Assert.Equal(WhatsAppFlowSessionState.Rejected, over16Session.State);
        Assert.Equal(WhatsAppErrors.FlowResponseTooLargeCode, over16Session.ErrorCode);
        Assert.NotNull(over16Session.ResponseMessageId);

        var (over64SessionId, over64Token) = await SendFormAndExtractTokenAsync(ownerClient, host.Services, cloud, CustomersInbox, englishChatId, formId, versionId);
        var over64Wamid = "wamid.nfm." + Guid.NewGuid().ToString("N");
        var over64Json = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["flow_token"] = over64Token,
            [textFieldKey] = new string('y', 68_000),
            [numberFieldKey] = "10",
            [choiceFieldKey] = "o1",
        });
        await SendNfmReplyWebhookAsync(host, anonymous, phoneId, englishPhone, over64Wamid, over64Json);
        var over64Session = await ReadSessionAsync(host.Services, tenantId, over64SessionId);
        Assert.Equal(WhatsAppFlowSessionState.Rejected, over64Session.State);
        Assert.Equal(WhatsAppErrors.FlowResponseTooLargeCode, over64Session.ErrorCode);
        Assert.NotNull(over64Session.ResponseMessageId);

        // 5) Sesión vencida según la hora firmada por Meta (OccurredAtUtc > ExpiresAtUtc) -> Expired con WhatsApp.Flow.SessionExpired.
        var (expiredSessionId, expiredToken) = await SendFormAndExtractTokenAsync(ownerClient, host.Services, cloud, CustomersInbox, englishChatId, formId, versionId);
        var afterExpiry = new DateTimeOffset((await ReadSessionAsync(host.Services, tenantId, expiredSessionId)).ExpiresAtUtc.AddMinutes(2));
        await SendNfmReplyWebhookAsync(
            host,
            anonymous,
            phoneId,
            englishPhone,
            "wamid.nfm." + Guid.NewGuid().ToString("N"),
            JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["flow_token"] = expiredToken,
                [textFieldKey] = "Late answer",
                [numberFieldKey] = "5",
                [choiceFieldKey] = "o1",
            }),
            occurredAt: afterExpiry);
        var expiredSession = await ReadSessionAsync(host.Services, tenantId, expiredSessionId);
        Assert.Equal(WhatsAppFlowSessionState.Expired, expiredSession.State);
        Assert.Equal(WhatsAppErrors.FlowSessionExpiredCode, expiredSession.ErrorCode);

        // 6) Empleado que pierde la membresía después de recibir el formulario -> Rejected con Forms.Record.NotAllowed.
        var employeePhone = WhatsAppAttentionJourney.NewPhone();
        var employeeUserId = await CreateVerifiedPhoneUserAsync(factory.Services, "Empleado Retirado", "es-AR", employeePhone);
        await AddMemberWithPermissionsAsync(factory, tenantId, employeeUserId, Permissions.Forms.RecordsCreate);
        await ReceiveTextAndDrainAsync(host, anonymous, phoneId, employeePhone, "Presente");
        var internalChatId = await FindChatIdAsync(ownerClient, InternalInbox, employeePhone);

        var (empSessionId, empToken) = await SendFormAndExtractTokenAsync(ownerClient, host.Services, cloud, InternalInbox, internalChatId, formId, versionId);
        await DeactivateMemberAsync(factory.Services, tenantId, employeeUserId);

        await SendNfmReplyWebhookAsync(
            host,
            anonymous,
            phoneId,
            employeePhone,
            "wamid.nfm." + Guid.NewGuid().ToString("N"),
            JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["flow_token"] = empToken,
                [textFieldKey] = "Intento sin membresía",
                [numberFieldKey] = "4",
                [choiceFieldKey] = "o1",
            }));
        var empSession = await ReadSessionAsync(host.Services, tenantId, empSessionId);
        Assert.Equal(WhatsAppFlowSessionState.Rejected, empSession.State);
        Assert.Equal(FormRecordErrors.NotAllowedCode, empSession.ErrorCode);

        // 7) Con el módulo forms apagado después de mandar -> Rejected con Forms.Record.NotAllowed.
        var (moduleOffSessionId, moduleOffToken) = await SendFormAndExtractTokenAsync(ownerClient, host.Services, cloud, CustomersInbox, englishChatId, formId, versionId);
        await SetFormsModuleEnabledAsync(host, tenantId, enabled: false);
        await SendNfmReplyWebhookAsync(
            host,
            anonymous,
            phoneId,
            englishPhone,
            "wamid.nfm." + Guid.NewGuid().ToString("N"),
            JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["flow_token"] = moduleOffToken,
                [textFieldKey] = "Forms apagado",
                [numberFieldKey] = "7",
                [choiceFieldKey] = "o1",
            }));
        var moduleOffSession = await ReadSessionAsync(host.Services, tenantId, moduleOffSessionId);
        Assert.Equal(WhatsAppFlowSessionState.Rejected, moduleOffSession.State);
        Assert.Equal(FormRecordErrors.NotAllowedCode, moduleOffSession.ErrorCode);
    }

    [Fact]
    public async Task An_open_send_of_a_deactivated_form_is_saved_with_its_number_and_one_of_a_deleted_form_is_rejected_as_not_found()
    {
        var graph = new FakeGraph();
        var flowClient = new PublishingFakeFlowClient();
        var cloud = new CapturingCloudHandler();
        var crossing = new RetirementCrossing();
        await using var host = CreateHost(factory, graph, flowClient, logs: null, cloud, crossing: crossing);

        using var anonymous = WhatsAppAttentionJourney.Client(host);
        using var ownerClient = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, ownerClient, Ct);
        await FormsTestData.EnableAsync(factory, tenantId);

        var phoneId = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(ownerClient, phoneId, Ct))
        {
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        }

        var (visitId, visitVersionId, visitFields) = await CreateAndPublishRichFormAsync(ownerClient, host.Services, tenantId, catalogId: null);
        var (surveyId, surveyVersionId, surveyFields) = await CreateAndPublishRichFormAsync(ownerClient, host.Services, tenantId,
            catalogId: null, "Relevamiento", "REL");

        var customerPhone = WhatsAppAttentionJourney.NewPhone();
        await ReceiveTextAndDrainAsync(host, anonymous, phoneId, customerPhone, "Hola");
        var chatId = await FindChatIdAsync(ownerClient, CustomersInbox, customerPhone);

        // La visita se manda y después se da de baja, por su ruta.
        var (visitSessionId, visitToken) = await SendFormAndExtractTokenAsync(ownerClient, host.Services, cloud, CustomersInbox, chatId, visitId, visitVersionId);
        using (var deactivated = await ownerClient.PostAsync($"{FormsTestData.Forms}/{visitId}/deactivation", content: null, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, deactivated.StatusCode);
        }

        // El relevamiento se manda cruzado con su borrado (B5): el envío sale después de que borrar leyó los envíos abiertos del canal
        // y antes de su transacción, así que borrar no lo ve y el formulario se borra igual.
        (Guid SessionId, string FlowToken) survey = default;
        crossing.SendOnNextRead(async () => survey = await SendFormAndExtractTokenAsync(ownerClient, host.Services, cloud, CustomersInbox,
            chatId, surveyId, surveyVersionId));
        using (var read = await ownerClient.GetAsync($"{FormsTestData.Forms}/{surveyId}", Ct))
        {
            var version = (await WhatsAppAttentionJourney.JsonAsync(read, Ct)).GetProperty("version").GetUInt32();
            using var deleted = await ownerClient.DeleteAsync($"{FormsTestData.Forms}/{surveyId}?version={version}", Ct);
            Assert.True(deleted.StatusCode == HttpStatusCode.NoContent, await deleted.Content.ReadAsStringAsync(Ct));
        }

        var (surveySessionId, surveyToken) = survey;
        Assert.NotEqual(Guid.Empty, surveySessionId);
        Assert.NotNull(surveyToken);

        // Ya no se puede mandar ninguno de los dos desde el chat.
        foreach (var (formId, versionId) in new[] { (visitId, visitVersionId), (surveyId, surveyVersionId) })
        {
            using var refused = await WhatsAppAttentionJourney.PostAsync(ownerClient, $"{CustomersInbox}/conversations/{chatId}/forms",
                new { definitionId = formId, versionId, text = (string?)null }, Ct);
            Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
            Assert.Equal(WhatsAppErrors.ChatFormUnavailableCode,
                (await WhatsAppAttentionJourney.JsonAsync(refused, Ct)).GetProperty("code").GetString());
        }

        string ReplyJson(IReadOnlyList<WhatsAppFlowFieldEntry> fields, string token) => JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["flow_token"] = token,
            [fields.Single(f => f.Type == StructuredQuestionType.ShortText).Key] = "Lote 7",
            [fields.Single(f => f.Type == StructuredQuestionType.Number).Key] = "12",
        });

        // El envío abierto del dado de baja se responde hasta vencer, y la respuesta se guarda con su número.
        await SendNfmReplyWebhookAsync(host, anonymous, phoneId, customerPhone, "wamid.nfm." + Guid.NewGuid().ToString("N"),
            ReplyJson(visitFields, visitToken));
        var visitSession = await ReadSessionAsync(host.Services, tenantId, visitSessionId);
        Assert.Equal(WhatsAppFlowSessionState.Completed, visitSession.State);
        Assert.Equal("VIS-000001", visitSession.RecordNumber);

        // El del borrado queda Rejected y a la vista, porque el formulario ya no existe.
        await SendNfmReplyWebhookAsync(host, anonymous, phoneId, customerPhone, "wamid.nfm." + Guid.NewGuid().ToString("N"),
            ReplyJson(surveyFields, surveyToken));
        var surveySession = await ReadSessionAsync(host.Services, tenantId, surveySessionId);
        Assert.Equal(WhatsAppFlowSessionState.Rejected, surveySession.State);
        Assert.Equal(FormDefinitionErrors.NotFoundCode, surveySession.ErrorCode);
        Assert.Null(surveySession.RecordId);
        Assert.NotNull(surveySession.ResponseMessageId);
    }

    [Fact]
    public async Task Technical_failures_follow_30_90_210_450_930_schedule_without_blocking_other_messages_and_unknown_profile_waits_24h()
    {
        var clock = new AdvancingTimeProvider(TimeProvider.System.GetUtcNow());
        var graph = new FakeGraph();
        var flowClient = new PublishingFakeFlowClient();
        var cloud = new CapturingCloudHandler();
        var sinkGate = newControllableSinkGate();

        await using var host = CreateHost(factory, graph, flowClient, logs: null, cloud, clock, sinkGate);

        using var anonymous = TestClockCookies.Client(host, new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using var ownerClient = TestClockCookies.Client(host, new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, ownerClient, Ct);
        await FormsTestData.EnableAsync(factory, tenantId);
        clock.SyncToAtLeast(TimeProvider.System.GetUtcNow().AddSeconds(2));

        var phoneId = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(ownerClient, phoneId, Ct))
        {
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        }

        var (formId, versionId, bindingFieldMap) = await CreateAndPublishRichFormAsync(ownerClient, host.Services, tenantId, catalogId: null);
        var textKey = bindingFieldMap.Single(f => f.Type == StructuredQuestionType.ShortText).Key;
        var numKey = bindingFieldMap.Single(f => f.Type == StructuredQuestionType.Number).Key;

        var customerPhone = WhatsAppAttentionJourney.NewPhone();
        await ReceiveTextAndDrainAsync(host, anonymous, phoneId, customerPhone, "Hola", clock.GetUtcNow());
        var chatId = await FindChatIdAsync(ownerClient, CustomersInbox, customerPhone);

        // --- Parte A: Falla técnica con intervalos 30, 90, 210, 450 y 930 s y sin bloquear otros mensajes del mismo contacto ---
        var (techSessionId, techToken) = await SendFormAndExtractTokenAsync(ownerClient, host.Services, cloud, CustomersInbox, chatId, formId, versionId);
        var techWamid = "wamid.tech." + Guid.NewGuid().ToString("N");
        sinkGate.FailNextWithTechnicalError = true;

        var replyBody = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["flow_token"] = techToken,
            [textKey] = "Reintento técnico",
            [numKey] = "12",
        });
        await PostNfmReplyOnlyAsync(anonymous, phoneId, customerPhone, techWamid, replyBody, clock.GetUtcNow());

        // Intento 1 falla -> NextAttemptAtUtc = +30s y sesión sigue Pending (Saving).
        await WhatsAppAttentionJourney.ProcessInboundAsync(host, Ct);
        var msgAfter1 = await ReadWhatsAppMessageAsync(host.Services, techWamid);
        Assert.Equal(1, msgAfter1.Attempts);
        Assert.Equal(clock.GetUtcNow().UtcDateTime.AddSeconds(30), msgAfter1.NextAttemptAtUtc!.Value, TimeSpan.FromSeconds(2));
        Assert.Equal(WhatsAppFlowSessionState.Pending, (await ReadSessionAsync(host.Services, tenantId, techSessionId)).State);

        // Mientras esa respuesta espera su reintento (+30s), un texto común del MISMO contacto NO se frena y se procesa al instante.
        clock.Advance(TimeSpan.FromSeconds(5));
        await ReceiveTextAndDrainAsync(host, anonymous, phoneId, customerPhone, "Mensaje urgente sin bloquear", clock.GetUtcNow());
        Assert.True(await HasChatTextMessageAsync(host.Services, tenantId, chatId, "Mensaje urgente sin bloquear"));

        // Recorremos los reintentos 2 (+90s), 3 (+210s), 4 (+450s) y 5 (+930s): sigue Pending hasta cumplir 5 reintentos y >= 15 min.
        int[] expectedDelays = [90, 210, 450, 930];
        int[] waitsToTrigger = [25, 90, 210, 450];
        for (var idx = 0; idx < expectedDelays.Length; idx++)
        {
            clock.Advance(TimeSpan.FromSeconds(waitsToTrigger[idx]));
            await WhatsAppAttentionJourney.ProcessInboundAsync(host, Ct);
            var msg = await ReadWhatsAppMessageAsync(host.Services, techWamid);
            Assert.Equal(idx + 2, msg.Attempts);
            Assert.Equal(clock.GetUtcNow().UtcDateTime.AddSeconds(expectedDelays[idx]), msg.NextAttemptAtUtc!.Value, TimeSpan.FromSeconds(2));
            Assert.Equal(WhatsAppFlowSessionState.Pending, (await ReadSessionAsync(host.Services, tenantId, techSessionId)).State);
        }

        // Sexto intento a los +930s (28m30s acumulados >= 15m y 5 reintentos cumplidos): termina Rejected y saca de la cola.
        clock.Advance(TimeSpan.FromSeconds(930));
        await WhatsAppAttentionJourney.ProcessInboundAsync(host, Ct);
        var exhaustedMsg = await ReadWhatsAppMessageAsync(host.Services, techWamid);
        Assert.Null(exhaustedMsg.NextAttemptAtUtc);
        var rejectedTechSession = await ReadSessionAsync(host.Services, tenantId, techSessionId);
        Assert.Equal(WhatsAppFlowSessionState.Rejected, rejectedTechSession.State);

        sinkGate.FailNextWithTechnicalError = false;

        // --- Parte B: Perfil desconocido (ADR 0060, §6.7) NO queda Rejected antes de cumplir 24 horas ---
        // Tras avanzar 28,5 min el reloj del host, renovamos el token de acceso (15 min) y extendemos el vencimiento de sesión a 72h.
        await AccountJourney.AuthorizeAsync(ownerClient, "business", Ct, tenantId);
        using (var getSettings = await ownerClient.GetAsync("/api/organization/whatsapp/settings", Ct))
        {
            var settingsJson = await WhatsAppAttentionJourney.JsonAsync(getSettings, Ct);
            using var putSettings = await ownerClient.PutAsJsonAsync("/api/organization/whatsapp/settings", new
            {
                chatRetentionDays = settingsJson.GetProperty("chatRetentionDays").GetInt32(),
                flowSessionHours = 72,
                version = settingsJson.GetProperty("version").GetUInt32(),
            }, Ct);
            Assert.Equal(HttpStatusCode.OK, putSettings.StatusCode);
        }

        var (unknownSessionId, unknownToken) = await SendFormAndExtractTokenAsync(ownerClient, host.Services, cloud, CustomersInbox, chatId, formId, versionId);
        var sessionRow = await ReadSessionAsync(host.Services, tenantId, unknownSessionId);
        await SetBindingProfileAsync(factory.AdminConnectionString, tenantId, sessionRow.BindingId, "flow-static-9.9-future");

        var unknownWamid = "wamid.unknown." + Guid.NewGuid().ToString("N");
        var arrivalTime = clock.GetUtcNow();
        await PostNfmReplyOnlyAsync(
            anonymous,
            phoneId,
            customerPhone,
            unknownWamid,
            JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["flow_token"] = unknownToken,
                [textKey] = "Desde copia futura",
                [numKey] = "20",
            }),
            arrivalTime);

        // Cinco intentos antes de las 24 horas (incluso a las 23 horas): NUNCA pasa a Rejected.
        int[] preDayStepsSeconds = [0, 35, 95, 215, 455, 80_000];
        foreach (var step in preDayStepsSeconds)
        {
            if (step > 0) clock.Advance(TimeSpan.FromSeconds(step));
            await WhatsAppAttentionJourney.ProcessInboundAsync(host, Ct);
            var stillPending = await ReadSessionAsync(host.Services, tenantId, unknownSessionId);
            Assert.Equal(WhatsAppFlowSessionState.Pending, stillPending.State);
            Assert.NotNull((await ReadWhatsAppMessageAsync(host.Services, unknownWamid)).NextAttemptAtUtc);
        }

        // Pasadas las 24 horas desde que llegó y con >= 5 fallas: ahora sí queda Rejected con FlowUnsupportedConfiguration.
        clock.Advance(TimeSpan.FromHours(2));
        await WhatsAppAttentionJourney.ProcessInboundAsync(host, Ct);
        var rejectedUnknown = await ReadSessionAsync(host.Services, tenantId, unknownSessionId);
        Assert.Equal(WhatsAppFlowSessionState.Rejected, rejectedUnknown.State);
        Assert.Equal(WhatsAppErrors.FlowUnsupportedConfigurationCode, rejectedUnknown.ErrorCode);
    }

    [Fact]
    public async Task A_reply_or_an_offer_the_key_ring_cannot_open_is_settled_once_and_leaves_a_trace_in_the_chat()
    {
        var graph = new FakeGraph();
        var flowClient = new PublishingFakeFlowClient();
        var cloud = new CapturingCloudHandler();
        await using var host = CreateHost(factory, graph, flowClient, logs: null, cloud);

        using var anonymous = WhatsAppAttentionJourney.Client(host);
        using var ownerClient = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, ownerClient, Ct);
        await FormsTestData.EnableAsync(factory, tenantId);

        var phoneId = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(ownerClient, phoneId, Ct))
        {
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        }

        var catalog = await FormsTestData.CreateManualAsync(factory, tenantId, "Insumos", ("I-01", "Glifosato 48%"), ("I-02", "Atrazina 90%"));
        var (formId, versionId, fieldMap) = await CreateAndPublishRichFormAsync(ownerClient, host.Services, tenantId, catalog.Id);
        var textKey = fieldMap.Single(f => f.Type == StructuredQuestionType.ShortText).Key;
        var numberKey = fieldMap.Single(f => f.Type == StructuredQuestionType.Number).Key;
        var choiceKey = fieldMap.Single(f => f.Type == StructuredQuestionType.Choice).Key;

        var customerPhone = WhatsAppAttentionJourney.NewPhone();
        await ReceiveTextAndDrainAsync(host, anonymous, phoneId, customerPhone, "Hola");
        var chatId = await FindChatIdAsync(ownerClient, CustomersInbox, customerPhone);

        string ReplyJson(string token) => JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["flow_token"] = token,
            [textKey] = "Lote 7",
            [numberKey] = "12",
            [choiceKey] = "o1",
        });

        // 1) La oferta que se mandó quedó cifrada con una clave que el anillo ya no abre: se rechaza al primer intento por no coincidir,
        // sin reintentos técnicos, y la respuesta queda en el chat.
        var (offerSessionId, offerToken) = await SendFormAndExtractTokenAsync(ownerClient, host.Services, cloud, CustomersInbox, chatId, formId, versionId);
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var foreignOffer = scope.ServiceProvider.GetRequiredService<IPayloadProtector>().Protect("[]", Guid.NewGuid());
            using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppFlowSession>()
                .Where(s => s.Id == offerSessionId && s.ProtectedOffer != null)
                .ExecuteUpdateAsync(update => update.SetProperty(s => s.ProtectedOffer, foreignOffer), Ct));
        }

        var offerWamid = "wamid.sealed-offer." + Guid.NewGuid().ToString("N");
        await SendNfmReplyWebhookAsync(host, anonymous, phoneId, customerPhone, offerWamid, ReplyJson(offerToken));

        var offerMessage = await ReadWhatsAppMessageAsync(host.Services, offerWamid);
        Assert.Equal(WhatsAppMessageStatus.Processed, offerMessage.Status);
        Assert.Equal(1, offerMessage.Attempts);
        Assert.Null(offerMessage.NextAttemptAtUtc);
        var rejectedSession = await ReadSessionAsync(host.Services, tenantId, offerSessionId);
        Assert.Equal(WhatsAppFlowSessionState.Rejected, rejectedSession.State);
        Assert.Equal(FormRecordErrors.InvalidResponseCode, rejectedSession.ErrorCode);
        Assert.Null(rejectedSession.RecordId);
        Assert.Equal(await ReadChatMessageIdByWamidAsync(host.Services, tenantId, offerWamid), rejectedSession.ResponseMessageId);

        // 2) La respuesta guardada quedó cifrada con otro alcance: entra al chat como no reconocida, una sola vez, y la sesión sigue
        // esperando la respuesta buena en lugar de perderse a la media hora.
        var (replySessionId, replyToken) = await SendFormAndExtractTokenAsync(ownerClient, host.Services, cloud, CustomersInbox, chatId, formId, versionId);
        var replyWamid = "wamid.sealed-reply." + Guid.NewGuid().ToString("N");
        await PostNfmReplyOnlyAsync(anonymous, phoneId, customerPhone, replyWamid, ReplyJson(replyToken), TimeProvider.System.GetUtcNow());
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var foreignReply = scope.ServiceProvider.GetRequiredService<IPayloadProtector>().Protect(ReplyJson(replyToken), Guid.NewGuid());
            Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppMessage>()
                .Where(m => m.Wamid == replyWamid && m.EventType == WhatsAppMessage.InboundEventType && m.ProtectedFlowResponse != null)
                .ExecuteUpdateAsync(update => update.SetProperty(m => m.ProtectedFlowResponse, foreignReply), Ct));
        }

        await WhatsAppAttentionJourney.ProcessInboundAsync(host, Ct);

        var replyMessage = await ReadWhatsAppMessageAsync(host.Services, replyWamid);
        Assert.Equal(WhatsAppMessageStatus.Processed, replyMessage.Status);
        Assert.Equal(1, replyMessage.Attempts);
        Assert.Null(replyMessage.NextAttemptAtUtc);
        Assert.NotNull(await ReadChatMessageIdByWamidAsync(host.Services, tenantId, replyWamid));
        var waitingSession = await ReadSessionAsync(host.Services, tenantId, replySessionId);
        Assert.Equal(WhatsAppFlowSessionState.Pending, waitingSession.State);
        Assert.Null(waitingSession.ResponseMessageId);
    }

    [Fact]
    public async Task A_profile_name_the_key_ring_cannot_open_is_read_as_absent_and_the_reply_still_enters_the_chat_once()
    {
        var graph = new FakeGraph();
        var flowClient = new PublishingFakeFlowClient();
        var cloud = new CapturingCloudHandler();
        await using var host = CreateHost(factory, graph, flowClient, logs: null, cloud);

        using var anonymous = WhatsAppAttentionJourney.Client(host);
        using var ownerClient = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, ownerClient, Ct);
        await FormsTestData.EnableAsync(factory, tenantId);

        var phoneId = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(ownerClient, phoneId, Ct))
        {
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        }

        var catalog = await FormsTestData.CreateManualAsync(factory, tenantId, "Insumos", ("I-01", "Glifosato 48%"), ("I-02", "Atrazina 90%"));
        var (formId, versionId, fieldMap) = await CreateAndPublishRichFormAsync(ownerClient, host.Services, tenantId, catalog.Id);

        var customerPhone = WhatsAppAttentionJourney.NewPhone();
        await ReceiveTextAndDrainAsync(host, anonymous, phoneId, customerPhone, "Hola");
        var chatId = await FindChatIdAsync(ownerClient, CustomersInbox, customerPhone);
        var (sessionId, token) = await SendFormAndExtractTokenAsync(ownerClient, host.Services, cloud, CustomersInbox, chatId, formId, versionId);
        var reply = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["flow_token"] = token,
            [fieldMap.Single(f => f.Type == StructuredQuestionType.ShortText).Key] = "Lote 9",
            [fieldMap.Single(f => f.Type == StructuredQuestionType.Number).Key] = "3",
            [fieldMap.Single(f => f.Type == StructuredQuestionType.Choice).Key] = "o1",
        });

        // 1) Una clave que el anillo ya no tiene deja ilegibles la respuesta y el nombre del perfil, que llegaron juntos: la respuesta
        // entra al chat como no reconocida, una sola vez, sin reintentarse, y la sesión sigue esperando.
        var unreadableWamid = "wamid.sealed-profile." + Guid.NewGuid().ToString("N");
        await PostNfmReplyOnlyAsync(anonymous, phoneId, customerPhone, unreadableWamid, reply, TimeProvider.System.GetUtcNow());
        await SealWithForeignKeyAsync(host.Services, unreadableWamid, reply);
        await WhatsAppAttentionJourney.ProcessInboundAsync(host, Ct);

        var unreadable = await ReadWhatsAppMessageAsync(host.Services, unreadableWamid);
        Assert.Equal(WhatsAppMessageStatus.Processed, unreadable.Status);
        Assert.Equal(1, unreadable.Attempts);
        Assert.Null(unreadable.NextAttemptAtUtc);
        Assert.Null(unreadable.EncryptedProfileName);
        Assert.NotNull(await ReadChatMessageIdByWamidAsync(host.Services, tenantId, unreadableWamid));
        var waiting = await ReadSessionAsync(host.Services, tenantId, sessionId);
        Assert.Equal(WhatsAppFlowSessionState.Pending, waiting.State);
        Assert.Null(waiting.ResponseMessageId);

        // 2) La respuesta se lee pero el nombre del perfil no: el contacto sigue sin ese nombre y la respuesta se captura igual.
        var readableWamid = "wamid.sealed-profile." + Guid.NewGuid().ToString("N");
        await PostNfmReplyOnlyAsync(anonymous, phoneId, customerPhone, readableWamid, reply, TimeProvider.System.GetUtcNow());
        await SealWithForeignKeyAsync(host.Services, readableWamid, replyJson: null);
        await WhatsAppAttentionJourney.ProcessInboundAsync(host, Ct);

        var readable = await ReadWhatsAppMessageAsync(host.Services, readableWamid);
        Assert.Equal(WhatsAppMessageStatus.Processed, readable.Status);
        Assert.Equal(1, readable.Attempts);
        Assert.Null(readable.EncryptedProfileName);
        var completed = await ReadSessionAsync(host.Services, tenantId, sessionId);
        Assert.Equal(WhatsAppFlowSessionState.Completed, completed.State);
        Assert.NotNull(completed.RecordId);
        Assert.Equal(await ReadChatMessageIdByWamidAsync(host.Services, tenantId, readableWamid), completed.ResponseMessageId);
    }

    [Fact]
    public async Task Migration_down_refuses_when_protected_flow_response_exists_and_roundtrips_cleanly_when_cleared()
    {
        await using var isolated = ApiFactory.ForMigrationBeforeBankEntities();
        await isolated.InitializeAsync();

        var graph = new FakeGraph();
        var flowClient = new PublishingFakeFlowClient();
        var cloud = new CapturingCloudHandler();
        var wamid = "wamid.mig." + Guid.NewGuid().ToString("N");
        // Capturamos la señal de entrada sin activar rutas modernas en la base que va a retroceder.
        var signals = new WhatsAppOrganizationInboundTests.WaitingNoticeQueue();
        await using (var original = CreateHost(isolated, graph, flowClient, logs: null, cloud))
        await using (var host = original.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<IMessageQueue>(signals)))))
        {
            using var anonymous = WhatsAppAttentionJourney.Client(host);
            using var ownerClient = WhatsAppAttentionJourney.Client(host);
            var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(host, host, ownerClient, Ct);
            await FormsTestData.EnableAsync(host, tenantId);

            var phoneId = WhatsAppAttentionJourney.NewNumberId();
            using var connected = await WhatsAppAttentionJourney.ConnectAsync(ownerClient, phoneId, Ct);
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);

            var customerPhone = WhatsAppAttentionJourney.NewPhone();
            await PostNfmReplyOnlyAsync(anonymous, phoneId, customerPhone, wamid, "{\"flow_token\":\"unknown\"}", TimeProvider.System.GetUtcNow());
            Assert.Single(signals.Inbound);
        }

        var dbOptionsBuilder = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        dbOptionsBuilder.UseOpenIddict<Guid>();
        await using var adminDb = new ApplicationDbContext(dbOptionsBuilder.Options, new NoTenant());
        var migrations = adminDb.Database.GetMigrations().ToArray();
        var current = Assert.Single(migrations, m => m.EndsWith("_WhatsAppFlowReplies", StringComparison.Ordinal));
        var previous = migrations[Array.IndexOf(migrations, current) - 1];
        var migrator = adminDb.GetService<IMigrator>();

        var blocked = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(previous, Ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, blocked.SqlState);
        Assert.Equal("WhatsApp Flow reply payloads cannot be represented by the previous schema.", blocked.MessageText);
        Assert.Contains(current, await adminDb.Database.GetAppliedMigrationsAsync(Ct));

        // Al vaciar ProtectedFlowResponse, Down y Up completan sin diferencias contra el snapshot.
        await using (var conn = new NpgsqlConnection(isolated.AdminConnectionString))
        {
            await conn.OpenAsync(Ct);
            await using var clear = new NpgsqlCommand(
                """
                UPDATE identity."WhatsAppMessages" SET "ProtectedFlowResponse" = NULL
                WHERE "Wamid" = @wamid AND "ProtectedFlowResponse" IS NOT NULL
                """,
                conn);
            clear.Parameters.AddWithValue("wamid", wamid);
            Assert.Equal(1, await clear.ExecuteNonQueryAsync(Ct));
        }

        await migrator.MigrateAsync(previous, Ct);
        Assert.DoesNotContain(current, await adminDb.Database.GetAppliedMigrationsAsync(Ct));

        await migrator.MigrateAsync(current, Ct);
        Assert.Contains(current, await adminDb.Database.GetAppliedMigrationsAsync(Ct));
        Assert.False(adminDb.Database.HasPendingModelChanges());
    }

    private static ControllableSinkGate newControllableSinkGate() => new();

    private static WebApplicationFactory<Program> CreateHost(
        ApiFactory targetFactory,
        FakeGraph graph,
        PublishingFakeFlowClient flowClient,
        CapturedLogs? logs = null,
        CapturingCloudHandler? cloud = null,
        AdvancingTimeProvider? clock = null,
        ControllableSinkGate? sinkGate = null,
        RetirementCrossing? crossing = null) =>
        WhatsAppAttentionJourney.Host(targetFactory, graph, logs, new Dictionary<string, string>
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
                    if (cloud is not null)
                    {
                        services.AddHttpClient<WhatsAppCloudClient>()
                            .ConfigurePrimaryHttpMessageHandler(() => cloud);
                    }

                    if (clock is not null)
                    {
                        services.RemoveAll<TimeProvider>();
                        services.AddSingleton<TimeProvider>(clock);
                    }

                    if (sinkGate is not null)
                    {
                        var existing = services.LastOrDefault(d => d.ServiceType == typeof(IStructuredRecordSink));
                        services.RemoveAll<IStructuredRecordSink>();
                        services.AddScoped<IStructuredRecordSink>(sp =>
                        {
                            var inner = existing?.ImplementationType is { } implType
                                ? (IStructuredRecordSink)ActivatorUtilities.CreateInstance(sp, implType)
                                : throw new InvalidOperationException("Missing IStructuredRecordSink registration.");
                            return new DelegatingSink(inner, sinkGate);
                        });
                    }

                    if (crossing is not null)
                    {
                        var channel = services.Last(d => d.ServiceType == typeof(IStructuredFormChannel));
                        services.RemoveAll<IStructuredFormChannel>();
                        services.AddScoped<IStructuredFormChannel>(sp => new CrossingFormChannel(channel.ImplementationType is { } implType
                            ? (IStructuredFormChannel)ActivatorUtilities.CreateInstance(sp, implType)
                            : throw new InvalidOperationException("Missing IStructuredFormChannel registration."), crossing));
                    }
                });
            });

    /// <summary>Un envío que entra entre la lectura de los envíos abiertos de borrar y su transacción (E17, B5).</summary>
    private sealed class RetirementCrossing
    {
        private Func<Task>? _send;

        public void SendOnNextRead(Func<Task> send) => _send = send;

        public Func<Task>? Take() => Interlocked.Exchange(ref _send, null);
    }

    /// <summary>
    /// El canal de verdad, con el envío cruzado después de leer los envíos abiertos: lo que devuelve es lo que leyó antes del envío.
    /// El envío corre sin el contexto del pedido de borrar, como otro pedido.
    /// </summary>
    private sealed class CrossingFormChannel(IStructuredFormChannel inner, RetirementCrossing crossing) : IStructuredFormChannel
    {
        public bool IsAvailable => inner.IsAvailable;

        public Task<bool> HasConnectedNumberAsync(CancellationToken ct) => inner.HasConnectedNumberAsync(ct);

        public Task<bool> HasAccountWithoutFlowAsync(Guid versionId, CancellationToken ct) => inner.HasAccountWithoutFlowAsync(versionId, ct);

        public StructuredFormCheck Check(StructuredFormVersion version) => inner.Check(version);

        public Task<StructuredPublicationResult> PublishAsync(StructuredPublicationRequest request, CancellationToken ct) =>
            inner.PublishAsync(request, ct);

        public Task<StructuredPublicationResult> GetPublicationAsync(Guid publicationId, CancellationToken ct) =>
            inner.GetPublicationAsync(publicationId, ct);

        public Task StageDiscardAsync(Guid publicationId, CancellationToken ct) => inner.StageDiscardAsync(publicationId, ct);

        public Task<Result> ResolvePublicationAsync(Guid publicationId, bool published, CancellationToken ct) =>
            inner.ResolvePublicationAsync(publicationId, published, ct);

        public Task ScheduleRetirementCheckAsync(Guid definitionId, CancellationToken ct) =>
            inner.ScheduleRetirementCheckAsync(definitionId, ct);

        public Task<Result<StructuredPreview>> GetPreviewAsync(StructuredPreviewRequest request, CancellationToken ct) =>
            inner.GetPreviewAsync(request, ct);

        public async Task<IReadOnlyList<StructuredRetirementState>> GetRetirementAsync(IReadOnlyCollection<Guid> versionIds,
            CancellationToken ct)
        {
            var read = await inner.GetRetirementAsync(versionIds, ct);
            if (crossing.Take() is { } send)
            {
                Task sent;
                using (ExecutionContext.SuppressFlow())
                {
                    sent = Task.Run(send, ct);
                }

                await sent;
            }

            return read;
        }
    }

    internal static async Task<(Guid FormId, Guid VersionId, IReadOnlyList<WhatsAppFlowFieldEntry> FieldMap)> CreateAndPublishRichFormAsync(
        HttpClient client,
        IServiceProvider hostServices,
        Guid tenantId,
        Guid? catalogId,
        string name = "Visita técnica",
        string prefix = "VIS", bool photo = false)
    {
        var questions = new List<object>
        {
            new { type = "ShortText", label = "Observación", required = true, maxLength = 80 },
            new { type = "Number", label = "Dosis (L)", required = true, decimals = 2 },
        };
        if (photo)
            questions.Add(new { type = "Photo", label = "Entrada", required = true, photoSource = "CameraOrGallery", minFiles = 1, maxFiles = 1 });
        if (catalogId is { } catId)
        {
            questions.Add(new { type = "Choice", label = "Insumo", required = true, catalogId = catId });
        }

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
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            formId = (await WhatsAppAttentionJourney.JsonAsync(created, Ct)).GetProperty("id").GetGuid();
        }

        using var checkRes = await client.PostAsync($"{FormsRoot}/{formId}/publication-checks", content: null, Ct);
        Assert.Equal(HttpStatusCode.OK, checkRes.StatusCode);
        var checkJson = await WhatsAppAttentionJourney.JsonAsync(checkRes, Ct);
        var contentHash = checkJson.GetProperty("contentHash").GetString()!;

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
        var fieldMap = JsonSerializer.Deserialize<WhatsAppFlowFieldMap>(binding.FieldMap, FieldMapJsonOptions)!;

        return (formId, versionId, fieldMap.Fields);
    }

    private static async Task<(Guid SessionId, string FlowToken)> SendFormAndExtractTokenAsync(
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
        return (sessionId, token);
    }

    internal static async Task SendNfmReplyWebhookAsync(
        WebApplicationFactory<Program> host,
        HttpClient anonymous,
        string phoneNumberId,
        string fromPhone,
        string wamid,
        string responseJson,
        DateTimeOffset? occurredAt = null)
    {
        await PostNfmReplyOnlyAsync(anonymous, phoneNumberId, fromPhone, wamid, responseJson, occurredAt ?? TimeProvider.System.GetUtcNow());
        await WhatsAppAttentionJourney.ProcessInboundAsync(host, Ct);
    }

    private static async Task PostNfmReplyOnlyAsync(
        HttpClient anonymous,
        string phoneNumberId,
        string fromPhone,
        string wamid,
        string responseJson,
        DateTimeOffset occurredAt)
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
                                        timestamp = occurredAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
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

    private static async Task<WhatsAppFlowSession> ReadSessionAsync(IServiceProvider root, Guid tenantId, Guid sessionId)
    {
        await using var scope = root.CreateAsyncScope();
        using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .Set<WhatsAppFlowSession>().AsNoTracking().SingleAsync(s => s.Id == sessionId, Ct);
    }

    /// <summary>
    /// Recifra con otro propósito el nombre del perfil guardado y, si se pasa, también la respuesta: así quedan las filas que el anillo
    /// ya no abre, como las de una clave perdida.
    /// </summary>
    private static async Task SealWithForeignKeyAsync(IServiceProvider root, string wamid, string? replyJson)
    {
        await using var scope = root.CreateAsyncScope();
        var protector = scope.ServiceProvider.GetRequiredService<IPayloadProtector>();
        var foreignProfile = protector.Protect("Cliente Flow", Guid.NewGuid());
        var foreignReply = replyJson is null ? null : protector.Protect(replyJson, Guid.NewGuid());
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppMessage>()
            .Where(m => m.Wamid == wamid && m.EventType == WhatsAppMessage.InboundEventType && m.EncryptedProfileName != null)
            .ExecuteUpdateAsync(update => update
                .SetProperty(m => m.EncryptedProfileName, foreignProfile)
                .SetProperty(m => m.ProtectedFlowResponse, m => foreignReply ?? m.ProtectedFlowResponse), Ct));
    }

    private static async Task<WhatsAppMessage> ReadWhatsAppMessageAsync(IServiceProvider root, string wamid)
    {
        await using var scope = root.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .Set<WhatsAppMessage>().AsNoTracking()
            .SingleAsync(m => m.Wamid == wamid && m.EventType == WhatsAppMessage.InboundEventType, Ct);
    }

    private static async Task<Guid?> ReadChatMessageIdByWamidAsync(IServiceProvider root, Guid tenantId, string wamid)
    {
        await using var scope = root.CreateAsyncScope();
        using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .Set<WhatsAppChatMessage>().AsNoTracking()
            .Where(m => m.Wamid == wamid)
            .Select(m => (Guid?)m.Id)
            .SingleOrDefaultAsync(Ct);
    }

    private static async Task<bool> HasChatTextMessageAsync(IServiceProvider root, Guid tenantId, Guid chatId, string text)
    {
        await using var scope = root.CreateAsyncScope();
        using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var messages = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .Set<WhatsAppChatMessage>().AsNoTracking()
            .Where(m => m.ChatId == chatId)
            .ToListAsync(Ct);
        return messages.Any(m => m.Text == text);
    }

    private static async Task AssertProtectedResponseAndRedactedLogsAsync(
        IServiceProvider root,
        Guid tenantId,
        string wamid,
        string rawFlowToken,
        string secretAnswer,
        CapturedLogs logs)
    {
        await using var scope = root.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var protector = scope.ServiceProvider.GetRequiredService<IPayloadProtector>();
        var msg = await db.Set<WhatsAppMessage>().AsNoTracking()
            .SingleAsync(m => m.Wamid == wamid && m.EventType == WhatsAppMessage.InboundEventType, Ct);

        Assert.NotNull(msg.ProcessedAtUtc);
        Assert.NotNull(msg.ProtectedFlowResponse);
        Assert.DoesNotContain(rawFlowToken, msg.ProtectedFlowResponse!, StringComparison.Ordinal);
        Assert.DoesNotContain(secretAnswer, msg.ProtectedFlowResponse!, StringComparison.Ordinal);

        var decrypted = protector.Unprotect(msg.ProtectedFlowResponse!, tenantId);
        Assert.Contains(secretAnswer, decrypted, StringComparison.Ordinal);
        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect(msg.ProtectedFlowResponse!, Guid.NewGuid()));

        foreach (var entry in logs.Entries)
        {
            Assert.DoesNotContain(rawFlowToken, entry, StringComparison.Ordinal);
            Assert.DoesNotContain(secretAnswer, entry, StringComparison.Ordinal);
        }
    }

    private static async Task AgeInboundWindowAsync(string adminConnectionString, Guid tenantId, Guid chatId, int hours)
    {
        await using var connection = new NpgsqlConnection(adminConnectionString);
        await connection.OpenAsync(Ct);
        await using var tx = await connection.BeginTransactionAsync(Ct);
        await using (var scope = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, true)", connection, tx))
        {
            scope.Parameters.AddWithValue("tenant", tenantId.ToString("D"));
            await scope.ExecuteScalarAsync(Ct);
        }

        await using (var cmd = new NpgsqlCommand(
            """UPDATE tenant."WhatsAppChats" SET "LastInboundAtUtc" = "LastInboundAtUtc" - @hours * interval '1 hour' WHERE "Id" = @chat""",
            connection, tx))
        {
            cmd.Parameters.AddWithValue("hours", hours);
            cmd.Parameters.AddWithValue("chat", chatId);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync(Ct));
        }

        await tx.CommitAsync(Ct);
    }

    private static async Task SetBindingProfileAsync(string adminConnectionString, Guid tenantId, Guid bindingId, string profile)
    {
        await using var connection = new NpgsqlConnection(adminConnectionString);
        await connection.OpenAsync(Ct);
        await using var tx = await connection.BeginTransactionAsync(Ct);
        await using (var scope = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, true)", connection, tx))
        {
            scope.Parameters.AddWithValue("tenant", tenantId.ToString("D"));
            await scope.ExecuteScalarAsync(Ct);
        }

        await using (var cmd = new NpgsqlCommand(
            """UPDATE tenant."WhatsAppFlowBindings" SET "Profile" = @profile WHERE "Id" = @id""",
            connection, tx))
        {
            cmd.Parameters.AddWithValue("profile", profile);
            cmd.Parameters.AddWithValue("id", bindingId);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync(Ct));
        }

        await tx.CommitAsync(Ct);
    }

    private static async Task<Guid> CreateVerifiedPhoneUserAsync(IServiceProvider root, string displayName, string culture, string phone)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var userId = Guid.Empty;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            userId = (await services.GetRequiredService<IUserRepository>()
                .CreateAsync(displayName.Trim(), culture, "America/Argentina/Buenos_Aires", ct)).Id;
            var method = LoginMethod.CreatePhone(userId, PhoneNumber.Create(phone).Value);
            method.Verify(services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
            services.GetRequiredService<ILoginMethodRepository>().Add(method);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        return userId;
    }

    private static async Task AddMemberWithPermissionsAsync(ApiFactory targetFactory, Guid tenantId, Guid userId, params string[] permissions)
    {
        var memberId = await OrganizationJourney.AddActiveMemberAsync(targetFactory, tenantId, userId, Ct);
        using var scope = targetFactory.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var _ = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var role = Role.Create("Rol " + Guid.NewGuid().ToString("N")[..8], null, RoleScope.Organization, null, permissions).Value;
            var db = services.GetRequiredService<ApplicationDbContext>();
            db.Add(role);
            db.Add(RoleAssignment.Assign(memberId, role.Id, role.Scope, null, null).Value);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
    }

    private static async Task DeactivateMemberAsync(IServiceProvider root, Guid tenantId, Guid userId)
    {
        await using var scope = root.CreateAsyncScope();
        using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var member = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .Members.SingleAsync(m => m.UserId == userId, ct);
            Assert.True(member.Deactivate().IsSuccess);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
    }

    private static async Task SetFormsModuleEnabledAsync(WebApplicationFactory<Program> host, Guid tenantId, bool enabled)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var feature = await services.GetRequiredService<ApplicationDbContext>().TenantFeatures
                .SingleAsync(f => f.TenantId == tenantId && f.FeatureKey == "forms", ct);
            Assert.True(feature.Update(enabled, feature.Source, null).IsSuccess);
            services.GetRequiredService<ISecurityEventRepository>().Add(
                Domain.Auditing.SecurityEvent.ForTenantFeatures(
                    Domain.Auditing.AuditActorKind.System,
                    Guid.Empty,
                    tenantId,
                    "Toggle forms in B9 test",
                    services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
    }

    private sealed class AdvancingTimeProvider(DateTimeOffset startUtc) : TimeProvider
    {
        private long _utcTicks = startUtc.UtcDateTime.Ticks;

        public override DateTimeOffset GetUtcNow() =>
            new(Interlocked.Read(ref _utcTicks), TimeSpan.Zero);

        public void Advance(TimeSpan delta) =>
            Interlocked.Add(ref _utcTicks, delta.Ticks);

        public void SyncToAtLeast(DateTimeOffset minimumUtc)
        {
            var minTicks = minimumUtc.UtcDateTime.Ticks;
            while (true)
            {
                var current = Interlocked.Read(ref _utcTicks);
                if (current >= minTicks) return;
                if (Interlocked.CompareExchange(ref _utcTicks, minTicks, current) == current) return;
            }
        }
    }

    private sealed class ControllableSinkGate
    {
        public volatile bool FailNextWithTechnicalError;
        public bool InterruptAfterCommit;
        public Guid? CommittedRecordId;
        public int Captures;
        public int Replays;
    }

    private sealed class DelegatingSink(IStructuredRecordSink inner, ControllableSinkGate gate) : IStructuredRecordSink
    {
        public async Task<Result<StructuredRecordReceipt>> CaptureAsync(StructuredRecordCapture capture, CancellationToken ct)
        {
            gate.Captures++;
            if (gate.FailNextWithTechnicalError)
            {
                return Error.ServiceUnavailable("Test.TransientFailure", "Simulated transient database failure.");
            }

            var captured = await inner.CaptureAsync(capture, ct);
            if (gate.InterruptAfterCommit && captured.IsSuccess)
            {
                gate.CommittedRecordId = captured.Value.RecordId;
                return Error.ServiceUnavailable("Test.Interrupted", "Lost confirmation after commit.");
            }
            return captured;
        }

        public Task<Result<StructuredRecordReceipt?>> TryReplayAsync(StructuredRecordCapture capture,
            IReadOnlyList<StructuredRecordFileFingerprint> expectedFiles, CancellationToken ct)
        {
            gate.Replays++;
            return inner.TryReplayAsync(capture, expectedFiles, ct);
        }
    }

    internal sealed class PublishingFakeFlowClient : IWhatsAppFlowClient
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

        public IReadOnlyCollection<string> Payloads => _payloads;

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
