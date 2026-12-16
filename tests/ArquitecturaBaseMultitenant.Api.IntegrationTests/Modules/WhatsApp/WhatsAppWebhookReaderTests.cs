using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Webhook;
using ArquitecturaBaseMultitenant.Infrastructure.Phones;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// KAN-17: el lector del webhook acepta cualquier E.164 válido (incluidas líneas fijas con WhatsApp Business) y registra
/// los ítems descartados sin exponer teléfonos ni datos personales.
/// </summary>
public sealed class WhatsAppWebhookReaderTests
{
    [Fact]
    public void Shared_contact_uses_only_the_single_unambiguous_card_and_location_preserves_an_explicit_address()
    {
        const string body = """
            {"object":"whatsapp_business_account","entry":[{"changes":[{"field":"messages","value":{
              "metadata":{"phone_number_id":"test-number"},
              "contacts":[{"wa_id":"5491134567890","profile":{"name":"Remitente"}}],
              "messages":[
                {"id":"wamid.card","from":"5491134567890","timestamp":"1791400000","type":"contacts","contacts":[
                  {"name":{"formatted_name":" Carlos  Ibáñez "},"phones":[{"phone":"+54 11 4321-5678","wa_id":"541143215678"}]}]},
                {"id":"wamid.ambiguous","from":"5491134567890","timestamp":"1791400000","type":"contacts","contacts":[
                  {"name":{"formatted_name":"Carlos"},"phones":[{"wa_id":"541143215678"},{"wa_id":"541143215679"}]}]},
                {"id":"wamid.address","from":"5491134567890","timestamp":"1791400000","type":"location","location":
                  {"latitude":-34.619,"longitude":-58.412,"address":" Av. Rivadavia 4520 ","name":"Lugar"}},
                {"id":"wamid.point","from":"5491134567890","timestamp":"1791400000","type":"location","location":
                  {"latitude":-34.62,"longitude":-58.41,"name":"Lugar sin dirección"}}
              ]
            }}]}]}
            """;
        var reader = new WhatsAppWebhookReader(new LibPhoneNumberParser(), new FakeLogger<WhatsAppWebhookReader>());

        var messages = reader.Read(Encoding.UTF8.GetBytes(body)).Value.Messages;

        Assert.Collection(messages,
            item =>
            {
                Assert.Equal("Remitente", item.ProfileName);
                Assert.Equal("Carlos Ibáñez", item.SharedContact?.Name);
                Assert.Equal("+541143215678", item.SharedContact?.Phone);
                Assert.Null(item.Text);
                Assert.DoesNotContain("Ibáñez", item.SharedContact!.ToString(), StringComparison.Ordinal);
            },
            item => Assert.Null(item.SharedContact),
            item =>
            {
                Assert.Equal("Av. Rivadavia 4520", item.LocationAddress);
                Assert.Equal(-34.619m, item.Location?.Latitude);
            },
            item =>
            {
                Assert.Null(item.LocationAddress);
                Assert.NotNull(item.Location);
            });
    }

    [Fact]
    public void Inbound_messages_and_echoes_from_landlines_are_accepted()
    {
        var logger = new FakeLogger<WhatsAppWebhookReader>();
        var reader = new WhatsAppWebhookReader(new LibPhoneNumberParser(), logger);
        var body = JsonSerializer.Serialize(new
        {
            @object = "whatsapp_business_account",
            entry = new[]
            {
                new
                {
                    changes = new object[]
                    {
                        new
                        {
                            field = "messages",
                            value = new
                            {
                                metadata = new { phone_number_id = "pn-landline" },
                                contacts = new[] { new { wa_id = "541143215678", profile = new { name = "Estudio Sur" } } },
                                messages = new object[]
                                {
                                    new { id = "wamid.ar.raw", from = "541143215678", timestamp = "1791400000", type = "text", text = new { body = "Hola desde fijo" } },
                                    new { id = "wamid.ar.plus", from = "+541143215679", timestamp = "1791400001", type = "text", text = new { body = "Con más" } },
                                    new { id = "wamid.es.landline", from = "34912345678", timestamp = "1791400002", type = "text", text = new { body = "Fijo España" } },
                                    new { id = "wamid.ar.mobile", from = "5491134567890", timestamp = "1791400003", type = "text", text = new { body = "Móvil" } },
                                },
                            },
                        },
                        new
                        {
                            field = "smb_message_echoes",
                            value = new
                            {
                                metadata = new { phone_number_id = "pn-landline" },
                                message_echoes = new object[]
                                {
                                    new { id = "wamid.echo.ar", from = "5491100000000", to = "541143215678", timestamp = "1791400004", type = "text", text = new { body = "Respuesta a fijo AR" } },
                                    new { id = "wamid.echo.es", from = "5491100000000", to = "34912345678", timestamp = "1791400005", type = "text", text = new { body = "Respuesta a fijo ES" } },
                                },
                            },
                        },
                    },
                },
            },
        });

        var result = reader.Read(Encoding.UTF8.GetBytes(body));

        Assert.True(result.IsSuccess);
        Assert.Equal(["+541143215678", "+541143215679", "+34912345678", "+5491134567890"],
            result.Value.Messages.Select(message => message.Sender).ToArray());
        Assert.Equal("Estudio Sur", result.Value.Messages[0].ProfileName);
        Assert.Equal("Hola desde fijo", result.Value.Messages[0].Text);
        Assert.Equal(WhatsAppMessageKind.Text, result.Value.Messages[0].Kind);
        Assert.Equal(["+541143215678", "+34912345678"],
            result.Value.MessageEchoes.Select(echo => echo.Recipient).ToArray());
        Assert.Empty(logger.Collector.GetSnapshot());
    }

    [Fact]
    public void Lost_reply_status_keeps_the_normalized_recipient_without_creating_an_inbound_message()
    {
        const string body = """
            {
              "object": "whatsapp_business_account",
              "entry": [{ "changes": [{ "field": "messages", "value": {
                "metadata": { "phone_number_id": "fixture-number" },
                "statuses": [
                  { "id": "wamid.lost", "status": "failed", "timestamp": "1791400000",
                    "recipient_id": "5491134567890", "errors": [{ "code": 131052 }] },
                  { "id": "wamid.bad", "status": "failed", "timestamp": "1791400000",
                    "recipient_id": "x5491134567890", "errors": [{ "code": 131052 }] }
                ]
              }}]}]
            }
            """;
        var reader = new WhatsAppWebhookReader(new LibPhoneNumberParser(), new FakeLogger<WhatsAppWebhookReader>());

        var batch = reader.Read(Encoding.UTF8.GetBytes(body)).Value;

        Assert.Empty(batch.Messages);
        Assert.Collection(batch.Statuses,
            status =>
            {
                Assert.Equal("+5491134567890", status.RecipientWaId);
                Assert.True(status.IsLostReplyCandidate);
            },
            status =>
            {
                Assert.Equal(131052, status.ErrorCode);
                Assert.Null(status.RecipientWaId);
                Assert.False(status.IsLostReplyCandidate);
            });
    }

    [Fact]
    public void Invalid_phones_and_missing_fields_are_skipped_and_logged_without_raw_phone_numbers()
    {
        const string invalidFrom = "54999999999999999";
        const string invalidTo = "59888888888888888";
        var logger = new FakeLogger<WhatsAppWebhookReader>();
        var reader = new WhatsAppWebhookReader(new LibPhoneNumberParser(), logger);
        var body = JsonSerializer.Serialize(new
        {
            @object = "whatsapp_business_account",
            entry = new[]
            {
                new
                {
                    changes = new object[]
                    {
                        new
                        {
                            field = "messages",
                            value = new
                            {
                                metadata = new { phone_number_id = "pn-invalid" },
                                messages = new object[]
                                {
                                    new { id = "wamid.bad.from", from = invalidFrom, timestamp = "1791400000", type = "text", text = new { body = "Inválido" } },
                                    new { unexpected = true },
                                    new { id = "wamid.ok", from = "541143215678", timestamp = "1791400001", type = "text", text = new { body = "Válido" } },
                                },
                            },
                        },
                        new
                        {
                            field = "smb_message_echoes",
                            value = new
                            {
                                metadata = new { phone_number_id = "pn-invalid" },
                                message_echoes = new object[]
                                {
                                    new { id = "wamid.bad.to", from = "5491100000000", to = invalidTo, timestamp = "1791400002", type = "text", text = new { body = "Eco inválido" } },
                                },
                            },
                        },
                    },
                },
            },
        });

        var result = reader.Read(Encoding.UTF8.GetBytes(body));

        Assert.True(result.IsSuccess);
        Assert.Equal("+541143215678", Assert.Single(result.Value.Messages).Sender);
        Assert.Empty(result.Value.MessageEchoes);
        var records = logger.Collector.GetSnapshot();
        Assert.Equal(3, records.Count(record => record.Level == LogLevel.Warning));
        Assert.All(records, record =>
        {
            Assert.DoesNotContain("541143215678", record.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(invalidFrom, record.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(invalidTo, record.Message, StringComparison.Ordinal);
            if (record.StructuredState is not null)
            {
                Assert.All(record.StructuredState, field =>
                {
                    Assert.DoesNotContain("541143215678", field.Value ?? string.Empty, StringComparison.Ordinal);
                    Assert.DoesNotContain(invalidFrom, field.Value ?? string.Empty, StringComparison.Ordinal);
                    Assert.DoesNotContain(invalidTo, field.Value ?? string.Empty, StringComparison.Ordinal);
                });
            }
        });
    }

    [Fact]
    public void Media_captions_are_cleaned_and_truncated_while_emoji_reactions_are_ignored()
    {
        var logger = new FakeLogger<WhatsAppWebhookReader>();
        var reader = new WhatsAppWebhookReader(new LibPhoneNumberParser(), logger);
        var longCaption = new string('x', WhatsAppTextLimits.MessageText + 50);
        // El tope cae en medio de «👍»: el corte no deja su primera mitad sola.
        var emojiAtLimit = new string('x', WhatsAppTextLimits.MessageText - 1) + "👍";
        var body = JsonSerializer.Serialize(new
        {
            @object = "whatsapp_business_account",
            entry = new[]
            {
                new
                {
                    changes = new object[]
                    {
                        new
                        {
                            field = "messages",
                            value = new
                            {
                                metadata = new { phone_number_id = "pn-media" },
                                messages = new object[]
                                {
                                    new { id = "wamid.img.caption", from = "5491134567890", timestamp = "1791400010", type = "image", image = new { id = "media-1", caption = "  Este es el comprobante\u200B  " } },
                                    new { id = "wamid.doc.caption", from = "5491134567890", timestamp = "1791400011", type = "document", document = new { id = "media-2", caption = longCaption } },
                                    new { id = "wamid.vid.blank", from = "5491134567890", timestamp = "1791400012", type = "video", video = new { id = "media-3", caption = "   " } },
                                    new { id = "wamid.aud.ignored", from = "5491134567890", timestamp = "1791400013", type = "audio", audio = new { id = "media-4", caption = "no aplica" } },
                                    new { id = "wamid.reaction", from = "5491134567890", timestamp = "1791400014", type = "reaction", reaction = new { message_id = "wamid.prev", emoji = "👍" } },
                                    new { id = "wamid.doc.emoji", from = "5491134567890", timestamp = "1791400017", type = "document", document = new { id = "media-6", caption = emojiAtLimit } },
                                },
                            },
                        },
                        new
                        {
                            field = "smb_message_echoes",
                            value = new
                            {
                                metadata = new { phone_number_id = "pn-media" },
                                message_echoes = new object[]
                                {
                                    new { id = "wamid.echo.video", from = "5491100000000", to = "5491134567890", timestamp = "1791400015", type = "video", video = new { id = "media-5", caption = "  Muestra del producto  " } },
                                    new { id = "wamid.echo.reaction", from = "5491100000000", to = "5491134567890", timestamp = "1791400016", type = "reaction", reaction = new { message_id = "wamid.img.caption", emoji = "❤️" } },
                                },
                            },
                        },
                    },
                },
            },
        });

        var result = reader.Read(Encoding.UTF8.GetBytes(body));

        Assert.True(result.IsSuccess);
        Assert.Equal(5, result.Value.Messages.Count);
        Assert.DoesNotContain(result.Value.Messages, message => message.Wamid == "wamid.reaction");
        Assert.Equal(("image", "Este es el comprobante", WhatsAppMessageKind.Unsupported),
            (result.Value.Messages[0].ContentType, result.Value.Messages[0].Text, result.Value.Messages[0].Kind));
        Assert.Equal(("document", WhatsAppTextLimits.MessageText),
            (result.Value.Messages[1].ContentType, result.Value.Messages[1].Text?.Length));
        Assert.Equal(("video", (string?)null), (result.Value.Messages[2].ContentType, result.Value.Messages[2].Text));
        Assert.Equal(("audio", (string?)null), (result.Value.Messages[3].ContentType, result.Value.Messages[3].Text));
        Assert.Equal(new string('x', WhatsAppTextLimits.MessageText - 1), result.Value.Messages[4].Text);
        var echo = Assert.Single(result.Value.MessageEchoes);
        Assert.Equal(("wamid.echo.video", "video", "Muestra del producto"), (echo.Wamid, echo.ContentType, echo.Text));
        Assert.Empty(logger.Collector.GetSnapshot());
    }

    [Fact]
    public void Reads_account_restrictions_reinstatements_and_quality_updates()
    {
        var reader = new WhatsAppWebhookReader(new LibPhoneNumberParser(), new FakeLogger<WhatsAppWebhookReader>());
        var body = JsonSerializer.Serialize(new
        {
            @object = "whatsapp_business_account",
            entry = new[]
            {
                new
                {
                    id = "waba-health-1",
                    changes = new object[]
                    {
                        new { field = "account_update", value = new { @event = "ACCOUNT_RESTRICTION", restriction_info = new[] { new { restriction_type = "RESTRICTED_BIZ_INITIATED_MESSAGING", expiration = "1800000000" } } } },
                        new { field = "account_update", value = new { @event = "DISABLED_UPDATE", ban_info = new { waba_ban_state = "DISABLE" } } },
                        new { field = "account_update", value = new { @event = "DISABLED_UPDATE", ban_info = new { waba_ban_state = "REINSTATE" } } },
                        new { field = "phone_number_quality_update", value = new { display_phone_number = "+54 9 11 5555-1234", @event = "FLAGGED", new_quality_score = "YELLOW" } },
                    },
                },
            },
        });

        var result = reader.Read(Encoding.UTF8.GetBytes(body));

        Assert.True(result.IsSuccess);
        Assert.Equal(3, result.Value.AccountUpdates.Count);
        Assert.Equal((Application.Modules.WhatsApp.Models.WhatsAppWebhookAccountEvent.RestrictionApplied, false, DateTimeOffset.FromUnixTimeSeconds(1800000000).UtcDateTime),
            (result.Value.AccountUpdates[0].Event, result.Value.AccountUpdates[0].IsPermanent, result.Value.AccountUpdates[0].RestrictionUntilUtc));
        Assert.Equal((Application.Modules.WhatsApp.Models.WhatsAppWebhookAccountEvent.RestrictionApplied, true),
            (result.Value.AccountUpdates[1].Event, result.Value.AccountUpdates[1].IsPermanent));
        Assert.Equal(Application.Modules.WhatsApp.Models.WhatsAppWebhookAccountEvent.RestrictionCleared, result.Value.AccountUpdates[2].Event);
        var quality = Assert.Single(result.Value.QualityUpdates);
        Assert.Equal(("waba-health-1", "+54 9 11 5555-1234", WhatsAppQualityRating.Yellow, true),
            (quality.WabaId, quality.DisplayNumber, quality.QualityRating, quality.Flagged));
    }

    [Fact]
    public void Template_status_and_quality_notices_keep_the_entry_time_to_be_ordered()
    {
        // KAN-676: la hora de la entrada viaja con el aviso, así uno viejo que llega tarde no pisa al nuevo.
        var reader = new WhatsAppWebhookReader(new LibPhoneNumberParser(), new FakeLogger<WhatsAppWebhookReader>());
        var body = JsonSerializer.Serialize(new
        {
            @object = "whatsapp_business_account",
            entry = new object[]
            {
                new
                {
                    id = "waba-order-1",
                    time = 1_700_000_300,
                    changes = new object[]
                    {
                        new { field = "message_template_status_update", value = new { @event = "APPROVED", message_template_id = 1234, message_template_name = "promo", message_template_language = "es_AR" } },
                        new { field = "phone_number_quality_update", value = new { display_phone_number = "+54 9 11 5555-1234", @event = "UNFLAGGED", new_quality_score = "GREEN" } },
                    },
                },
                new
                {
                    id = "waba-order-2",
                    changes = new object[]
                    {
                        new { field = "message_template_status_update", value = new { @event = "PAUSED", message_template_id = 5678, message_template_name = "aviso", message_template_language = "es_AR" } },
                    },
                },
            },
        });

        var result = reader.Read(Encoding.UTF8.GetBytes(body));

        Assert.True(result.IsSuccess);
        var at = DateTimeOffset.FromUnixTimeSeconds(1_700_000_300).UtcDateTime;
        Assert.Equal(new DateTime?[] { at, null }, result.Value.TemplateUpdates.Select(update => update.Update.OccurredAtUtc));
        Assert.Equal(at, Assert.Single(result.Value.QualityUpdates).OccurredAtUtc);
    }

    [Fact]
    public void Account_restrictions_count_only_the_types_that_block_templates_take_the_latest_expiration_and_keep_the_entry_time()
    {
        var reader = new WhatsAppWebhookReader(new LibPhoneNumberParser(), new FakeLogger<WhatsAppWebhookReader>());
        static object Restriction(params object[] info) => new { field = "account_update", value = new { @event = "ACCOUNT_RESTRICTION", restriction_info = info } };
        var body = JsonSerializer.Serialize(new
        {
            @object = "whatsapp_business_account",
            entry = new object[]
            {
                new
                {
                    id = "waba-types-1",
                    time = 1_700_000_100,
                    changes = new object[]
                    {
                        // Sumar números o responder no frena las plantillas: no restringe.
                        Restriction(new { restriction_type = "RESTRICTED_ADD_PHONE_NUMBER_ACTION", expiration = "1800000000" }),
                        Restriction(new { restriction_type = "RESTRICTED_CUSTOMER_INITIATED_MESSAGING", expiration = "1800000000" }),
                        // La que cuenta vence en la mayor de sus fechas, aunque venga después de otro tipo.
                        Restriction(new { restriction_type = "RESTRICTED_ADD_PHONE_NUMBER_ACTION", expiration = "1900000000" },
                            new { restriction_type = "RESTRICTED_BIZ_INITIATED_MESSAGING", expiration = "1800000000" },
                            new { restriction_type = "RESTRICTED_BIZ_INITIATED_MESSAGING", expiration = "1850000000" }),
                    },
                },
                new
                {
                    id = "waba-types-2",
                    time = 1_700_000_200,
                    changes = new object[]
                    {
                        // Sin fecha en una que cuenta, permanente.
                        Restriction(new { restriction_type = "RESTRICTED_BIZ_INITIATED_MESSAGING", expiration = "1800000000" },
                            new { restriction_type = "RESTRICTED_BIZ_INITIATED_MESSAGING" }),
                        new { field = "account_update", value = new { @event = "ACCOUNT_REINSTATED" } },
                    },
                },
            },
        });

        var result = reader.Read(Encoding.UTF8.GetBytes(body));

        Assert.True(result.IsSuccess);
        Assert.Equal(3, result.Value.AccountUpdates.Count);
        var at1 = DateTimeOffset.FromUnixTimeSeconds(1_700_000_100).UtcDateTime;
        var at2 = DateTimeOffset.FromUnixTimeSeconds(1_700_000_200).UtcDateTime;
        Assert.Equal(new Application.Modules.WhatsApp.Models.WhatsAppWebhookAccountUpdate("waba-types-1",
            Application.Modules.WhatsApp.Models.WhatsAppWebhookAccountEvent.RestrictionApplied, false,
            DateTimeOffset.FromUnixTimeSeconds(1_850_000_000).UtcDateTime, at1), result.Value.AccountUpdates[0]);
        Assert.Equal(new Application.Modules.WhatsApp.Models.WhatsAppWebhookAccountUpdate("waba-types-2",
            Application.Modules.WhatsApp.Models.WhatsAppWebhookAccountEvent.RestrictionApplied, true, null, at2), result.Value.AccountUpdates[1]);
        Assert.Equal(new Application.Modules.WhatsApp.Models.WhatsAppWebhookAccountUpdate("waba-types-2",
            Application.Modules.WhatsApp.Models.WhatsAppWebhookAccountEvent.RestrictionCleared, OccurredAtUtc: at2), result.Value.AccountUpdates[2]);
    }
}
