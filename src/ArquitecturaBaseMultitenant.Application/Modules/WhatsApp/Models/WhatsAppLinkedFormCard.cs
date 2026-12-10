using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>
/// Sobre serializado dentro de <c>WhatsAppLinkedMessage.FormCard</c> (E14, T16 y ADR 0065): ata el contenido cifrado de la copia
/// vinculada al identificador propio de su fila para que un cifrado copiado a otra fila se lea vacío.
/// </summary>
public static class WhatsAppLinkedFormCard
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public static string Serialize(Guid linkedMessageId, WhatsAppChatMessageFormResponse card)
    {
        ArgumentNullException.ThrowIfNull(card);
        return JsonSerializer.Serialize(new Envelope(linkedMessageId, card.WithoutFiles()), JsonOptions);
    }

    public static WhatsAppChatMessageFormResponse? TryDeserialize(Guid expectedLinkedMessageId, string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            var envelope = JsonSerializer.Deserialize<Envelope>(json, JsonOptions);
            return envelope is not null && envelope.LinkedMessageId == expectedLinkedMessageId
                ? envelope.Card
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record Envelope(Guid LinkedMessageId, WhatsAppChatMessageFormResponse Card)
    {
        public override string ToString() => nameof(Envelope);
    }
}
