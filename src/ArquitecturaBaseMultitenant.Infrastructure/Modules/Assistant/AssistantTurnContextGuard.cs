using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using Microsoft.Extensions.AI;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;

/// <summary>
/// Lo más que puede cobrar el proveedor por un pedido, calculado en memoria antes de cada llamada: cuenta un token por byte de lo que
/// viaja, y ninguno ocupa menos. Es una cota a propósito y no una estimación, porque de su tope sale lo que se reserva por consulta.
/// </summary>
internal static partial class AssistantTurnContextGuard
{
    // Sin sangría, como viaja: contarla casi duplicaba el peso de las herramientas.
    private static readonly JsonSerializerOptions Sent = new(AIJsonUtilities.DefaultOptions) { WriteIndented = false };

    // Lo que suma el proveedor por cada herramienta, además de su nombre, su descripción y su esquema.
    private const long ToolFrameTokens = 64;

    // Lo que ocupa de más cada campo con topes y cada objeto abierto cuando el adaptador los reescribe.
    private const long MovedLimitsBytes = 20;
    private const long ClosedObjectBytes = 32;

    internal static bool Fits(IReadOnlyList<ChatMessage> messages, IReadOnlyList<AITool> tools, AssistantChatBinding binding) =>
        Tokens(messages, tools, binding) <= AssistantTechnicalLimits.MaxInputTokens;

    /// <summary>Lo más que pesa ese pedido; null si algo no se puede medir. Al pasar el tope deja de sumar.</summary>
    internal static long? Tokens(IReadOnlyList<ChatMessage> messages, IReadOnlyList<AITool> tools, AssistantChatBinding binding)
    {
        try
        {
            // Extra framing covers the provider envelope.
            var bytes = 1024 + Bytes(new
            {
                binding.ProviderModelId,
                binding.Effort,
                MaxOutputTokens = AssistantTechnicalLimits.MaxOutputTokens,
            });
            var payloadBytes = bytes;
            foreach (var message in messages)
            {
                if (!TryAccountMessage(message, ref bytes, ref payloadBytes)) return null;
                if (bytes > AssistantTechnicalLimits.MaxInputTokens) return bytes;
            }
            foreach (var tool in tools)
            {
                if (tool is not AIFunctionDeclaration function) return null;
                bytes += ToolFrameTokens + RewrittenBytes(function.JsonSchema) + Bytes(new
                {
                    function.Name,
                    function.Description,
                    function.JsonSchema,
                    function.ReturnJsonSchema,
                    function.AdditionalProperties,
                });
                if (bytes > AssistantTechnicalLimits.MaxInputTokens) return bytes;
            }
            return bytes;
        }
        catch (JsonException) { return null; }
        catch (InvalidDataException) { return null; }
        catch (NotSupportedException) { return null; }
    }

    /// <summary>Lo más que suma ese mensaje, sin el resto del pedido; null si algo no se puede medir.</summary>
    internal static long? Tokens(ChatMessage message)
    {
        long bytes = 0, payloadBytes = 0;
        return TryAccountMessage(message, ref bytes, ref payloadBytes) ? bytes : null;
    }

    /// <summary>
    /// UTF8 bytes overbound textual tokens, including opaque reasoning, function arguments, names, call IDs, result values and metadata.
    /// Un texto o un resultado cuentan lo que dicen: sus comillas viajan escapadas, pero el proveedor cobra el texto ya leído.
    /// </summary>
    private static bool TryAccountMessage(ChatMessage message, ref long bytes, ref long payloadBytes)
    {
        if (message.Contents.Any(content => content is not (TextContent or TextReasoningContent or FunctionCallContent or FunctionResultContent or DataContent)))
            return false;
        var textOnly = new ChatMessage(message.Role, message.Contents.Where(content => content is not DataContent).ToList())
        { AuthorName = message.AuthorName, AdditionalProperties = message.AdditionalProperties };
        var sent = 64 + Bytes(textOnly);
        payloadBytes += sent;
        bytes += sent - textOnly.Contents.Sum(content => content switch
        {
            TextContent text => EscapeBytes(text.Text),
            FunctionResultContent { Result: string result } => EscapeBytes(result),
            _ => 0,
        });
        foreach (var content in message.Contents.OfType<DataContent>())
        {
            if (content.Data.Length == 0 || content.Data.Length > AssistantTechnicalLimits.MaxAttachmentBytes) return false;
            payloadBytes += 256 + ((content.Data.Length + 2L) / 3L * 4L);
            if (payloadBytes > AssistantTechnicalLimits.MaxProviderPayloadBytes) return false;
            if (Domain.Common.FileMediaTypes.Images.Contains(content.MediaType)) bytes += ImageTokens(content.Data.Span, content.MediaType);
            else if (content.MediaType != Domain.Common.FileMediaTypes.Pdf || !TryAccountPdf(content.Data, ref bytes)) return false;
        }
        return true;
    }

    /// <summary>
    /// Lo que crece un esquema al salir: el adaptador pasa los topes de cada campo (<c>maxLength</c>, <c>minimum</c>) a su descripción, y a
    /// cada objeto que no dice <c>additionalProperties</c> se lo agrega.
    /// </summary>
    private static long RewrittenBytes(JsonElement schema)
    {
        if (schema.ValueKind == JsonValueKind.Array) return schema.EnumerateArray().Sum(RewrittenBytes);
        if (schema.ValueKind != JsonValueKind.Object) return 0;
        var keywords = schema.EnumerateObject().Select(field => field.Name).ToHashSet(StringComparer.Ordinal);
        var limited = keywords.Any(name => name.StartsWith("max", StringComparison.Ordinal) || name.StartsWith("min", StringComparison.Ordinal));
        var open = keywords.Contains("properties") && !keywords.Contains("additionalProperties");
        return (limited ? MovedLimitsBytes : 0) + (open ? ClosedObjectBytes : 0)
            + schema.EnumerateObject().Sum(field => RewrittenBytes(field.Value));
    }

    private static long Bytes<T>(T value) => JsonSerializer.SerializeToUtf8Bytes(value, Sent).LongLength;

    // Sin las dos comillas que lo encierran.
    private static long EscapeBytes(string text) => Bytes(text) - 2 - Encoding.UTF8.GetByteCount(text);

    // The most one image may count, whatever its size: above the documented high-resolution maximum (about 4784 tokens).
    internal const long MaxImageTokens = 8192;
    // Block framing and any provider minimum for a very small image.
    internal const long ImageFrameTokens = 1024;
    // Providers count about one visual token per 28x28 px patch (or per 750 px²) and never upscale: a 27 px patch overbounds both.
    private const long ImagePatchPixels = 27;

    /// <summary>
    /// Visual bound of one image from its real dimensions, read from its header: one token per 27x27 px patch plus the framing,
    /// never above <see cref="MaxImageTokens"/>. An image whose size cannot be read counts the maximum.
    /// </summary>
    internal static long ImageTokens(ReadOnlySpan<byte> data, string? mediaType)
    {
        long width = 0, height = 0;
        var read = mediaType switch
        {
            Domain.Common.FileMediaTypes.Png => TryReadPngSize(data, out width, out height),
            Domain.Common.FileMediaTypes.Jpeg => TryReadJpegSize(data, out width, out height),
            Domain.Common.FileMediaTypes.Webp => TryReadWebpSize(data, out width, out height),
            _ => false,
        };
        if (!read || width <= 0 || height <= 0) return MaxImageTokens;
        var patches = (width + ImagePatchPixels - 1) / ImagePatchPixels * ((height + ImagePatchPixels - 1) / ImagePatchPixels);
        return Math.Min(MaxImageTokens, ImageFrameTokens + patches);
    }

    // PNG: the IHDR chunk always comes first, with width and height as big-endian 32-bit values.
    private static bool TryReadPngSize(ReadOnlySpan<byte> data, out long width, out long height)
    {
        width = height = 0;
        if (data.Length < 24 || !Domain.Common.FileSignaturePolicy.Matches(Domain.Common.FileMediaTypes.Png, data)
            || !data[12..16].SequenceEqual("IHDR"u8)) return false;
        width = BinaryPrimitives.ReadUInt32BigEndian(data[16..20]);
        height = BinaryPrimitives.ReadUInt32BigEndian(data[20..24]);
        return true;
    }

    // JPEG: walks the segments up to the first start-of-frame marker (SOF0-SOF15 except DHT, JPG and DAC); none before the scan
    // means the size cannot be read.
    private static bool TryReadJpegSize(ReadOnlySpan<byte> data, out long width, out long height)
    {
        width = height = 0;
        var position = 2;
        while (position + 4 <= data.Length && data[0] == 0xff && data[1] == 0xd8)
        {
            if (data[position] != 0xff) return false;
            var marker = data[position + 1];
            if (marker == 0xff) { position++; continue; }
            if (marker is 0x01 or (>= 0xd0 and <= 0xd8)) { position += 2; continue; }
            if (marker is 0xd9 or 0xda) return false;
            if (marker is >= 0xc0 and <= 0xcf and not (0xc4 or 0xc8 or 0xcc))
            {
                if (position + 9 > data.Length) return false;
                height = BinaryPrimitives.ReadUInt16BigEndian(data[(position + 5)..]);
                width = BinaryPrimitives.ReadUInt16BigEndian(data[(position + 7)..]);
                return true;
            }
            var length = BinaryPrimitives.ReadUInt16BigEndian(data[(position + 2)..]);
            if (length < 2) return false;
            position += 2 + length;
        }
        return false;
    }

    // WebP: the first chunk is VP8 (lossy), VP8L (lossless) or VP8X (extended), each with its own size layout.
    private static bool TryReadWebpSize(ReadOnlySpan<byte> data, out long width, out long height)
    {
        width = height = 0;
        if (data.Length < 30 || !Domain.Common.FileSignaturePolicy.Matches(Domain.Common.FileMediaTypes.Webp, data)) return false;
        var chunk = data[12..16];
        if (chunk.SequenceEqual("VP8 "u8))
        {
            if (data[23] != 0x9d || data[24] != 0x01 || data[25] != 0x2a) return false;
            width = BinaryPrimitives.ReadUInt16LittleEndian(data[26..28]) & 0x3fff;
            height = BinaryPrimitives.ReadUInt16LittleEndian(data[28..30]) & 0x3fff;
            return true;
        }
        if (chunk.SequenceEqual("VP8L"u8))
        {
            if (data[20] != 0x2f) return false;
            var bits = BinaryPrimitives.ReadUInt32LittleEndian(data[21..25]);
            width = (bits & 0x3fff) + 1;
            height = ((bits >> 14) & 0x3fff) + 1;
            return true;
        }
        if (!chunk.SequenceEqual("VP8X"u8)) return false;
        width = 1 + (data[24] | (data[25] << 8) | (data[26] << 16));
        height = 1 + (data[27] | (data[28] << 8) | (data[29] << 16));
        return true;
    }
}
