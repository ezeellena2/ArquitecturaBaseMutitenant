using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal static partial class WhatsAppFlowReplyVerifier
{
    private const int MediaIdMaxLength = 128;
    private const int FileNameMaxLength = 255;

    private static WhatsAppFlowReplyVerification? VerifyFileField(WhatsAppFlowFieldEntry entry, JsonElement? rawValue,
        List<WhatsAppFlowFileReference> files, bool hasRetainedDocument)
    {
        var minimum = entry.MinFiles!.Value;
        if (hasRetainedDocument)
        {
            var omitted = rawValue is null || rawValue.Value.ValueKind == JsonValueKind.Null
                || rawValue.Value.ValueKind == JsonValueKind.Array && rawValue.Value.GetArrayLength() == 0;
            return minimum <= 1 && omitted ? null : FailField(StructuredAnswerRules.FileRejectedCode, entry);
        }
        if (rawValue is null)
            return minimum == 0 ? null : FailField(StructuredAnswerRules.FileRejectedCode, entry);

        var array = rawValue.Value;
        if (array.ValueKind != JsonValueKind.Array || array.GetArrayLength() < minimum || array.GetArrayLength() > entry.MaxFiles)
            return FailField(StructuredAnswerRules.FileRejectedCode, entry);

        var allowedTypes = entry.Type == StructuredQuestionType.Photo
            ? StructuredAnswerRules.PhotoMediaTypes : StructuredAnswerRules.DocumentMediaTypes;
        var position = 0;
        foreach (var descriptor in array.EnumerateArray())
        {
            if (descriptor.ValueKind != JsonValueKind.Object
                || ReadMediaId(descriptor) is not { } id
                || ReadDescriptorText(descriptor, "file_name") is not { Length: > 0 and <= FileNameMaxLength } name
                || ReadDescriptorText(descriptor, "mime_type") is not { Length: > 0 and <= TextLimits.FileMediaType } declaredType
                || ReadDescriptorText(descriptor, "sha256") is not { } hash || FileSha256.Decode(hash) is not { } digest)
            {
                return FailField(StructuredAnswerRules.FileRejectedCode, entry);
            }

            var mediaType = allowedTypes.FirstOrDefault(type => string.Equals(type, declaredType, StringComparison.OrdinalIgnoreCase));
            if (mediaType is null) return FailField(StructuredAnswerRules.FileRejectedCode, entry);
            files.Add(new WhatsAppFlowFileReference(entry.FieldId, entry.Label, position++, entry.Type,
                id, name, mediaType, Convert.ToHexStringLower(digest)));
        }

        return null;
    }

    private static string? ReadMediaId(JsonElement descriptor)
    {
        if (!descriptor.TryGetProperty("id", out var id)) return null;
        var value = id.ValueKind switch
        {
            JsonValueKind.String => id.GetString(),
            JsonValueKind.Number => id.GetRawText(),
            _ => null,
        };
        return value is { Length: > 0 and <= MediaIdMaxLength } && value.All(char.IsAsciiDigit) ? value : null;
    }

    private static string? ReadDescriptorText(JsonElement descriptor, string name) =>
        descriptor.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
