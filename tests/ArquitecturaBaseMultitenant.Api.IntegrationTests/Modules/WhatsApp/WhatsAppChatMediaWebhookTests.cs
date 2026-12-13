using System.Text;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Webhook;
using ArquitecturaBaseMultitenant.Infrastructure.Phones;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

public sealed class WhatsAppChatMediaWebhookTests
{
    [Theory]
    [InlineData("image/jpeg", WhatsAppMediaKind.Image, 5_000_000)]
    [InlineData("audio/ogg; codecs=opus", WhatsAppMediaKind.Audio, 16_000_000)]
    [InlineData("video/mp4", WhatsAppMediaKind.Video, 16_000_000)]
    [InlineData("application/pdf", WhatsAppMediaKind.Document, 100_000_000)]
    public void Chat_file_limits_use_decimal_megabytes(string declaredType, WhatsAppMediaKind kind, long bytes) =>
        Assert.Equal((kind, bytes), WhatsAppChatMediaPolicy.Find(declaredType)!.Value);

    [Fact]
    public void Detects_unsupported_media_and_wipes_provisional_details_on_permanent_failure()
    {
        var message = WhatsAppChatMessage.Inbound(Guid.NewGuid(), "wamid.unsupported", null, WhatsAppMediaKind.Document,
            new DateTime(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc));
        Assert.Null(WhatsAppChatMediaPolicy.Find("application/octet-stream"));
        var skipped = WhatsAppChatFile.Inbound(message, null, "application/octet-stream", "invalid", "private-name");
        Assert.Equal(WhatsAppChatFileLinkState.Skipped, skipped.State);
        Assert.Null(skipped.DeclaredFileName);
        Assert.Null(skipped.MediaType);

        var pending = WhatsAppChatFile.Inbound(message, "123", "text/plain", "digest", " private-name ");
        Assert.Equal(message.CreatedAtUtc, pending.NextAttemptAtUtc);
        pending.ScheduleRetry(message.CreatedAtUtc.AddSeconds(30));
        Assert.Equal(1, pending.Attempts);
        pending.Fail();
        pending.ScheduleRetry(message.CreatedAtUtc.AddMinutes(1));
        Assert.Equal(WhatsAppChatFileLinkState.Failed, pending.State);
        Assert.Equal(1, pending.Attempts);
        Assert.Null(pending.NextAttemptAtUtc);
        Assert.Null(pending.MetaMediaId);
        Assert.Null(pending.Sha256);
        Assert.Null(pending.DeclaredFileName);
    }

    [Fact]
    public void Accepts_media_metadata_in_inbound_and_echoes_and_leaves_stickers_as_type_only()
    {
        var reader = new WhatsAppWebhookReader(new LibPhoneNumberParser(), NullLogger<WhatsAppWebhookReader>.Instance);
        var body = """
            {"object":"whatsapp_business_account","entry":[{"changes":[
                {"field":"messages","value":{"metadata":{"phone_number_id":"123"},"messages":[
                    {"id":"wamid.document","from":"541143215678","timestamp":"1791400000","type":"document",
                        "document":{"id":1234,"mime_type":"application/pdf","sha256":"dGVzdA==","filename":"informe.pdf","caption":"Informe"}},
                    {"id":"wamid.sticker","from":"541143215678","timestamp":"1791400001","type":"sticker",
                        "sticker":{"id":"2222","mime_type":"image/webp"}}
                ]}},
                {"field":"smb_message_echoes","value":{"metadata":{"phone_number_id":"123"},"message_echoes":[
                    {"id":"wamid.echo","to":"541143215678","timestamp":"1791400002","type":"audio",
                        "audio":{"id":"3456","mime_type":"audio/ogg; codecs=opus","sha256":"ZWNobw==","voice":true}}
                ]}}
            ]}]}
            """;

        var result = reader.Read(Encoding.UTF8.GetBytes(body));

        Assert.True(result.IsSuccess);
        var document = Assert.IsType<WhatsAppWebhookMedia>(result.Value.Messages[0].Media);
        Assert.Equal("1234", document.Id);
        Assert.Equal("application/pdf", document.MediaType);
        Assert.Equal("dGVzdA==", document.Sha256);
        Assert.Equal("informe.pdf", document.FileName);
        Assert.Equal("Informe", result.Value.Messages[0].Text);
        Assert.Null(result.Value.Messages[1].Media);
        Assert.Equal("sticker", result.Value.Messages[1].ContentType);
        Assert.Equal("3456", Assert.Single(result.Value.MessageEchoes).Media?.Id);
    }
}
