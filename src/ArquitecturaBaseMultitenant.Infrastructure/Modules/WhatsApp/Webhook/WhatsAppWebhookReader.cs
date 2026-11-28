using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Phones;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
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
            foreach (var entry in entries.EnumerateArray())
            {
                if (!Array(entry, "changes", out var changes)) continue;
                foreach (var change in changes.EnumerateArray())
                {
                    var field = Text(change, "field");
                    if (field is "message_template_status_update" or "template_category_update")
                    {
                        if (Template(Text(entry, "id"), change) is { } template) templates.Add(template);
                        else LogItemSkipped(logger, field, "missing_required_fields");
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
            return new WhatsAppWebhookBatch(messages, statuses, templates, echoes);
        }
        catch (JsonException) { return WhatsAppErrors.InvalidPayload; }
    }

    /// <summary>
    /// Primero como celular, para que un celular argentino que Meta manda sin el 9 se complete a +549;
    /// si no es celular (un fijo), se acepta igual como cualquier E.164 válido.
    /// </summary>
    private Result<PhoneNumber> ParsePhone(string raw)
    {
        var number = raw.StartsWith('+') ? raw : "+" + raw;
        var mobile = phones.Parse(null, number, PhoneUsage.Mobile);
        return mobile.IsFailure && mobile.Error.Code == PhoneErrors.NotMobileCode
            ? phones.Parse(null, number, PhoneUsage.Any)
            : mobile;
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
            var sender = ParsePhone(from);
            if (sender.IsFailure)
            {
                LogItemSkipped(logger, "messages", sender.Error.Code);
                continue;
            }
            var type = Text(message, "type");
            var kind = type switch { "text" => WhatsAppMessageKind.Text, "interactive" or "button" => WhatsAppMessageKind.Interactive, _ => WhatsAppMessageKind.Unsupported };
            string? text = null; string? reply = null;
            if (type == "text" && Property(message, "text", out var content)) text = Text(content, "body");
            if (type == "button" && Property(message, "button", out var button)) { reply = Text(button, "payload"); text = Text(button, "text"); }
            if (type == "interactive" && Property(message, "interactive", out var interactive)
                && (Property(interactive, "button_reply", out var choice) || Property(interactive, "list_reply", out choice)))
            {
                reply = Text(choice, "id");
                // Lo que eligió queda en la conversación con el texto que vio.
                text = Text(choice, "title");
            }
            // Solo identificadores de respuestas que ofrece el bot; nunca un token recibido.
            reply = BotButtons.IsKnown(reply) ? reply : null;
            // Lo que no es texto ni respuesta se informa por su tipo, sin el archivo (D7 de la E11).
            var contentType = kind == WhatsAppMessageKind.Unsupported ? Short(type) : null;
            messages.Add(new(number, id, sender.Value.Value, kind, text, reply, time, contentType, profiles.GetValueOrDefault(from)));
        }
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
            var recipient = ParsePhone(to);
            if (recipient.IsFailure)
            {
                LogItemSkipped(logger, "smb_message_echoes", recipient.Error.Code);
                continue;
            }
            var type = Text(item, "type");
            var kind = type == "text" ? WhatsAppMessageKind.Text : WhatsAppMessageKind.Unsupported;
            string? text = null;
            if (type == "text" && Property(item, "text", out var content))
            {
                text = Text(content, "body");
                if (text?.Length > WhatsAppTextLimits.MessageText) text = text[..WhatsAppTextLimits.MessageText];
            }
            // Un archivo entra como hoy entra uno del cliente: el tipo, sin descarga hasta la E18.
            var contentType = kind == WhatsAppMessageKind.Unsupported ? Short(type) : null;
            echoes.Add(new(number, id, recipient.Value.Value, kind, text, time, contentType));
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
            if (Property(status, "pricing", out var pricing)) { category = Short(Text(pricing, "category")); pricingType = Short(Text(pricing, "type")); }
            if (Array(status, "errors", out var errors) && errors.GetArrayLength() > 0 && Property(errors[0], "code", out var code)
                && code.ValueKind == JsonValueKind.Number && code.TryGetInt32(out var errorCode)) error = errorCode;
            statuses.Add(new(number, id, state.Value, time, category, pricingType, error));
        }
    }
    /// <summary>
    /// El estado (message_template_status_update) o la categoría (template_category_update) de una plantilla de la cuenta
    /// de la entrada. El id de Meta llega como número; el motivo, solo como código.
    /// </summary>
    private static WhatsAppWebhookTemplate? Template(string? wabaId, JsonElement change)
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
            return new(wabaId, new WhatsAppMetaTemplate(id, name, language, null, WhatsAppMetaTemplateValues.Category(Text(value, "new_category")), null));
        var status = Text(value, "event");
        return new(wabaId, new WhatsAppMetaTemplate(id, name, language, WhatsAppMetaTemplateValues.Status(status),
            WhatsAppMetaTemplateValues.Category(Text(value, "message_template_category")), WhatsAppMetaTemplateValues.Reason(Text(value, "reason")),
            WhatsAppMetaTemplateValues.IsDeleted(status)));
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
    /// <summary>Solo claves técnicas cortas de Meta (por ejemplo «service», «regular»), nunca texto libre.</summary>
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
        Property(element, name, out value) && value.ValueKind == JsonValueKind.Array;
    private static string? Text(JsonElement element, string name)
    {
        if (!Property(element, name, out var value) || value.ValueKind != JsonValueKind.String) return null;
        try { return value.GetString(); } catch (InvalidOperationException) { return null; }
    }
    private static bool Property(JsonElement element, string name, out JsonElement value)
    {
        value = default;
        if (element.ValueKind != JsonValueKind.Object) return false;
        try { return element.TryGetProperty(name, out value); }
        catch (InvalidOperationException)
        {
            var found = false;
            foreach (var property in element.EnumerateObject())
                try { if (property.NameEquals(name)) { value = property.Value; found = true; } } catch (InvalidOperationException) { }
            return found;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Skipped a WhatsApp webhook item from {Field} because {Reason}.")]
    private static partial void LogItemSkipped(ILogger logger, string field, string reason);
}
