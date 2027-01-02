using System.Buffers.Binary;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Infrastructure.Files;

/// <summary>Identifica contenedores por sus cabeceras. No abre codecs de audio/video ni recorre bloques de medios.</summary>
internal static class FileAudioVideoInspection
{
    private const int MaxBoxCount = 1024;
    private const uint Movie = 0x6d6f6f76; // moov
    private const uint Track = 0x7472616b; // trak
    private const uint Media = 0x6d646961; // mdia
    private const uint Handler = 0x68646c72; // hdlr
    private const uint Audio = 0x736f756e; // soun
    private const uint Video = 0x76696465; // vide

    public static bool Recognizes(ReadOnlySpan<byte> header) =>
        IsIsoMedia(header) || FileWebmInspection.Recognizes(header) || header.StartsWith("ID3"u8) || header.StartsWith("#!AMR"u8)
        || header.StartsWith("OggS"u8) || HasAudioFrameSync(header);

    public static FileContentInspection? Inspect(Stream input, ReadOnlySpan<byte> header)
    {
        if (FileWebmInspection.Recognizes(header)) return FileWebmInspection.Inspect(input);
        if (IsIsoMedia(header))
        {
            var brand = header[8..12];
            var threeGpp = brand.StartsWith("3gp"u8);
            return threeGpp || IsMp4Brand(brand) ? InspectIsoMedia(input, threeGpp) : null;
        }
        if (header.StartsWith("OggS"u8)) return InspectOgg(input, header);
        if (header.StartsWith("#!AMR\n"u8) && input.Length > 6) return new FileContentInspection(FileMediaTypes.AudioAmr);
        if (header.StartsWith("#!AMR-WB\n"u8) && input.Length > 9) return new FileContentInspection(FileMediaTypes.AudioAmr);

        return InspectAudioFrame(input, header);
    }

    /// <summary>
    /// Contenido que el saneador puede abrir como <paramref name="mediaType"/>. MP4 y MOV comparten estructura, y es común que un
    /// archivo lleve la extensión del otro. WebM solo dice su tipo de documento: que tenga imagen lo exige la conversión.
    /// </summary>
    internal static bool HoldsConvertibleVideo(Stream input, ReadOnlySpan<byte> header, string mediaType)
    {
        if (mediaType == FileMediaTypes.VideoWebm) return FileWebmInspection.Recognizes(header) && FileWebmInspection.Inspect(input) is not null;
        return IsIsoMedia(header) && (header[8..12].SequenceEqual("qt  "u8) || IsMp4Brand(header[8..12]))
            && InspectIsoMedia(input, threeGpp: false)?.MediaType == FileMediaTypes.VideoMp4;
    }

    private static bool IsIsoMedia(ReadOnlySpan<byte> header) => header.Length >= 16 && header[4..8].SequenceEqual("ftyp"u8);

    private static bool IsMp4Brand(ReadOnlySpan<byte> brand) => brand.StartsWith("iso"u8)
        || brand.SequenceEqual("mp41"u8) || brand.SequenceEqual("mp42"u8)
        || brand.SequenceEqual("M4A "u8) || brand.SequenceEqual("M4V "u8)
        || brand.SequenceEqual("avc1"u8) || brand.SequenceEqual("dash"u8);

    private static FileContentInspection? InspectOgg(Stream input, ReadOnlySpan<byte> header)
    {
        if (header.Length < 28 || header[4] != 0 || (header[5] & 2) == 0 || header[26] == 0) return null;
        var offset = 27 + header[26];
        if (offset + 19 > input.Length || header[27] < 19) return null;
        input.Position = offset;
        Span<byte> identity = stackalloc byte[19];
        input.ReadExactly(identity);
        // Meta acepta Ogg con Opus mono.
        return identity.StartsWith("OpusHead"u8) && identity[9] == 1 ? new FileContentInspection(FileMediaTypes.AudioOgg) : null;
    }

    private static bool HasAudioFrameSync(ReadOnlySpan<byte> header) => header.Length >= 4 && header[0] == 0xff && (header[1] & 0xe0) == 0xe0;

    private static FileContentInspection? InspectAudioFrame(Stream input, ReadOnlySpan<byte> header)
    {
        Span<byte> data = stackalloc byte[7];
        var start = 0L;
        if (header.StartsWith("ID3"u8))
        {
            if (header.Length < 10 || ((header[6] | header[7] | header[8] | header[9]) & 0x80) != 0) return null;
            start = 10 + (header[6] << 21 | header[7] << 14 | header[8] << 7 | header[9]);
            if ((header[5] & 0x10) != 0) start += 10; // ID3v2.4 tag footer
        }
        if (input.Length - start < data.Length) return null;
        input.Position = start;
        input.ReadExactly(data);
        if (!HasAudioFrameSync(data)) return null;
        if ((data[1] & 0xf6) == 0xf0)
        {
            var length = (data[3] & 3) << 11 | data[4] << 3 | data[5] >> 5;
            return length >= data.Length && length <= input.Length - start ? new FileContentInspection(FileMediaTypes.AudioAac) : null;
        }
        return (data[1] & 0x18) != 0x08 && (data[1] & 0x06) != 0 && (data[2] & 0xf0) is not (0 or 0xf0) && (data[2] & 0x0c) != 0x0c
            ? new FileContentInspection(FileMediaTypes.AudioMpeg) : null;
    }

    private static FileContentInspection? InspectIsoMedia(Stream input, bool threeGpp)
    {
        var remainingBoxes = MaxBoxCount;
        if (!FindBox(input, input.Length, Movie, ref remainingBoxes, out var movieEnd)) return null;
        var hasAudio = false;
        while (FindBox(input, movieEnd, Track, ref remainingBoxes, out var trackEnd))
        {
            var handler = ReadHandler(input, trackEnd, ref remainingBoxes);
            if (handler == Video)
                return new FileContentInspection(threeGpp ? FileMediaTypes.Video3Gpp : FileMediaTypes.VideoMp4);
            hasAudio |= handler == Audio;
            input.Position = trackEnd;
        }
        return hasAudio ? new FileContentInspection(FileMediaTypes.AudioMp4) : null;
    }

    private static uint ReadHandler(Stream input, long end, ref int remainingBoxes)
    {
        if (!FindBox(input, end, Media, ref remainingBoxes, out var mediaEnd)
            || !FindBox(input, mediaEnd, Handler, ref remainingBoxes, out var handlerEnd)
            || handlerEnd - input.Position < 12) return 0;
        Span<byte> data = stackalloc byte[12];
        input.ReadExactly(data);
        return BinaryPrimitives.ReadUInt32BigEndian(data[8..]);
    }

    private static bool FindBox(Stream input, long parentEnd, uint expected, ref int remainingBoxes, out long end)
    {
        Span<byte> header = stackalloc byte[8];
        end = 0;
        while (parentEnd - input.Position >= header.Length && remainingBoxes-- > 0)
        {
            var start = input.Position;
            input.ReadExactly(header);
            var size = ReadBoxSize(input, parentEnd, start, BinaryPrimitives.ReadUInt32BigEndian(header));
            if (size > parentEnd - start || size < input.Position - start) return false;
            end = start + size;
            if (BinaryPrimitives.ReadUInt32BigEndian(header[4..]) == expected) return true;
            input.Position = end;
        }
        return false;
    }

    private static long ReadBoxSize(Stream input, long parentEnd, long start, uint size)
    {
        if (size == 0) return parentEnd - start;
        if (size != 1) return size;
        if (parentEnd - input.Position < 8) return -1;
        Span<byte> extended = stackalloc byte[8];
        input.ReadExactly(extended);
        return BinaryPrimitives.ReadInt64BigEndian(extended);
    }
}
