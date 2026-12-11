using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>El Flow completo, cifrado y diferido hasta que se resuelva el pedido.</summary>
internal sealed record WhatsAppWaitingLocation(Guid FieldId, bool Required, WhatsAppOutboundMessage Outbound)
{
    public override string ToString() => nameof(WhatsAppWaitingLocation);
}

internal sealed record WhatsAppCapturedLocation(Guid FieldId, StructuredRecordLocation Point)
{
    public override string ToString() => nameof(WhatsAppCapturedLocation);
}

internal static class WhatsAppFlowLocationPayload
{
    public static T? Read<T>(string? json) where T : class
    {
        try { return json is null ? null : JsonSerializer.Deserialize<T>(json, JsonSerializerOptions.Web); }
        catch (JsonException) { return null; }
    }

    public static string Write<T>(T value) => JsonSerializer.Serialize(value, JsonSerializerOptions.Web);
}
