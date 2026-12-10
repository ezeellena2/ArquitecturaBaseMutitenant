using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

public sealed partial class WhatsAppInboxTests
{
    private static readonly byte[] ContractPhoto = ContractExamplePhoto.Create();

    [Fact]
    public async Task A_real_run_records_chat_attachment_responses_in_the_three_inboxes()
    {
        const string InternalConversations = "/api/organization/whatsapp/internal/conversations";
        var platformNumber = WhatsAppAttentionJourney.NewNumberId();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), settings: new Dictionary<string, string>
        {
            ["WhatsApp:PhoneNumberId"] = platformNumber,
            ["WhatsApp:AccessToken"] = "configured-token",
        }).WithFakeCloud();
        using var owner = WhatsAppAttentionJourney.Client(host);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        using var platform = await ChatOperatorAsync(host, PlatformPermissions.WhatsApp.Manage, PlatformPermissions.WhatsApp.Attend);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var organizationNumber = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, organizationNumber, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var organizationChannel = await connected.Content.ReadFromJsonAsync<JsonElement>(Ct);

        var number = await platform.GetFromJsonAsync<JsonElement>("/api/platform/whatsapp/number", Ct);
        using var consultations = await platform.PutAsJsonAsync("/api/platform/whatsapp/number",
            new { consultationsEnabled = true, version = number.GetProperty("number").GetProperty("version").GetUInt32() }, Ct);
        Assert.True(consultations.IsSuccessStatusCode, await consultations.Content.ReadAsStringAsync(Ct));

        await CloseChatContractBotAsync(owner, $"/api/organization/whatsapp/numbers/{Id(organizationChannel)}/bot");
        await CloseChatContractBotAsync(platform, "/api/platform/whatsapp/bot");

        var customerPhone = WhatsAppAttentionJourney.NewPhone();
        var employeePhone = WhatsAppAttentionJourney.NewPhone();
        var platformPhone = WhatsAppAttentionJourney.NewPhone();
        await AddActiveMemberWithPhoneAsync(tenantId, employeePhone);
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, organizationNumber, customerPhone, "Hola", Ct);
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, organizationNumber, employeePhone, "Consulta interna", Ct);
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, platformNumber, platformPhone, "Consulta de Plataforma", Ct);

        var recorder = new ContractExampleRecorder("whatsapp-chat-files.json");
        if (organizationChannel.GetProperty("displayNumber").GetString() is { Length: > 0 } channelNumber)
            recorder.Replace(channelNumber, "+5491130000004");
        await RecordChatActorNameAsync(recorder, owner, "Laura Ríos");
        await RecordChatActorNameAsync(recorder, platform, "Mariana Arias");
        await RecordChatAttachmentExampleAsync(recorder, owner, Customers + "/conversations", customerPhone, "+5491130000001", "Clientes");
        await RecordChatAttachmentExampleAsync(recorder, owner, InternalConversations, employeePhone, "+5491130000002", "Internos");
        await RecordChatAttachmentExampleAsync(recorder, platform, PlatformConversations, platformPhone, "+5491130000003", "Plataforma");
        recorder.Publish();
    }

    private static async Task CloseChatContractBotAsync(HttpClient client, string path)
    {
        var current = await client.GetFromJsonAsync<JsonElement>(path, Ct);
        using var saved = await client.PutAsJsonAsync(path, new
        {
            welcome = "Bienvenidos",
            outOfHours = "Fuera del horario de atención",
            schedule = new { timeZoneId = "America/Argentina/Buenos_Aires", days = Array.Empty<string>() },
            menu = Array.Empty<string>(),
            version = current.GetProperty("version").GetUInt32(),
        }, Ct);
        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct));
    }

    private static async Task RecordChatActorNameAsync(ContractExampleRecorder recorder, HttpClient client, string name)
    {
        var profile = await client.GetFromJsonAsync<JsonElement>("/api/me", Ct);
        if (profile.GetProperty("displayName").GetString() is { Length: > 0 } source) recorder.Replace(source, name);
    }

    private static async Task RecordChatAttachmentExampleAsync(ContractExampleRecorder recorder, HttpClient client,
        string conversations, string phone, string stablePhone, string inbox)
    {
        var list = await client.GetFromJsonAsync<JsonElement>(conversations, Ct);
        var id = Id(Row(list, phone));
        recorder.Replace(phone, stablePhone);
        recorder.Replace(phone.TrimStart('+'), stablePhone.TrimStart('+'));
        var path = conversations + "/{id}";
        var url = $"{conversations}/{id}";

        using var invalid = await PostChatContractPhotoAsync(client, url, caption: new string('a', 1025));
        await RecordChatContractResponseAsync(recorder, $"Texto demasiado largo en {inbox}", "POST", path + "/attachments", invalid,
            HttpStatusCode.BadRequest, "Validation.Failed");
        using var unsupported = await PostChatContractPhotoAsync(client, url, caption: "Archivo incompatible", mediaType: "application/zip");
        await RecordChatContractResponseAsync(recorder, $"Archivo incompatible en {inbox}", "POST", path + "/attachments", unsupported,
            HttpStatusCode.BadRequest, WhatsAppErrors.ChatFileUnsupportedCode);

        using var upload = await PostChatContractPhotoAsync(client, url, caption: "Foto de la entrada");
        var accepted = await RecordChatContractResponseAsync(recorder, $"Archivo aceptado en {inbox}", "POST", path + "/attachments",
            upload, HttpStatusCode.Accepted);
        var messageId = accepted.GetProperty("messageId").GetGuid();
        using var detail = await client.GetAsync(url, Ct);
        var conversation = await RecordChatContractResponseAsync(recorder, $"Conversación con archivo en {inbox}", "GET", path,
            detail, HttpStatusCode.OK);
        var message = Assert.Single(conversation.GetProperty("messages").GetProperty("items").EnumerateArray(),
            item => item.GetProperty("id").GetGuid() == messageId);
        var file = message.GetProperty("file");
        Assert.Equal("Image", file.GetProperty("kind").GetString());
        Assert.Equal("Stored", file.GetProperty("state").GetString());
        Assert.True(file.GetProperty("hasThumbnail").GetBoolean());
        Assert.Equal("foto.png", file.GetProperty("name").GetString());

        var fileId = file.GetProperty("id").GetGuid();
        foreach (var (variant, mediaType) in new[] { ("thumbnail", FileMediaTypes.Jpeg), ("content", FileMediaTypes.Png) })
        {
            using var download = await client.GetAsync($"{url}/files/{fileId}/{variant}", Ct);
            Assert.Equal(HttpStatusCode.OK, download.StatusCode);
            AssertPrivateInline(download, mediaType, variant == "thumbnail" ? "foto.jpg" : "foto.png");
            var bytes = await download.Content.ReadAsByteArrayAsync(Ct);
            if (variant == "content") Assert.Equal(ContractPhoto, bytes);
            else Assert.NotEmpty(bytes);

            using var missing = await client.GetAsync($"{url}/files/{Guid.NewGuid()}/{variant}", Ct);
            await RecordChatContractResponseAsync(recorder, $"Archivo ausente en {inbox} ({variant})", "GET",
                path + "/files/{fileId}/" + variant, missing, HttpStatusCode.NotFound, WhatsAppErrors.ChatFileNotFoundCode);
        }
    }

    private static async Task<HttpResponseMessage> PostChatContractPhotoAsync(HttpClient client, string url, string caption,
        string mediaType = FileMediaTypes.Png)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url + "/attachments");
        using var multipart = new MultipartFormDataContent();
        using var file = new ByteArrayContent(ContractPhoto);
        file.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        multipart.Add(file, "file", "foto.png");
        multipart.Add(new StringContent(caption), "text");
        request.Content = multipart;
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        return await client.SendAsync(request, Ct);
    }

    private static async Task<JsonElement> RecordChatContractResponseAsync(ContractExampleRecorder recorder, string name, string method,
        string path, HttpResponseMessage response, HttpStatusCode status, string? code = null)
    {
        Assert.True(status == response.StatusCode, $"{name}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(Ct)}");
        var body = await recorder.RecordAsync(name, method, path, response, Ct);
        if (code is not null) Assert.Equal(code, body.GetProperty("code").GetString());
        return body;
    }
}
