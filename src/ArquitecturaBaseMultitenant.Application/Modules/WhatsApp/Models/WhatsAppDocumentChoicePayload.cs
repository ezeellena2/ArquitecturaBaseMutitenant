using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

public static class WhatsAppDocumentChoicePayload
{
    private const string Prefix = "document:";

    internal static string Create(Guid documentId, int position) =>
        string.Create(CultureInfo.InvariantCulture, $"{Prefix}{documentId:N}:{position}");

    public static bool TryRead(string? value, out Guid documentId, out int position)
    {
        documentId = default;
        position = default;
        return value is not null && value.Length == Prefix.Length + 34 && value.StartsWith(Prefix, StringComparison.Ordinal)
            && value[Prefix.Length + 32] == ':' && Guid.TryParseExact(value.AsSpan(Prefix.Length, 32), "N", out documentId)
            && documentId != Guid.Empty && int.TryParse(value.AsSpan(Prefix.Length + 33), NumberStyles.None,
                CultureInfo.InvariantCulture, out position) && position is >= 0 and <= StructuredDocumentMessage.MaxChoices;
    }
}
