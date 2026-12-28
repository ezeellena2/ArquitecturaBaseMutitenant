using System.Buffers.Binary;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;

/// <summary>Ubica una página por instante UTC y un ID que desempata filas con la misma fecha.</summary>
internal readonly record struct CursorPosition(DateTime SortUtc, Guid Id);

/// <summary>Cursor canónico por fecha e identidad. Conserva intacta la versión con GUID y distingue los números de secuencia.</summary>
internal static class CursorCodec
{
    private const byte GuidVersion = 1;
    private const byte NumberVersion = 2;
    private const int HeaderLength = 9;

    public static string Encode(DateTime sortUtc, Guid id)
    {
        if (id == Guid.Empty) throw new ArgumentException("Cursor id cannot be empty.", nameof(id));
        Span<byte> payload = stackalloc byte[HeaderLength + 16];
        id.TryWriteBytes(payload[HeaderLength..]);
        return EncodePayload(sortUtc, GuidVersion, payload);
    }

    public static string EncodeNumber(DateTime sortUtc, long number)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(number);
        Span<byte> payload = stackalloc byte[HeaderLength + sizeof(long)];
        BinaryPrimitives.WriteInt64BigEndian(payload[HeaderLength..], number);
        return EncodePayload(sortUtc, NumberVersion, payload);
    }

    private static string EncodePayload(DateTime sortUtc, byte version, Span<byte> payload)
    {
        if (sortUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Cursor sort value must be UTC.", nameof(sortUtc));

        payload[0] = version;
        BinaryPrimitives.WriteInt64BigEndian(payload[1..HeaderLength], sortUtc.Ticks);
        return Convert.ToBase64String(payload).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public static bool TryDecode(string? encoded, out CursorPosition position)
    {
        position = default;
        Span<byte> payload = stackalloc byte[HeaderLength + 16];
        if (!TryRead(encoded, GuidVersion, payload, out var sortUtc)) return false;
        var id = new Guid(payload[HeaderLength..]);
        if (id == Guid.Empty || !string.Equals(Encode(sortUtc, id), encoded, StringComparison.Ordinal)) return false;
        position = new CursorPosition(sortUtc, id);
        return true;
    }

    public static (DateTime SortUtc, long Id)? DecodeNumber(string? encoded)
    {
        Span<byte> payload = stackalloc byte[HeaderLength + sizeof(long)];
        if (!TryRead(encoded, NumberVersion, payload, out var sortUtc)) return null;
        var number = BinaryPrimitives.ReadInt64BigEndian(payload[HeaderLength..]);
        if (number <= 0 || !string.Equals(EncodeNumber(sortUtc, number), encoded, StringComparison.Ordinal)) return null;
        return (sortUtc, number);
    }

    private static bool TryRead(string? encoded, byte version, Span<byte> payload, out DateTime sortUtc)
    {
        sortUtc = default;
        var length = (payload.Length * 8 + 5) / 6;
        if (encoded is null || encoded.Length != length) return false;
        var padded = encoded.Replace('-', '+').Replace('_', '/').PadRight((length + 3) / 4 * 4, '=');
        if (!Convert.TryFromBase64String(padded, payload, out var written) || written != payload.Length
            || payload[0] != version)
            return false;

        var ticks = BinaryPrimitives.ReadInt64BigEndian(payload[1..HeaderLength]);
        if (ticks < DateTime.MinValue.Ticks || ticks > DateTime.MaxValue.Ticks) return false;
        sortUtc = new DateTime(ticks, DateTimeKind.Utc);
        return true;
    }
}
