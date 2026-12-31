using System.Globalization;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Phones;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;
namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Webhook;
/// <summary>Lee cada número de destino tal como vino; el escritor descarta los que no son un número vigente. Un ítem desconocido no invalida los demás.</summary>
internal sealed partial class WhatsAppWebhookReader(IPhoneNumberParser phones, ILogger<WhatsAppWebhookReader> logger) : IWhatsAppWebhookReader
{
    public Result<WhatsAppWebhookBatch> Read(ReadOnlyMemory<byte> body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            var root = json.RootElement;
            if (Text(root, "object") != "whatsapp_business_account" || !Array(root, "entry", out var entries)) return WhatsAppErrors.InvalidPayload;
            var messages = new List<WhatsAppWebhookMessage>(); var statuses = new List<WhatsAppWebhookStatus>();
            var templates = new List<WhatsAppWebhookTemplate>(); var echoes = new List<WhatsAppWebhookEcho>();
            var accounts = new List<WhatsAppWebhookAccountUpdate>(); var qualities = new List<WhatsAppWebhookQualityUpdate>();
            foreach (var entry in entries.EnumerateArray())
            {
                if (!Array(entry, "changes", out var changes)) continue;
                var wabaId = Text(entry, "id");
                DateTime? entryTimeUtc = TryUnixUtc(entry, "time", out var entryTime) ? entryTime : null;
                foreach (var change in changes.EnumerateArray())
                {
                    var field = Text(change, "field");
                    if (field is "message_template_status_update" or "template_category_update")
                    {
                        if (Template(wabaId, change, entryTimeUtc) is { } template) templates.Add(template);
                        else LogItemSkipped(logger, field, "missing_required_fields");
                        continue;
                    }
                    if (field == "account_update")
                    {
                        if (AccountUpdate(wabaId, change, entryTimeUtc) is { } accountUpdate) accounts.Add(accountUpdate);
                        continue;
                    }
                    if (field == "phone_number_quality_update")
                    {
                        if (QualityUpdate(wabaId, change, entryTimeUtc) is { } qualityUpdate) qualities.Add(qualityUpdate);
                        continue;
                    }
                    // El historial previo a la conexión («history») y otros campos que no se procesan se ignoran (B10).
                    if (field is not ("messages" or "smb_message_echoes") || !Property(change, "value", out var value)
                        || !Property(value, "metadata", out var metadata)
                        || Text(metadata, "phone_number_id") is not { Length: > 0 and <= TextLimits.ShortName } number) continue;
                    if (field == "smb_message_echoes") { ReadEchoes(number, value, echoes); continue; }
                    ReadInboundMessages(number, value, messages);
                    ReadStatuses(number, value, statuses);
                }
            }
            return new WhatsAppWebhookBatch(messages, statuses, templates, echoes, accounts, qualities);
        }
        catch (JsonException) { return WhatsAppErrors.InvalidPayload; }
    }

    private void ReadInboundMessages(string number, JsonElement value, List<WhatsAppWebhookMessage> messages)
    {
        if (!Array(value, "messages", out var inbound)) return;
        var profiles = Profiles(value);
        foreach (var message in inbound.EnumerateArray())
        {
            if (Id(message) is not { } id || !Timestamp(message, out var time) || Text(message, "from") is not { } from)
            {
                LogItemSkipped(logger, "messages", "missing_required_fields");
                continue;
            }
            // Meta ya validó el número y admite líneas fijas con WhatsApp Business: aceptamos cualquier E.164 válido.
            var sender = phones.Parse(null, WhatsAppMetaPhone.Normalize(from), PhoneUsage.Any);
            if (sender.IsFailure)
            {
                LogItemSkipped(logger, "messages", sender.Error.Code);
                continue;
            }
            var type = Text(message, "type");
            if (type == "reaction") continue;
            var kind = type switch { "text" => WhatsAppMessageKind.Text, "interactive" or "button" => WhatsAppMessageKind.Interactive, _ => WhatsAppMessageKind.Unsupported };
            string? text = null; string? reply = null; string? flowResponse = null;
            if (type == "text" && Property(message, "text", out var content)) text = Truncate(Text(content, "body"));
            if (type == "button" && Property(message, "button", out var button)) { reply = Text(button, "payload"); text = Truncate(Text(button, "text")); }
            if (type == "interactive" && Property(message, "interactive", out var interactive))
            {
                if (Property(interactive, "nfm_reply", out var nfmReply)
                    && Text(interactive, "type") is null or "nfm_reply"
                    && Text(nfmReply, "name") is null or "flow")
                {
                    flowResponse = NormalizeFlowResponse(Text(nfmReply, "response_json"));
                }
                else if (Property(interactive, "button_reply", out var choice) || Property(interactive, "list_reply", out choice))
                {
                    reply = Text(choice, "id");
                    // Lo que eligió queda en la conversación con el texto que vio.
                    text = Truncate(Text(choice, "title"));
                }
            }
            if (flowResponse is null) text ??= Caption(message, type);
            // Solo identificadores de respuestas que ofrece el bot; nunca un token recibido.
            reply = BotButtons.IsKnown(reply) || WhatsAppFlowLocationReply.TryParse(reply, out _) ||
                WhatsAppAssistantButtonPayload.TryRead(reply, out _, out _) || WhatsAppDocumentChoicePayload.TryRead(reply, out _, out _) ? reply : null;
            // Se conserva el tipo (D7). Solo los adjuntos admitidos llevan metadatos para descargar después.
            var contentType = kind == WhatsAppMessageKind.Unsupported ? Short(type) : null;
            var point = type == WhatsAppMessage.LocationContentType ? ReadLocation(message) : null;
            messages.Add(new(number, id, sender.Value.Value, kind, text, reply, time, contentType, profiles.GetValueOrDefault(from), flowResponse,
                ReadMedia(message, contentType), point)
            {
                LocationAddress = point is null ? null : ReadLocationAddress(message),
                QuotedWamid = QuotedId(message),
                SharedContact = type == WhatsAppMessage.ContactContentType ? ReadSharedContact(message) : null,
            });
        }
    }

    private static string? QuotedId(JsonElement message) =>
        Property(message, "context", out var context) && context.ValueKind == JsonValueKind.Object ? Id(context) : null;

    private static StructuredRecordLocation? ReadLocation(JsonElement message)
    {
        if (!Property(message, WhatsAppMessage.LocationContentType, out var value)
            || !Property(value, "latitude", out var lat) || lat.ValueKind != JsonValueKind.Number || !lat.TryGetDecimal(out var latitude)
            || !Property(value, "longitude", out var lng) || lng.ValueKind != JsonValueKind.Number || !lng.TryGetDecimal(out var longitude))
            return null;
        return StructuredRecordLocation.Create(latitude, longitude);
    }

    private static string? ReadLocationAddress(JsonElement message)
    {
        if (!Property(message, WhatsAppMessage.LocationContentType, out var location)) return null;
        var address = TextNormalizer.CleanName(Text(location, "address"));
        return address is { Length: <= TextLimits.Description } ? address : null;
    }

    private WhatsAppSharedContact? ReadSharedContact(JsonElement message)
    {
        if (!Array(message, WhatsAppMessage.ContactContentType, out var cards) || cards.GetArrayLength() != 1
            || !Property(cards[0], "name", out var nameData) || !Array(cards[0], "phones", out var numbers)
            || numbers.GetArrayLength() != 1)
            return null;
        var name = TextNormalizer.CleanName(Text(nameData, "formatted_name"));
        if (name is not { Length: <= TextLimits.PersonDisplayName }) return null;
        var number = numbers[0];
        var written = Text(number, "phone");
        var waId = Text(number, "wa_id");
        var reported = ReadSharedPhone(waId, isWaId: true);
        var explicitPhone = ReadSharedPhone(written, isWaId: false);
        if (reported is not null && explicitPhone is not null && reported != explicitPhone) return null;
        return (reported ?? explicitPhone) is { } phone ? new WhatsAppSharedContact(name, phone) : null;
    }

    private string? ReadSharedPhone(string? number, bool isWaId)
    {
        if (number is not { Length: > 0 and <= TextLimits.PhoneNumber }) return null;
        var text = number.Trim();
        if (isWaId ? !text.All(char.IsAsciiDigit) : !text.StartsWith('+')
            || text.Skip(1).Any(character => !char.IsAsciiDigit(character) && character is not (' ' or '-' or '(' or ')' or '.')))
            return null;
        var parsed = phones.Parse(null, isWaId ? WhatsAppMetaPhone.Normalize(text) : text, PhoneUsage.Any);
        return parsed.IsSuccess ? parsed.Value.Value : null;
    }

    /// <summary>
    /// Mensajes enviados desde la app WhatsApp Business del celular en coexistencia (<c>smb_message_echoes</c>, B10):
    /// <c>to</c> es el teléfono del cliente y <c>metadata.phone_number_id</c> identifica el canal conectado.
    /// </summary>
    private void ReadEchoes(string number, JsonElement value, List<WhatsAppWebhookEcho> echoes)
    {
        if (!Array(value, "message_echoes", out var items)) return;
        foreach (var item in items.EnumerateArray())
        {
            if (Id(item) is not { } id || !Timestamp(item, out var time) || Text(item, "to") is not { } to)
            {
                LogItemSkipped(logger, "smb_message_echoes", "missing_required_fields");
                continue;
            }
            var recipient = phones.Parse(null, WhatsAppMetaPhone.Normalize(to), PhoneUsage.Any);
            if (recipient.IsFailure)
            {
                LogItemSkipped(logger, "smb_message_echoes", recipient.Error.Code);
                continue;
            }
            var type = Text(item, "type");
            if (type == "reaction") continue;
            var kind = type == "text" ? WhatsAppMessageKind.Text : WhatsAppMessageKind.Unsupported;
            var text = type == "text" && Property(item, "text", out var content)
                ? Truncate(Text(content, "body"))
                : Caption(item, type);
            var contentType = kind == WhatsAppMessageKind.Unsupported ? Short(type) : null;
            echoes.Add(new(number, id, recipient.Value.Value, kind, text, time, contentType, ReadMedia(item, contentType)));
        }
    }

    private void ReadStatuses(string number, JsonElement value, List<WhatsAppWebhookStatus> statuses)
    {
        if (!Array(value, "statuses", out var delivery)) return;
        foreach (var status in delivery.EnumerateArray())
        {
            WhatsAppMessageStatus? state = Text(status, "status") switch
            { "sent" => WhatsAppMessageStatus.Sent, "delivered" => WhatsAppMessageStatus.Delivered, "read" => WhatsAppMessageStatus.Read, "failed" => WhatsAppMessageStatus.Failed, _ => null };
            if (state is null || Id(status) is not { } id || !Timestamp(status, out var time))
            {
                LogItemSkipped(logger, "statuses", state is null ? "unknown_status" : "missing_required_fields");
                continue;
            }
            string? category = null, pricingType = null; int? error = null;
            if (WhatsAppMetaJson.TryProperty(status, "pricing", out var pricing))
            {
                category = Short(WhatsAppMetaJson.Text(pricing, "category"));
                pricingType = Short(WhatsAppMetaJson.Text(pricing, "type"));
            }
            if (WhatsAppMetaJson.TryArray(status, "errors", out var errors) && errors.GetArrayLength() > 0)
                error = WhatsAppMetaJson.Int32(errors[0], "code");
            string? recipientWaId = null;
            if (state == WhatsAppMessageStatus.Failed && error == WhatsAppWebhookStatus.MediaNotDownloadedError
                && Text(status, "recipient_id") is { Length: > 0 and <= PhoneNumber.MaxLength } recipient
                && (recipient[0] == '+' ? recipient.Skip(1) : recipient).All(char.IsAsciiDigit))
            {
                var parsed = phones.Parse(null, WhatsAppMetaPhone.Normalize(recipient), PhoneUsage.Any);
                if (parsed.IsSuccess) recipientWaId = parsed.Value.Value;
            }
            statuses.Add(new(number, id, state.Value, time, category, pricingType, error, recipientWaId));
        }
    }
    /// <summary>
    /// El estado (message_template_status_update) o la categoría (template_category_update) de una plantilla de la cuenta
    /// de la entrada. El id de Meta llega como número; el motivo, solo como código.
    /// </summary>
    private static WhatsAppWebhookTemplate? Template(string? wabaId, JsonElement change, DateTime? occurredAtUtc)
    {
        if (wabaId is not { Length: > 0 and <= WhatsAppTextLimits.MetaIdentifier } || !Property(change, "value", out var value)
            || Text(value, "message_template_name") is not { Length: > 0 and <= TextLimits.ShortName } name
            || !name.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '_')
            || Text(value, "message_template_language") is not { Length: > 0 and <= TextLimits.ShortCode } language
            || !language.All(character => char.IsAsciiLetter(character) || character is '_' or '-')) return null;
        string? id = null;
        if (Property(value, "message_template_id", out var raw))
            id = raw.ValueKind == JsonValueKind.Number ? raw.GetRawText() : raw.ValueKind == JsonValueKind.String ? raw.GetString() : null;
        if (id is not null && (id.Length > WhatsAppTextLimits.MetaIdentifier || !id.All(char.IsAsciiDigit))) id = null;
        if (Text(change, "field") == "template_category_update")
            return new(wabaId, new WhatsAppMetaTemplate(id, name, language, null, WhatsAppMetaTemplateValues.Category(Text(value, "new_category")), null)
            { OccurredAtUtc = occurredAtUtc });
        var status = Text(value, "event");
        return new(wabaId, new WhatsAppMetaTemplate(id, name, language, WhatsAppMetaTemplateValues.Status(status),
            WhatsAppMetaTemplateValues.Category(Text(value, "message_template_category")), WhatsAppMetaTemplateValues.Reason(Text(value, "reason")),
            WhatsAppMetaTemplateValues.IsDeleted(status))
        { OccurredAtUtc = occurredAtUtc });
    }

    /// <summary>
    /// Una restricción o reactivación de la cuenta, con la hora de su entrada para ordenarla. De <c>ACCOUNT_RESTRICTION</c> cuentan
    /// solo los tipos que frenan lo que «Restringido» bloquea, las plantillas y las difusiones (<see cref="BlocksTemplates"/>);
    /// sin ninguno, el evento no cambia nada.
    /// </summary>
    private static WhatsAppWebhookAccountUpdate? AccountUpdate(string? wabaId, JsonElement change, DateTime? occurredAtUtc)
    {
        if (wabaId is not { Length: > 0 and <= WhatsAppTextLimits.MetaIdentifier } || !Property(change, "value", out var value))
            return null;
        var evt = Text(value, "event")?.Trim().ToUpperInvariant();
        if (evt == "ACCOUNT_RESTRICTION")
            return Restriction(value) is { } restriction
                ? new(wabaId, WhatsAppWebhookAccountEvent.RestrictionApplied, restriction.Permanent, restriction.UntilUtc, occurredAtUtc)
                : null;
        if (evt == "DISABLED_UPDATE")
        {
            var banState = Property(value, "ban_info", out var banInfo)
                ? Text(banInfo, "waba_ban_state")
                : Text(value, "waba_ban_state");
            return banState?.Trim().ToUpperInvariant() switch
            {
                "DISABLE" => new(wabaId, WhatsAppWebhookAccountEvent.RestrictionApplied, IsPermanent: true, OccurredAtUtc: occurredAtUtc),
                "REINSTATE" => new(wabaId, WhatsAppWebhookAccountEvent.RestrictionCleared, OccurredAtUtc: occurredAtUtc),
                _ => null,
            };
        }
        if (evt == "ACCOUNT_REINSTATED")
            return new(wabaId, WhatsAppWebhookAccountEvent.RestrictionCleared, OccurredAtUtc: occurredAtUtc);
        return null;
    }

    /// <summary>
    /// <c>RESTRICTED_BIZ_INITIATED_MESSAGING</c> frena lo que inicia el negocio: cuenta. <c>RESTRICTED_ADD_PHONE_NUMBER_ACTION</c> solo
    /// impide sumar números y no cambia lo que manda uno conectado. <c>RESTRICTED_CUSTOMER_INITIATED_MESSAGING</c> frena las
    /// respuestas, no las plantillas: «Restringido» bloquearía las plantillas y las difusiones, así que tampoco cuenta, y Meta
    /// rechaza esas respuestas con su propio error.
    /// </summary>
    private static bool BlocksTemplates(string? restrictionType) =>
        string.Equals(restrictionType?.Trim(), "RESTRICTED_BIZ_INITIATED_MESSAGING", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// La restricción de los tipos que cuentan, de <c>restriction_info</c> (una lista o, en cargas viejas, un objeto): la mayor
    /// <c>expiration</c>, o permanente si alguno no trae fecha. Null si ninguno cuenta.
    /// </summary>
    private static (bool Permanent, DateTime? UntilUtc)? Restriction(JsonElement value)
    {
        IEnumerable<JsonElement> items = Array(value, "restriction_info", out var list) ? list.EnumerateArray()
            : Property(value, "restriction_info", out var single) && single.ValueKind == JsonValueKind.Object ? [single] : [];
        var counted = false;
        var permanent = false;
        DateTime? untilUtc = null;
        foreach (var item in items.Where(item => item.ValueKind == JsonValueKind.Object && BlocksTemplates(Text(item, "restriction_type"))))
        {
            counted = true;
            if (!TryUnixUtc(item, "expiration", out var expirationUtc)) permanent = true;
            else if (untilUtc is null || expirationUtc > untilUtc) untilUtc = expirationUtc;
        }
        return counted ? (permanent, permanent ? null : untilUtc) : null;
    }

    private static WhatsAppWebhookQualityUpdate? QualityUpdate(string? wabaId, JsonElement change, DateTime? occurredAtUtc)
    {
        if (wabaId is not { Length: > 0 and <= WhatsAppTextLimits.MetaIdentifier } || !Property(change, "value", out var value))
            return null;
        var phoneNumberId = Text(value, "phone_number_id") ?? Text(value, "id");
        var displayNumber = Text(value, "display_phone_number");
        if (string.IsNullOrWhiteSpace(phoneNumberId) && string.IsNullOrWhiteSpace(displayNumber))
            return null;
        var evt = Text(value, "event")?.Trim().ToUpperInvariant();
        bool? flagged = evt switch
        {
            "FLAGGED" => true,
            "UNFLAGGED" => false,
            _ => null,
        };
        var rawRating = Text(value, "new_quality_score") ?? Text(value, "quality_rating")
            ?? (evt is "GREEN" or "YELLOW" or "RED" ? evt : null);
        WhatsAppQualityRating? rating = rawRating is not null && WhatsAppGraphClient.ParseQualityRating(rawRating) is var parsed && parsed != WhatsAppQualityRating.Unknown
            ? parsed : null;
        if (rating is null && flagged is null) return null;
        return new(wabaId, string.IsNullOrWhiteSpace(phoneNumberId) ? null : phoneNumberId.Trim(),
            string.IsNullOrWhiteSpace(displayNumber) ? null : displayNumber.Trim(), rating, flagged, occurredAtUtc);
    }

    private static bool TryUnixUtc(JsonElement element, string property, out DateTime utc)
    {
        utc = default;
        if (!element.TryGetProperty(property, out var raw)) return false;
        long seconds;
        if (raw.ValueKind == JsonValueKind.Number)
        {
            if (!raw.TryGetInt64(out seconds)) return false;
        }
        else if (raw.ValueKind == JsonValueKind.String)
        {
            if (!long.TryParse(raw.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out seconds)) return false;
        }
        else return false;
        if (seconds <= 0 || seconds > DateTimeOffset.MaxValue.ToUnixTimeSeconds()) return false;
        utc = DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime;
        return true;
    }
    /// <summary>
    /// El nombre del perfil de cada remitente (contacts[].profile.name), por su wa_id, limpio como un nombre de persona; uno
    /// vacío o más largo que el nombre de un contacto no se toma (C14 de la E12).
    /// </summary>
    private static Dictionary<string, string> Profiles(JsonElement value)
    {
        var profiles = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!Array(value, "contacts", out var contacts)) return profiles;
        foreach (var contact in contacts.EnumerateArray())
            if (Text(contact, "wa_id") is { Length: > 0 } waId && Property(contact, "profile", out var profile)
                && TextNormalizer.CleanName(Text(profile, "name")) is { Length: <= TextLimits.PersonDisplayName } name)
                profiles[waId] = name;
        return profiles;
    }
    /// <summary>El texto que acompaña a una imagen, un video o un documento, limpio como texto libre y acotado al tope del mensaje.</summary>
    private static string? Caption(JsonElement element, string? type) =>
        type is "image" or "video" or "document" && Property(element, type, out var media)
            ? Truncate(TextNormalizer.Clean(Text(media, "caption")))
            : null;
    /// <summary>Al tope del mensaje, sin partir un emoji en dos mitades.</summary>
    private static string? Truncate(string? value) => TextNormalizer.Truncate(value, WhatsAppTextLimits.MessageText);
    /// <summary>Solo claves técnicas cortas de Meta (por ejemplo «service», «regular»), nunca texto libre.</summary>
    private static WhatsAppWebhookMedia? ReadMedia(JsonElement message, string? type)
    {
        var field = type == "voice" ? "audio" : type;
        if (field is not ("image" or "audio" or "video" or "document") || !Property(message, field, out var item)
            || WhatsAppMetaJson.NumericIdentifier(item) is not { } id)
            return null;

        var mime = Text(item, "mime_type");
        var sha256 = Text(item, "sha256");
        var name = Text(item, "filename");
        return new(id, mime?.Length <= TextLimits.FileMediaType ? mime : null,
            sha256?.Length <= TextLimits.FileSha256 ? sha256 : null,
            name?.Length <= TextLimits.FileDownloadName ? name : null);
    }

    private static string? Short(string? value) => value is { Length: > 0 and <= 40 } && value.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') ? value : null;
    private static string? Id(JsonElement element)
    {
        var id = Text(element, "id");
        return id is { Length: > 0 and <= TextLimits.Description } && !id.Any(char.IsWhiteSpace) ? id : null;
    }
    private static bool Timestamp(JsonElement element, out DateTime time)
    {
        time = default;
        if (!long.TryParse(Text(element, "timestamp"), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            || seconds > DateTimeOffset.MaxValue.ToUnixTimeSeconds()) return false;
        time = DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime;
        return true;
    }
    private static bool Array(JsonElement element, string name, out JsonElement value) =>
        WhatsAppMetaJson.TryArray(element, name, out value);
    private static string? Text(JsonElement element, string name) => WhatsAppMetaJson.Text(element, name);
    private static bool Property(JsonElement element, string name, out JsonElement value) =>
        WhatsAppMetaJson.TryProperty(element, name, out value);

    /// <summary>
    /// Acota el <c>response_json</c> al mayor presupuesto del verificador antes de cifrarlo. Si lo supera, conserva solo el
    /// <c>flow_token</c> con una marca de exceso para que el procesador rechace la sesión de forma visible con <c>ResponseTooLarge</c>.
    /// </summary>
    private static string NormalizeFlowResponse(string? rawResponse)
    {
        var raw = string.IsNullOrEmpty(rawResponse) ? "{}" : rawResponse;
        if (Encoding.UTF8.GetByteCount(raw) <= WhatsAppFlowLimits.MaxResponseBytesWithFiles)
        {
            return raw;
        }

        try
        {
            using var doc = JsonDocument.Parse(raw, new JsonDocumentOptions { MaxDepth = 8 });
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("flow_token", out var tokProp)
                && tokProp.ValueKind == JsonValueKind.String
                && tokProp.GetString()?.Trim() is { Length: > 0 and <= WhatsAppFlowLimits.FlowTokenMaxLength } token)
            {
                return JsonSerializer.Serialize(new OversizeFlowEnvelope(true, token));
            }
        }
        catch (JsonException)
        {
            // Se conserva solo la marca de exceso para registrarla sin descartar el mensaje en silencio.
        }

        return "{\"__oversize\":true}";
    }

    private sealed record OversizeFlowEnvelope(
        [property: System.Text.Json.Serialization.JsonPropertyName("__oversize")] bool Oversize,
        [property: System.Text.Json.Serialization.JsonPropertyName("flow_token")] string FlowToken);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Skipped a WhatsApp webhook item from {Field} because {Reason}.")]
    private static partial void LogItemSkipped(ILogger logger, string field, string reason);
}
