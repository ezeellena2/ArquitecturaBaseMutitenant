namespace ArquitecturaBaseMultitenant.Application.Models.Files;

/// <summary>Retiene cada bloque de la exportación hasta confirmar que el pedido y el acceso siguen vigentes.</summary>
internal sealed class DataExportStream(Stream inner, Func<CancellationToken, Task<bool>> canRead) : Stream
{
    // Mismo tamaño de bloque que FileStreamResult. El destino nunca contiene datos sin autorizar.
    private readonly byte[] _block = new byte[64 * 1024];
    private bool _disposed;

    public override bool CanRead => !_disposed && inner.CanRead;
    public override bool CanSeek => false;
    public override bool CanWrite => false;

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var block = _block.AsMemory(0, Math.Min(buffer.Length, _block.Length));
        var count = await inner.ReadAsync(block, cancellationToken);
        if (count == 0) return 0;

        if (!await canRead(cancellationToken))
        {
            // FileStreamResult aborta la respuesta ante una cancelación. Un fin de archivo indicaría éxito.
            await DisposeAsync();
            throw new OperationCanceledException(cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        block[..count].CopyTo(buffer);
        return count;
    }

    public override async ValueTask DisposeAsync()
    {
        try
        {
            if (!_disposed)
            {
                _disposed = true;
                await inner.DisposeAsync();
            }
        }
        finally
        {
            await base.DisposeAsync();
            GC.SuppressFinalize(this);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            inner.Dispose();
        }
        base.Dispose(disposing);
    }

    public override long Length => throw new NotSupportedException();
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override void Flush() { }
}
