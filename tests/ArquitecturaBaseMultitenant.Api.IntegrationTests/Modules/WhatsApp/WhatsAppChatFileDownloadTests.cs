using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppChatFileDownloadTests(ApiFactory factory)
{
    private const string MediaId = "987654321";
    private const string FileName = "registro-interno.txt";
    internal static readonly byte[] Bytes = "Informe del dia\n"u8.ToArray();
    private static readonly byte[] Digest = SHA256.HashData(Bytes);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Inbound_attachment_retries_stores_once_and_expires_without_a_caption_or_author()
    {
        using var transport = new MetaMedia() { Unavailable = true };
        await using var configured = WhatsAppAttentionJourney.Host(factory, new FakeGraph()).WithFakeCloud();
        await using var host = configured.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddHttpClient<IWhatsAppMediaClient, WhatsAppMediaClient>().ConfigurePrimaryHttpMessageHandler(() => transport)));
        using var owner = WhatsAppAttentionJourney.Client(host);
        using var otherOwner = WhatsAppAttentionJourney.Client(host);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var (_, otherTenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, otherOwner, Ct);
        var phoneId = RandomNumberGenerator.GetInt32(100_000_000, int.MaxValue).ToString(CultureInfo.InvariantCulture);
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, phoneId, Ct);
        Assert.True(connected.IsSuccessStatusCode);
        var wamid = "wamid.chat-file." + Guid.NewGuid().ToString("N");
        var body = DocumentEvent(host.Services.GetRequiredService<TimeProvider>(), phoneId, wamid, WhatsAppAttentionJourney.NewPhone());

        using var accepted = await WhatsAppAttentionJourney.WebhookAsync(anonymous, body, Ct);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        await WhatsAppAttentionJourney.ProcessInboundAsync(host, Ct);

        var message = await InTenantAsync(host, tenantId, sp => Db(sp).Set<WhatsAppChatMessage>().AsNoTracking()
            .SingleAsync(row => row.Wamid == wamid, Ct));
        Assert.Null(message.Text);
        Assert.Null(message.AuthorName);

        var created = await FindLinkAsync(host, tenantId, message.Id);
        Assert.Equal(WhatsAppChatFileLinkState.Pending, created.State);
        Assert.Equal(FileName, created.DeclaredFileName);
        Assert.True((await RunTurnAsync(host, otherTenantId)).IsSuccess);
        Assert.False(await InTenantAsync(host, otherTenantId, sp => Db(sp).Set<WhatsAppChatFile>().AnyAsync(file => file.Id == created.Id, Ct)));
        Assert.Equal(0, transport.Requests);

        // Meta no responde: el turno no falla, anota el intento en la fila y la próxima vez dentro de 30 s (ADR 0080 §3).
        var beforeRetry = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        Assert.True((await RunTurnAsync(host, tenantId)).IsSuccess);
        var retried = await FindLinkAsync(host, tenantId, message.Id);
        Assert.Equal(WhatsAppChatFileLinkState.Retrying, retried.State);
        Assert.Equal(1, retried.Attempts);
        await InTenantAsync(host, tenantId, sp => sp.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async c =>
        {
            await Db(sp).Database.ExecuteSqlAsync($"""
                UPDATE tenant."WhatsAppChatFiles" SET "CreatedAtUtc" = "CreatedAtUtc" - interval '4000 days' WHERE "Id" = {retried.Id}
                """, c);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct));
        await InTenantAsync(host, tenantId, async sp =>
        {
            var retention = sp.GetRequiredService<IWhatsAppMessageRetentionService>();
            Assert.Equal(0, (await retention.ClearExpiredOrganizationChatsAsync(Ct)).Value);
            return true;
        });
        Assert.InRange(retried.NextAttemptAtUtc!.Value, beforeRetry.AddSeconds(29), beforeRetry.AddSeconds(90));

        transport.Unavailable = false;
        Assert.True((await RunTurnAsync(host, tenantId)).IsSuccess);
        Assert.Equal(1, transport.Requests);
        await MakeDueAsync(host, tenantId, message.Id, null);
        Assert.True((await RunTurnAsync(host, tenantId)).IsSuccess);
        var link = await FindLinkAsync(host, tenantId, message.Id);
        Assert.Equal(WhatsAppChatFileLinkState.Stored, link.State);
        Assert.Null(link.MetaMediaId);
        Assert.Null(link.DeclaredFileName);
        Assert.Null(link.NextAttemptAtUtc);
        var fileId = Assert.IsType<Guid>(link.FileId);
        Assert.Equal(3, transport.Requests);
        Assert.True((await RunTurnAsync(host, tenantId)).IsSuccess);
        await InTenantAsync(host, tenantId, async sp =>
        {
            var file = await Db(sp).Set<StoredFile>().AsNoTracking().SingleAsync(row => row.Id == fileId, Ct);
            Assert.Equal(FileName, file.FileName);
            Assert.Equal("text/plain", file.MediaType);
            Assert.Equal(Convert.ToHexStringLower(Digest), file.Sha256);
            await using var payload = await sp.GetRequiredService<IFileStore>().OpenReadAsync(file.StorageKey, Ct);
            Assert.NotNull(payload);
            using var copy = new MemoryStream();
            await payload.CopyToAsync(copy, Ct);
            Assert.Equal(Bytes, copy.ToArray());
            return true;
        });
        Assert.Equal(3, transport.Requests);

        // Sigue almacenado, pero el plazo ya impide obtenerlo aunque la purga no haya corrido.
        using var expired = await owner.GetAsync(
            $"/api/organization/whatsapp/customers/conversations/{message.ChatId}/files/{fileId}/content", Ct);
        Assert.Equal(HttpStatusCode.NotFound, expired.StatusCode);
        await using (var detection = host.Services.CreateAsyncScope())
        {
            var cutoff = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var targets = await detection.ServiceProvider.GetRequiredService<IWhatsAppChatRetentionRepository>()
                .ListOrganizationIdsWithExpiredChatsAsync(cutoff, Ct);
            Assert.Contains(tenantId, targets);
            Assert.DoesNotContain(otherTenantId, targets);
        }

        await InTenantAsync(host, tenantId, async sp =>
        {
            var retention = sp.GetRequiredService<IWhatsAppMessageRetentionService>();
            Assert.Equal(1, (await retention.ClearExpiredOrganizationChatsAsync(Ct)).Value);
            Assert.Equal(0, (await retention.ClearExpiredOrganizationChatsAsync(Ct)).Value);
            Assert.False(await Db(sp).Set<WhatsAppChatFile>().AnyAsync(row => row.Id == link.Id, Ct));
            Assert.False(await Db(sp).Set<StoredFile>().AnyAsync(row => row.Id == fileId && row.ReleasedAtUtc == null, Ct));
            return true;
        });

        await VerifyUnreadableNameAsync(host, anonymous, phoneId, tenantId, transport);
    }

    private static async Task VerifyUnreadableNameAsync(WebApplicationFactory<Program> host, HttpClient anonymous,
        string phoneId, Guid tenantId, MetaMedia transport)
    {
        var wamid = "wamid.unreadable-chat-file." + Guid.NewGuid().ToString("N");
        var body = DocumentEvent(host.Services.GetRequiredService<TimeProvider>(), phoneId, wamid, WhatsAppAttentionJourney.NewPhone());
        using var accepted = await WhatsAppAttentionJourney.WebhookAsync(anonymous, body, Ct);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        await WhatsAppAttentionJourney.ProcessInboundAsync(host, Ct);

        var message = await InTenantAsync(host, tenantId, sp => Db(sp).Set<WhatsAppChatMessage>().AsNoTracking()
            .SingleAsync(row => row.Wamid == wamid, Ct));
        byte[] unreadable = [1, 2, 3, 4, 5];
        await InTenantAsync(host, tenantId, sp => sp.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async c =>
        {
            await Db(sp).Database.ExecuteSqlAsync($"""
                UPDATE tenant."WhatsAppChatFiles" SET "DeclaredFileName" = {unreadable} WHERE "MessageId" = {message.Id}
                """, c);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct));

        transport.Unavailable = true;
        Assert.True((await RunTurnAsync(host, tenantId)).IsSuccess);
        Assert.Equal(WhatsAppChatFileLinkState.Retrying, (await FindLinkAsync(host, tenantId, message.Id)).State);
        Assert.True(await HasNameCipherAsync());

        // Con las esperas agotadas, el próximo fallo deja el archivo en Failed y vacía su nombre cifrado.
        var retries = host.Services.GetRequiredService<QueuedMessageCatalog>().GetRequired(typeof(DownloadChatMedia)).Fairness!
            .ItemRetryDelays.Count;
        await MakeDueAsync(host, tenantId, message.Id, retries);
        Assert.True((await RunTurnAsync(host, tenantId)).IsSuccess);
        Assert.Equal(WhatsAppChatFileLinkState.Failed, (await FindLinkAsync(host, tenantId, message.Id)).State);
        Assert.False(await HasNameCipherAsync());

        Task<bool> HasNameCipherAsync() => InTenantAsync(host, tenantId, sp => Db(sp).Database.SqlQuery<bool>($"""
            SELECT "DeclaredFileName" IS NOT NULL AS "Value" FROM tenant."WhatsAppChatFiles" WHERE "MessageId" = {message.Id}
            """).SingleAsync(Ct));
    }

    internal static string DocumentEvent(TimeProvider clock, string phoneId, string wamid, string from) =>
        JsonSerializer.Serialize(new
        {
            @object = "whatsapp_business_account",
            entry = new[] { new { id = "waba-" + phoneId, changes = new[] { new { field = "messages", value = new
            {
                metadata = new { phone_number_id = phoneId },
                messages = new[] { new
                {
                    id = wamid,
                    from = from.TrimStart('+'),
                    type = "document",
                    timestamp = clock.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
                    document = new { id = MediaId, filename = FileName, mime_type = "text/plain", sha256 = Convert.ToBase64String(Digest) },
                } },
            } } } } },
        });

    private static ApplicationDbContext Db(IServiceProvider sp) => sp.GetRequiredService<ApplicationDbContext>();

    /// <summary>Corre el turno encolado de la organización, con su id, como la cola (ADR 0080).</summary>
    private static Task<Result> RunTurnAsync(WebApplicationFactory<Program> host, Guid tenantId) =>
        ChatMediaTurns.RunQueuedAsync(host, tenantId, Ct);

    /// <summary>Lo deja vencido (como si hubiera pasado su espera) y, si se pide, con esa cantidad de intentos fallidos.</summary>
    private static Task<Result> MakeDueAsync(WebApplicationFactory<Program> host, Guid tenantId, Guid messageId, int? attempts) =>
        InTenantAsync(host, tenantId, sp => sp.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async c =>
        {
            await Db(sp).Database.ExecuteSqlAsync($"""
                UPDATE tenant."WhatsAppChatFiles" SET "NextAttemptAtUtc" = now() - interval '1 minute',
                    "Attempts" = COALESCE({attempts}, "Attempts") WHERE "MessageId" = {messageId}
                """, c);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct));

    private static Task<WhatsAppChatFile> FindLinkAsync(WebApplicationFactory<Program> host, Guid tenantId, Guid messageId) =>
        InTenantAsync(host, tenantId, sp => Db(sp).Set<WhatsAppChatFile>().AsNoTracking().SingleAsync(row => row.MessageId == messageId, Ct));

    private static async Task<T> InTenantAsync<T>(WebApplicationFactory<Program> host, Guid id, Func<IServiceProvider, Task<T>> work)
    {
        await using var scope = host.Services.CreateAsyncScope();
        using var enter = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(id);
        return await work(scope.ServiceProvider);
    }

    internal sealed class MetaMedia : HttpMessageHandler
    {
        public bool Unavailable { get; set; }
        private int _requests;
        public int Requests => Volatile.Read(ref _requests);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Interlocked.Increment(ref _requests);
            Assert.Equal(WhatsAppAttentionJourney.Token, request.Headers.Authorization?.Parameter);
            var uri = request.RequestUri!;
            if (Unavailable) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

            if (uri.Host == "graph.facebook.com")
            {
                Assert.EndsWith("/" + MediaId, uri.AbsolutePath, StringComparison.Ordinal);
                Assert.StartsWith("?phone_number_id=", uri.Query, StringComparison.Ordinal);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new
                    {
                        id = MediaId,
                        url = "https://lookaside.fbsbx.com/test-file",
                        mime_type = "text/plain",
                        file_size = Bytes.Length,
                        sha256 = Convert.ToHexStringLower(Digest),
                    }),
                });
            }

            Assert.Equal(new Uri("https://lookaside.fbsbx.com/test-file"), uri);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Bytes) });
        }
    }
}
