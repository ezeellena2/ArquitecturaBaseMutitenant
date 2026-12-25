using System.Text.Json;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>Error numérico leído de una respuesta de Meta (<c>error.code</c> y <c>error.error_subcode</c>); nunca conserva el mensaje.</summary>
internal readonly record struct WhatsAppMetaError(bool HasErrorObject, int? Code, string? CodeText, int? Subcode);

/// <summary>
/// Lectura segura de respuestas y webhooks JSON de la Graph API de Meta: evita excepciones por tipos inesperados o propiedades
/// duplicadas/escapadas y nunca expone mensajes libres de Meta.
/// </summary>
internal static class WhatsAppMetaJson
{
    public static bool TryProperty(JsonElement element, string name, out JsonElement value)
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

    public static bool TryArray(JsonElement element, string name, out JsonElement value) =>
        TryProperty(element, name, out value) && value.ValueKind == JsonValueKind.Array;

    public static string? Text(JsonElement element, string name)
    {
        if (!TryProperty(element, name, out var value) || value.ValueKind != JsonValueKind.String) return null;
        try { return value.GetString(); } catch (InvalidOperationException) { return null; }
    }

    public static int? Int32(JsonElement element, string name) =>
        TryProperty(element, name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var parsed)
            ? parsed : null;

    public static bool IsNumericIdentifier(string? value) =>
        value is { Length: > 0 and <= WhatsAppTextLimits.MetaIdentifier } && value.All(char.IsAsciiDigit);

    public static string? NumericIdentifier(JsonElement element)
    {
        if (!TryProperty(element, "id", out var value)) return null;
        var id = value.ValueKind == JsonValueKind.Number ? value.GetRawText() : Text(element, "id");
        return IsNumericIdentifier(id) ? id : null;
    }

    /// <summary>
    /// El cursor de la página que sigue en un listado de Meta, o <c>null</c> si esta es la última. Devuelve <c>false</c> si la respuesta
    /// anuncia otra página y no deja pedirla: el listado queda incompleto.
    /// </summary>
    public static bool TryNextCursor(JsonElement root, out string? after)
    {
        after = null;
        if (!TryProperty(root, "paging", out var paging)) return true;
        if (paging.ValueKind != JsonValueKind.Object) return false;
        if (!TryProperty(paging, "next", out _)) return true;
        after = TryProperty(paging, "cursors", out var cursors) ? Text(cursors, "after") : null;
        return !string.IsNullOrWhiteSpace(after);
    }

    /// <summary>
    /// Extrae solo <c>error.code</c> y <c>error.error_subcode</c> de una respuesta de error de Meta, conservando el texto crudo
    /// del número para no formatear enteros a mano.
    /// </summary>
    public static WhatsAppMetaError ReadError(JsonElement root)
    {
        if (!TryProperty(root, "error", out var error) || error.ValueKind != JsonValueKind.Object)
            return default;

        int? code = null;
        string? codeText = null;
        if (TryProperty(error, "code", out var rawCode) && rawCode.ValueKind == JsonValueKind.Number && rawCode.TryGetInt32(out var parsed))
        {
            code = parsed;
            codeText = rawCode.GetRawText();
        }

        return new WhatsAppMetaError(HasErrorObject: true, code, codeText, Int32(error, "error_subcode"));
    }
}
