using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;

namespace ArquitecturaBaseMultitenant.Application.Models.Files;

/// <summary>Traduce la posición del lector HTTP en lecturas directas del objeto sin consumir los bytes anteriores.</summary>
internal sealed class StoredFileRangeStream(Stream content, INativeFileRangeSource source) : Stream
{
    private Stream? _content = content;
    private readonly long _length = source.ContentLength;
    private long _position;

    public override bool CanRead => _content?.CanRead == true;
    public override bool CanSeek => _content is not null;
    public override bool CanWrite => false;
    public override long Length
    {
        get
        {
            ObjectDisposedException.ThrowIf(_content is null, this);
            return _length;
        }
    }

    public override long Position
    {
        get
        {
            ObjectDisposedException.ThrowIf(_content is null, this);
            return _position;
        }
        set
        {
            ObjectDisposedException.ThrowIf(_content is null, this);
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _position = value;
        }
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        ObjectDisposedException.ThrowIf(_content is null, this);
        var start = origin switch
        {
            SeekOrigin.Begin => 0L,
            SeekOrigin.Current => _position,
            SeekOrigin.End => _length,
            _ => throw new ArgumentOutOfRangeException(nameof(origin)),
        };
        if (offset < -start || offset > long.MaxValue - start) throw new IOException("Invalid file position.");
        _position = start + offset;
        return _position;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_content is null, this);
        cancellationToken.ThrowIfCancellationRequested();
        if (buffer.IsEmpty || _position >= _length) return 0;

        var size = (int)Math.Min(buffer.Length, _length - _position);
        var count = await source.ReadAtAsync(_position, buffer[..size], cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (count == 0) throw new EndOfStreamException();
        if (count < 0 || count > size) throw new IOException("Invalid byte count from the file source.");
        _position += count;
        return count;
    }

    public override async ValueTask DisposeAsync()
    {
        try
        {
            if (Interlocked.Exchange(ref _content, null) is { } inner) await inner.DisposeAsync();
        }
        finally
        {
            await base.DisposeAsync();
            GC.SuppressFinalize(this);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) Interlocked.Exchange(ref _content, null)?.Dispose();
        base.Dispose(disposing);
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override void Flush() { }
}
