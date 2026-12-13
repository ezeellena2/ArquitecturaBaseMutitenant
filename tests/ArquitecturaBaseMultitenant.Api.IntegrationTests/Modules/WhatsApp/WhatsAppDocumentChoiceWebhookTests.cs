using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Webhook;
using ArquitecturaBaseMultitenant.Infrastructure.Phones;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

public sealed class WhatsAppDocumentChoiceWebhookTests
{
    [Theory]
    [InlineData("button_reply", 0)]
    [InlineData("list_reply", 9)]
    public void Webhook_preserves_only_a_document_id_and_sealed_position(string kind, int position)
    {
        var documentId = Guid.NewGuid();
        var expected = WhatsAppDocumentChoicePayload.Create(documentId, position);
        var reader = new WhatsAppWebhookReader(new LibPhoneNumberParser(), NullLogger<WhatsAppWebhookReader>.Instance);
        var body = JsonSerializer.SerializeToUtf8Bytes(new
        {
            @object = "whatsapp_business_account",
            entry = new[] { new { changes = new[] { new { field = "messages", value = new
            {
                metadata = new { phone_number_id = "123" },
                messages = new[] { Entry(kind, expected, "wamid.choice"), Entry(kind, expected + "0", "wamid.invalid") },
            } } } } },
        });

        var messages = reader.Read(body).Value.Messages;
        Assert.Equal(expected, messages[0].ReplyId);
        Assert.Null(messages[1].ReplyId);
        Assert.True(WhatsAppDocumentChoicePayload.TryRead(messages[0].ReplyId, out var id, out var selected));
        Assert.Equal(documentId, id);
        Assert.Equal(position, selected);
    }

    private static object Entry(string kind, string id, string wamid) => new
    {
        id = wamid,
        from = "541143215678",
        timestamp = "1791400000",
        type = "interactive",
        interactive = new Dictionary<string, object> { ["type"] = kind, [kind] = new { id, title = "Opción" } },
    };
}
