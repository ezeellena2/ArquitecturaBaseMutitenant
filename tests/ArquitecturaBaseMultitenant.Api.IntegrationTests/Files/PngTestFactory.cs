using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Files;

/// <summary>Arma PNG trozo por trozo, para los casos que el codificador de Skia no sabe escribir.</summary>
internal static class PngTestFactory
{
    private const int SignatureAndHeaderLength = 8 + 25;
    private const int EndLength = 12;

    /// <summary>1 bit por píxel y todo negro: uno de 10.000 x 10.000 pesa unos 13 KB.</summary>
    internal static byte[] Monochrome(int width, int height) =>
        Create(width, height, bitDepth: 1, colorType: 0, interlaced: false, pixels =>
        {
            var row = new byte[1 + (width + 7) / 8];
            for (var y = 0; y < height; y++) pixels.Write(row);
        });

    /// <summary>16 bits por canal, transparente y entrelazado: es el que más memoria pide para abrirse.</summary>
    internal static byte[] Interlaced(int width, int height) =>
        Create(width, height, bitDepth: 16, colorType: 6, interlaced: true, pixels =>
        {
            // Las siete pasadas de Adam7: en qué columna y fila arranca cada una, y cada cuántas avanza.
            (int X, int Y, int StepX, int StepY)[] passes =
                [(0, 0, 8, 8), (4, 0, 8, 8), (0, 4, 4, 8), (2, 0, 4, 4), (0, 2, 2, 4), (1, 0, 2, 2), (0, 1, 1, 2)];
            foreach (var pass in passes)
            {
                var row = new byte[1 + (width - pass.X + pass.StepX - 1) / pass.StepX * 8];
                for (var y = pass.Y; y < height; y += pass.StepY) pixels.Write(row);
            }
        });

    internal static byte[] Create(int width, int height, byte bitDepth, byte colorType, bool interlaced, Action<Stream> writePixels,
        params (string Type, byte[] Data)[] beforePixels)
    {
        using var output = new MemoryStream();
        output.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        Span<byte> header = stackalloc byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], height);
        header[8] = bitDepth;
        header[9] = colorType;
        header[12] = interlaced ? (byte)1 : (byte)0;
        WriteChunk(output, "IHDR", header);
        foreach (var (type, data) in beforePixels) WriteChunk(output, type, data);

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true)) writePixels(zlib);
        WriteChunk(output, "IDAT", compressed.ToArray());
        WriteChunk(output, "IEND", []);
        return output.ToArray();
    }

    internal static byte[] WithExif(byte[] png, ReadOnlySpan<byte> exif, bool afterPixels = false)
    {
        var at = afterPixels ? png.Length - EndLength : SignatureAndHeaderLength;
        using var output = new MemoryStream();
        output.Write(png.AsSpan(0, at));
        WriteChunk(output, "eXIf", exif);
        output.Write(png.AsSpan(at));
        return output.ToArray();
    }

    /// <summary>Lo mínimo que anota para qué lado va una imagen: el encabezado y una tabla con esa sola entrada.</summary>
    internal static byte[] Exif(ushort orientation, bool bigEndian = false)
    {
        byte[] exif = bigEndian
            ? [.. "MM\0*"u8, 0, 0, 0, 8, 0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0]
            : [.. "II*\0"u8, 8, 0, 0, 0, 1, 0, 0x12, 0x01, 3, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        var value = exif.AsSpan(18, 2);
        if (bigEndian) BinaryPrimitives.WriteUInt16BigEndian(value, orientation);
        else BinaryPrimitives.WriteUInt16LittleEndian(value, orientation);
        return exif;
    }

    internal static void WriteChunk(Stream output, string type, ReadOnlySpan<byte> data)
    {
        Span<byte> prefix = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(prefix, data.Length);
        output.Write(prefix);
        var body = new byte[4 + data.Length];
        Encoding.ASCII.GetBytes(type, body.AsSpan(0, 4));
        data.CopyTo(body.AsSpan(4));
        output.Write(body);
        Span<byte> crc = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crc, ComputeCrc32(body));
        output.Write(crc);
    }

    private static uint ComputeCrc32(ReadOnlySpan<byte> data)
    {
        var crc = 0xffffffffu;
        foreach (var value in data)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xedb88320u : crc >> 1;
        }
        return ~crc;
    }
}
