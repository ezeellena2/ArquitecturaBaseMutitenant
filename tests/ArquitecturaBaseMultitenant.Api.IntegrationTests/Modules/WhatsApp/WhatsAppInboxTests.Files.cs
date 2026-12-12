using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

public sealed partial class WhatsAppInboxTests
{
    private const string PlatformConversations = "/api/platform/whatsapp/conversations";
    private const string PrivateAttachmentName = "adjunto-privado.exe";
    private static readonly byte[] AttachmentBytes = [1, 2, 3, 4];

    [Fact]
    public async Task Attachment_is_projected_only_in_detail_and_only_its_inbox_can_open_it()
    {
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph()).WithFakeCloud();
        using var owner = WhatsAppAttentionJourney.Client(host);
        using var otherOwner = WhatsAppAttentionJourney.Client(host);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        owner.DefaultRequestHeaders.AcceptLanguage.ParseAdd("es-AR");
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, otherOwner, Ct);
        using var restricted = await AgentAsync(host, tenantId, Permissions.WhatsApp.Internal);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct);
        Assert.True(connected.IsSuccessStatusCode);
        var person = WhatsAppAttentionJourney.NewPhone();
        var other = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, number, person, "Hola", Ct);
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, number, other, "Buenas", Ct);
        var listPath = $"{Customers}/conversations";
        var initial = await JsonAsync(await owner.GetAsync(listPath, Ct));
        var chatId = Id(Row(initial, person));
        var otherChatId = Id(Row(initial, other));
        var fileId = await AddAttachmentAsync(host, tenantId, chatId, WhatsAppMediaKind.Audio);
        var filePath = $"{listPath}/{chatId}/files/{fileId}/content";

        var list = await JsonAsync(await owner.GetAsync(listPath, Ct));
        Assert.Equal("Mandó un audio", Row(list, person).GetProperty("lastMessagePreview").GetString());
        Assert.Equal(Row(initial, other).GetProperty("lastMessagePreview").GetString(),
            Row(list, other).GetProperty("lastMessagePreview").GetString());
        Assert.DoesNotContain("adjunto-privado", list.GetRawText(), StringComparison.Ordinal);
        var detail = await JsonAsync(await owner.GetAsync($"{listPath}/{chatId}", Ct));
        var message = Assert.Single(detail.GetProperty("messages").GetProperty("items").EnumerateArray(),
            item => item.TryGetProperty("file", out _));
        var file = message.GetProperty("file");
        Assert.Equal((fileId, "adjunto-privado.mp3", "Stored"),
            (file.GetProperty("id").GetGuid(), file.GetProperty("name").GetString(), file.GetProperty("state").GetString()));
        Assert.Equal(AttachmentBytes.Length, file.GetProperty("size").GetInt32());

        await AssertAttachmentMissingAsync(owner, $"{listPath}/{otherChatId}/files/{fileId}/content");
        await AssertAttachmentMissingAsync(owner, $"/api/organization/whatsapp/internal/conversations/{chatId}/files/{fileId}/content");
        await AssertAttachmentMissingAsync(otherOwner, filePath);
        await AssertAttachmentMissingAsync(restricted, filePath);
        using var anonymousResult = await anonymous.GetAsync(filePath, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousResult.StatusCode);
        using var stillForbidden = await restricted.GetAsync(listPath, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, stillForbidden.StatusCode);

        using var request = new HttpRequestMessage(HttpMethod.Get, filePath);
        request.Headers.Range = new RangeHeaderValue(1, 2);
        using var response = await owner.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.PartialContent, response.StatusCode);
        Assert.Equal("bytes 1-2/4", response.Content.Headers.ContentRange?.ToString());
        Assert.Equal(new byte[] { 2, 3 }, await response.Content.ReadAsByteArrayAsync(Ct));
        AssertPrivateInline(response, FileMediaTypes.AudioMpeg, "adjunto-privado.mp3");
    }

    [Fact]
    public async Task Platform_consultation_serves_its_thumbnail_and_masks_missing_attend_permission()
    {
        var number = WhatsAppAttentionJourney.NewNumberId();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), settings: new Dictionary<string, string>
        {
            ["WhatsApp:PhoneNumberId"] = number,
            ["WhatsApp:AccessToken"] = "configured-token",
        }).WithFakeCloud();
        using var manager = await ChatOperatorAsync(host, PlatformPermissions.WhatsApp.Manage, PlatformPermissions.WhatsApp.Attend);
        using var withoutAttend = await ChatOperatorAsync(host, PlatformPermissions.WhatsApp.Manage);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var settings = await JsonAsync(await manager.GetAsync("/api/platform/whatsapp/number", Ct));
        using var enable = await manager.PutAsJsonAsync("/api/platform/whatsapp/number",
            new { consultationsEnabled = true, version = settings.GetProperty("number").GetProperty("version").GetUInt32() }, Ct);
        Assert.True(enable.IsSuccessStatusCode);
        var person = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, number, person, "Ayuda", Ct);
        var chatId = Id(Row(await JsonAsync(await manager.GetAsync(PlatformConversations, Ct)), person));
        var fileId = await AddAttachmentAsync(host, tenantId: null, chatId, WhatsAppMediaKind.Image);
        var filePath = $"{PlatformConversations}/{chatId}/files/{fileId}";
        await AssertAttachmentMissingAsync(withoutAttend, filePath + "/thumbnail");

        var detail = await JsonAsync(await manager.GetAsync($"{PlatformConversations}/{chatId}", Ct));
        var message = Assert.Single(detail.GetProperty("messages").GetProperty("items").EnumerateArray(),
            item => item.TryGetProperty("file", out _));
        Assert.True(message.GetProperty("file").GetProperty("hasThumbnail").GetBoolean());
        Assert.False(message.TryGetProperty("transcript", out _));
        Assert.False(message.TryGetProperty("transcriptionFailed", out _));
        using var response = await manager.GetAsync(filePath + "/thumbnail", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(AttachmentBytes, await response.Content.ReadAsByteArrayAsync(Ct));
        AssertPrivateInline(response, FileMediaTypes.Jpeg, "adjunto-privado.jpg");
    }

    private static async Task<Guid> AddAttachmentAsync(WebApplicationFactory<Program> host, Guid? tenantId, Guid chatId, WhatsAppMediaKind kind)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var access = tenantId is { } tenant ? services.GetRequiredService<ITenantScope>().Enter(tenant) : null;
        var png = kind == WhatsAppMediaKind.Image;
        var mediaType = png ? FileMediaTypes.Png : FileMediaTypes.AudioMpeg;
        var store = services.GetRequiredService<IFileStore>();
        await using var bytes = new MemoryStream(AttachmentBytes);
        var source = await store.PutAsync(new FileObject(Guid.NewGuid(), mediaType, bytes.Length), bytes, Ct);
        bytes.Position = 0;
        var thumbnail = png ? await store.PutAsync(new FileObject(Guid.NewGuid(), FileMediaTypes.Jpeg, bytes.Length), bytes, Ct) : null;
        var input = new VerifiedFile(WhatsAppChatMediaPolicy.Use, source.StorageKey, thumbnail?.StorageKey, PrivateAttachmentName, mediaType,
            bytes.Length, new string('a', 64), png ? 1 : null, png ? 1 : null, tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async c =>
        {
            var stored = services.GetRequiredService<StoredFileWriter>().Add(input);
            var wamid = "wamid.attachment-test." + Guid.NewGuid().ToString("N");
            if (tenantId is null)
            {
                var chat = await db.Set<PlatformWhatsAppChat>().SingleAsync(row => row.Id == chatId, c);
                var message = PlatformWhatsAppChatMessage.Inbound(chatId, wamid, PrivateAttachmentName, kind, now);
                var link = PlatformWhatsAppChatFile.Inbound(message, "1", mediaType, null, PrivateAttachmentName);
                link.Store(stored.Id);
                db.AddRange(message, link);
                chat.RecordInbound(now, PrivateAttachmentName);
            }
            else
            {
                var chat = await db.Set<WhatsAppChat>().SingleAsync(row => row.Id == chatId, c);
                var message = WhatsAppChatMessage.Inbound(chatId, wamid, PrivateAttachmentName, kind, now);
                var link = WhatsAppChatFile.Inbound(message, "1", mediaType, null, PrivateAttachmentName);
                link.Store(stored.Id);
                db.AddRange(message, link);
                chat.RecordInbound(now, PrivateAttachmentName);
            }
            return Result.Success(stored.Id);
        }, CommitPolicy.OnSuccess, Ct);
        return result.Value;
    }

    private static async Task<HttpClient> ChatOperatorAsync(WebApplicationFactory<Program> host, params string[] permissions)
    {
        var client = WhatsAppAttentionJourney.Client(host);
        var account = await AccountJourney.RegisterAsync(host, client, Ct);
        await PlatformOperators.GrantAsync(host.Services, account.UserId, permissions, Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        return client;
    }

    private static async Task AssertAttachmentMissingAsync(HttpClient client, string filePath)
    {
        using var response = await client.GetAsync(filePath, Ct);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(WhatsAppErrors.ChatFileNotFoundCode, await CodeAsync(response));
    }

    private static void AssertPrivateInline(HttpResponseMessage response, string type, string name)
    {
        Assert.Equal(type, response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("inline", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal(name, response.Content.Headers.ContentDisposition?.FileNameStar);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
    }
}
