using System.Buffers.Binary;

namespace ArquitecturaBaseMultitenant.Infrastructure.Files;

internal enum PdfInspectionKind : byte { Invalid, Plain, RequiresPassword, RestrictionsOnly, LimitExceeded }

internal readonly record struct PdfInspectionResult(PdfInspectionKind Kind, int PageCount = 0);

internal static class PdfInspectionProtocol
{
    internal const int LimitExceededExitCode = 70;
    internal const long MaximumInputBytes = 100_000_000;
    internal const int HeapLimitBytes = 256 * 1024 * 1024;
    internal const long AllocatedBytesLimit = 512 * 1024 * 1024;
    internal static readonly TimeSpan Deadline = TimeSpan.FromSeconds(15);
    private const int ReplyBytes = sizeof(byte) + sizeof(int);

    internal static async Task<bool> CopyInputAsync(Stream source, Stream destination, CancellationToken ct)
    {
        var buffer = new byte[PrivateFileBuffer.BufferSize];
        long total = 0;
        while (true)
        {
            var remaining = MaximumInputBytes - total;
            var read = await source.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, remaining + 1)), ct);
            if (read == 0) return total > 0;
            if (read > remaining) return false;
            await destination.WriteAsync(buffer.AsMemory(0, read), ct);
            total += read;
        }
    }

    internal static Task WriteResultAsync(Stream destination, PdfInspectionResult result)
    {
        var buffer = new byte[ReplyBytes];
        buffer[0] = (byte)result.Kind;
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(1), result.PageCount);
        return destination.WriteAsync(buffer).AsTask();
    }

    internal static async Task<PdfInspectionResult> ReadResultAsync(Stream source, CancellationToken ct)
    {
        var buffer = new byte[ReplyBytes + 1];
        var read = await source.ReadAtLeastAsync(buffer, buffer.Length, false, ct);
        if (read != ReplyBytes) return default;
        var pages = BinaryPrimitives.ReadInt32LittleEndian(buffer.AsSpan(1));
        return (PdfInspectionKind)buffer[0] switch
        {
            PdfInspectionKind.Plain or PdfInspectionKind.RestrictionsOnly when pages > 0 => new((PdfInspectionKind)buffer[0], pages),
            PdfInspectionKind.RequiresPassword when pages == 0 => new(PdfInspectionKind.RequiresPassword),
            _ => default,
        };
    }
}
