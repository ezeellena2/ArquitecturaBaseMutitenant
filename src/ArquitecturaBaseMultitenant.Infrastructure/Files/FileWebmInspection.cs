using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Infrastructure.Files;

/// <summary>Comprueba el identificador WebM dentro de la cabecera EBML sin interpretar los medios.</summary>
internal static class FileWebmInspection
{
    private const int MaximumHeaderBytes = 4096;

    internal static bool Recognizes(ReadOnlySpan<byte> header) => header.StartsWith(new byte[] { 0x1a, 0x45, 0xdf, 0xa3 });

    internal static FileContentInspection? Inspect(Stream input)
    {
        input.Position = 4;
        if (!TryReadNumber(input, removeMarker: true, 8, out var headerSize)
            || headerSize == 0 || headerSize > MaximumHeaderBytes || headerSize > input.Length - input.Position)
            return null;

        Span<byte> documentType = stackalloc byte[4];
        var end = input.Position + headerSize;
        while (input.Position < end)
        {
            if (!TryReadNumber(input, removeMarker: false, 4, out var id)
                || !TryReadNumber(input, removeMarker: true, 8, out var length)
                || length > end - input.Position)
                return null;

            if (id == 0x4282)
            {
                if (length != documentType.Length) return null;
                input.ReadExactly(documentType);
                return documentType.SequenceEqual("webm"u8) ? new FileContentInspection(FileMediaTypes.AudioWebm) : null;
            }

            input.Position += length;
        }
        return null;
    }

    private static bool TryReadNumber(Stream input, bool removeMarker, int maxBytes, out long value)
    {
        value = 0;
        var first = input.ReadByte();
        if (first <= 0) return false;
        var marker = 0x80;
        var bytes = 1;
        while ((first & marker) == 0)
        {
            marker >>= 1;
            bytes++;
        }
        if (bytes > maxBytes) return false;

        value = removeMarker ? first & (marker - 1) : first;
        for (var index = 1; index < bytes; index++)
        {
            var part = input.ReadByte();
            if (part < 0) return false;
            value = value << 8 | (uint)part;
        }
        return !removeMarker || value != (1L << (bytes * 7)) - 1;
    }
}
