using System.Buffers.Binary;
using ArquitecturaBaseMultitenant.Domain.Common;
using SkiaSharp;

namespace ArquitecturaBaseMultitenant.Infrastructure.Files;

/// <summary>
/// Lee para qué lado va un PNG, porque Skia informa siempre que va derecho. Como en un navegador, vale la primera anotación (eXIf) que
/// viene antes de los píxeles. Si no se entiende, la imagen queda como vino.
/// </summary>
internal static class PngOrientation
{
    private const int MaximumChunks = 1_024;
    private const int MaximumExifLength = 64 * 1024;
    private const int ChecksumLength = 4;
    private const int EntryLength = 12;
    private const ushort OrientationTag = 0x0112;
    private const ushort ShortType = 3;

    internal static SKEncodedOrigin Read(Stream content)
    {
        content.Position = 0;
        Span<byte> header = stackalloc byte[8];
        if (!TryRead(content, header) || !FileSignaturePolicy.Matches(FileMediaTypes.Png, header)) return SKEncodedOrigin.TopLeft;

        for (var chunk = 0; chunk < MaximumChunks && TryRead(content, header); chunk++)
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian(header);
            var type = header[4..];
            if (type.SequenceEqual("IDAT"u8) || length > content.Length - content.Position) break;
            if (type.SequenceEqual("eXIf"u8))
            {
                if (length > MaximumExifLength) break;
                var exif = new byte[length];
                return TryRead(content, exif) ? Parse(exif) : SKEncodedOrigin.TopLeft;
            }

            content.Position += length + ChecksumLength;
        }
        return SKEncodedOrigin.TopLeft;
    }

    private static bool TryRead(Stream content, Span<byte> buffer) =>
        content.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false) == buffer.Length;

    private static SKEncodedOrigin Parse(ReadOnlySpan<byte> exif)
    {
        var littleEndian = exif.StartsWith("II*\0"u8);
        if (exif.Length < 8 || !littleEndian && !exif.StartsWith("MM\0*"u8)) return SKEncodedOrigin.TopLeft;
        var start = UInt32(exif[4..]);
        if (start > exif.Length - 2) return SKEncodedOrigin.TopLeft;

        var table = exif[(int)start..];
        var entries = UInt16(table);
        table = table[2..];
        for (; entries > 0 && table.Length >= EntryLength; entries--, table = table[EntryLength..])
        {
            if (UInt16(table) != OrientationTag) continue;
            var origin = (SKEncodedOrigin)UInt16(table[8..]);
            return UInt16(table[2..]) == ShortType && UInt32(table[4..]) == 1 && Enum.IsDefined(origin) ? origin : SKEncodedOrigin.TopLeft;
        }
        return SKEncodedOrigin.TopLeft;

        ushort UInt16(ReadOnlySpan<byte> bytes) =>
            littleEndian ? BinaryPrimitives.ReadUInt16LittleEndian(bytes) : BinaryPrimitives.ReadUInt16BigEndian(bytes);
        uint UInt32(ReadOnlySpan<byte> bytes) =>
            littleEndian ? BinaryPrimitives.ReadUInt32LittleEndian(bytes) : BinaryPrimitives.ReadUInt32BigEndian(bytes);
    }
}
