using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;

/// <summary>El cursor de las corridas acepta secuencias bigint y no se confunde con el de las tablas con GUID.</summary>
public sealed class NumericCursorTests
{
    [Fact]
    public void Number_cursors_preserve_all_bits_and_reject_foreign_or_noncanonical_payloads()
    {
        var stampUtc = new DateTime(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc);
        var cursor = CursorCodec.EncodeNumber(stampUtc, long.MaxValue);
        Assert.Equal((stampUtc, long.MaxValue), CursorCodec.DecodeNumber(cursor));
        Assert.False(CursorCodec.TryDecode(cursor, out _));
        Assert.Null(CursorCodec.DecodeNumber(CursorCodec.Encode(stampUtc, Guid.NewGuid())));
        Assert.Null(CursorCodec.DecodeNumber(cursor + "="));
        Assert.Null(CursorCodec.DecodeNumber(null));
        Assert.Throws<ArgumentOutOfRangeException>(() => CursorCodec.EncodeNumber(stampUtc, 0));
    }
}
