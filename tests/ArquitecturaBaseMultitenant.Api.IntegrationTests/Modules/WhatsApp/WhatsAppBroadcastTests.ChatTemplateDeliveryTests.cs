using System.Net;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

public sealed partial class WhatsAppBroadcastTests
{
    /// <summary>Una plantilla mandada desde el chat espera en la cola mientras la persona toca «No recibir más».</summary>
    [Theory]
    [InlineData("Marketing", "Accepted", false, false, 1, null)]
    [InlineData("Marketing", "Accepted", true, false, 0, Withdrawn)]
    [InlineData("Marketing", "Accepted", true, true, 0, Withdrawn)]
    [InlineData("Utility", "Accepted", true, false, 1, null)]
    [InlineData("Utility", "NoAnswer", false, true, 0, "No encontramos esa plantilla.")]
    public async Task A_promotion_sent_from_a_chat_stops_when_the_person_unsubscribes_before_it_leaves(
        string category, string initialConsent, bool unsubscribes, bool deleteTemplate, int posts, string? failureReason)
    {
        var meta = new FakeMeta();
        await using var host = MetaHost(meta);
        using var owner = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var phoneNumberId = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, phoneNumberId, Ct))
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var templateId = await TemplateAsync(owner, "Aviso chat", category, "Hola, tenés {{1}} esta semana.");
        await WhatsAppTemplateManagementTests.TemplateWebhookAsync(owner, "waba-" + phoneNumberId, "message_template_status_update",
            new { @event = "APPROVED", message_template_id = 1L, message_template_name = "aviso_chat", message_template_language = "es_AR", reason = "NONE" });
        var phone = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, phoneNumberId, phone, "Hola", Ct);
        var contactId = await ConsentAsync(owner, phone, initialConsent, []);
        var chats = await JsonAsync(await owner.GetAsync($"/api/organization/whatsapp/customers/conversations?search={Uri.EscapeDataString(phone)}", Ct));
        var chat = $"/api/organization/whatsapp/customers/conversations/{Assert.Single(chats.GetProperty("conversations").GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid()}";

        using (var sent = await WhatsAppAttentionJourney.PostAsync(owner, chat + "/templates", new { templateId, variables = new[] { "20%" } }, Ct))
            Assert.Equal(HttpStatusCode.Created, sent.StatusCode);
        if (unsubscribes)
        {
            await ButtonAsync(host, anonymous, phoneNumberId, phone, BotButtons.Unsubscribe);
            var contact = await JsonAsync(await owner.GetAsync($"/api/organization/whatsapp/contacts/{contactId}", Ct));
            Assert.Equal("Unsubscribed", contact.GetProperty("consent").GetString());
        }
        if (deleteTemplate)
        {
            var path = $"/api/organization/whatsapp/templates/{templateId}";
            var version = (await JsonAsync(await owner.GetAsync(path, Ct))).GetProperty("version").GetUInt32();
            using var deleted = await owner.DeleteAsync($"{path}?version={version}", Ct);
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
            using var gone = await owner.GetAsync(path, Ct);
            Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
        }
        Assert.Equal(0, meta.Count(phone, "aviso_chat"));
        await DeliverAsync(host);
        await DeliverAsync(host);

        Assert.Equal(posts, meta.Count(phone, "aviso_chat"));
        var detail = await JsonAsync(await owner.GetAsync(chat, Ct));
        var template = Assert.Single(detail.GetProperty("messages").GetProperty("items").EnumerateArray(),
            item => item.GetProperty("kind").GetString() == "Template");
        Assert.Equal(posts == 0 ? "Failed" : "Sent", template.GetProperty("status").GetString());
        Assert.Equal(failureReason, template.GetProperty("failureReason").GetString());
    }

    private const string Withdrawn = "La persona dejó de aceptar promociones antes de que saliera.";
}
