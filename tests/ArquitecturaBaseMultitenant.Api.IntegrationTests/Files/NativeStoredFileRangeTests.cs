using ArquitecturaBaseMultitenant.Api.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Files;

/// <summary>El ejecutor HTTP pide al origen privado solo los bytes autorizados, incluso sin posicionamiento local.</summary>
public sealed class NativeStoredFileRangeTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("bytes=1-3", 206, "bytes 1-3/6", "bcd", 1)]
    [InlineData("bytes=4-", 206, "bytes 4-5/6", "ef", 4)]
    [InlineData("bytes=-2", 206, "bytes 4-5/6", "ef", 4)]
    [InlineData("bytes=6-", 416, "bytes */6", "", -1)]
    public async Task Only_the_requested_slice_is_read(string header, int status, string range, string text, int start)
    {
        await using var source = new NativeSource();
        var store = new Storage(source);
        var opened = await store.Reader.OpenAsync(store.Request, Ct);
        Assert.True(opened.IsSuccess);
        Assert.False(source.CanSeek);
        Assert.Equal(0, source.Bytes);
        var http = new DefaultHttpContext { RequestAborted = Ct };
        http.Request.Method = HttpMethods.Get;
        http.Request.Headers.Range = header;
        await using var output = new MemoryStream();
        http.Response.Body = output;
        var controller = new Probe { ControllerContext = new ControllerContext { HttpContext = http } };
        var result = Assert.IsType<FileStreamResult>(opened.ToFileResult(controller));
        var executor = new FileStreamResultExecutor(NullLoggerFactory.Instance);
        await executor.ExecuteAsync(new ActionContext(http, new RouteData(), new ActionDescriptor()), result);

        Assert.Equal(status, http.Response.StatusCode);
        Assert.Equal(range, http.Response.Headers.ContentRange.ToString());
        Assert.Equal("no-store", http.Response.Headers.CacheControl.ToString());
        Assert.Equal("nosniff", http.Response.Headers.XContentTypeOptions.ToString());
        Assert.Equal(text, System.Text.Encoding.ASCII.GetString(output.ToArray()));
        Assert.Equal(start, source.FirstOffset);
        Assert.Equal(text.Length, source.Bytes);
        Assert.Equal(text.Length, source.LargestEnd - Math.Max(0, start));
        Assert.False(source.CanRead);
    }

    [Fact]
    public async Task Removing_access_between_ranges_does_not_reopen_the_object()
    {
        await using var source = new NativeSource();
        var store = new Storage(source);
        var guard = store.Reader;
        var initial = await guard.OpenAsync(store.Request, Ct);
        Assert.True(initial.IsSuccess);
        await using (var stream = initial.Value.Content)
        {
            Assert.Equal(5, stream.Seek(-1, SeekOrigin.End));
            Assert.Equal(1, await stream.ReadAsync(new byte[4], Ct));
        }
        store.Allowed = false;
        var next = await guard.OpenAsync(store.Request, Ct);
        Assert.Equal(store.NotFound, next.Error);
        Assert.Equal(1, store.Opens);
        Assert.Equal(1, source.Bytes);
        Assert.False(source.CanRead);
    }

    [Fact]
    public async Task Losing_the_grant_during_open_closes_the_source_without_reading()
    {
        await using var source = new NativeSource();
        var store = new Storage(source);
        var request = store.Request with { HasGrantAsync = _ => Task.FromResult(store.Opens == 0) };
        var refused = await store.Reader.OpenAsync(request, Ct);
        Assert.Equal(store.NotFound, refused.Error);
        Assert.Equal(1, store.Opens);
        Assert.Equal(0, source.Bytes);
        Assert.False(source.CanRead);
    }

    [Fact]
    public async Task Cancellation_and_premature_end_do_not_advance_the_cursor()
    {
        await using var source = new NativeSource { ContentLength = 7 };
        var store = new Storage(source);
        var opened = await store.Reader.OpenAsync(store.Request, Ct);
        Assert.True(opened.IsSuccess);
        await using var stream = opened.Value.Content;
        stream.Position = 5;
        var buffer = new byte[1];
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            stream.ReadAsync(buffer, new CancellationToken(canceled: true)).AsTask());
        Assert.Equal(5, stream.Position);
        Assert.Equal(0, source.Bytes);
        Assert.Equal(1, await stream.ReadAsync(buffer, Ct));
        await Assert.ThrowsAsync<EndOfStreamException>(() => stream.ReadAsync(buffer, Ct).AsTask());
        Assert.Equal(6, stream.Position);
    }

    private sealed class Probe : ControllerBase;

    private sealed class Storage(NativeSource source) : IFileStore, IStoredFileReader, IFileUseContributor, IStoredFileReadPolicy
    {
        private readonly StoredFileReadTarget target = new(Guid.CreateVersion7(), Guid.CreateVersion7());
        public bool Allowed { get; set; } = true;
        public int Opens { get; private set; }
        public Error NotFound { get; } = new("Files.Video.NotFound", "Video", ErrorType.NotFound);
        public StoredFileRange Request => new("video", target, _ => Task.FromResult(true), NotFound);
        public StoredFileRangeGuard Reader => new(new StoredFileService(this, this, [this], TimeProvider.System,
            NullLogger<StoredFileService>.Instance));
        public IReadOnlyList<FileUseDefinition> Uses => [new FileUseDefinition("video",
            new Dictionary<string, long?> { [FileMediaTypes.VideoMp4] = null }, false) { ReadPolicy = this }];
        public Task<bool> CanReadAsync(StoredFileReadTarget file, CancellationToken ct) => Task.FromResult(Allowed && file == target);
        public StoredFileDelivery DeliveryFor(string verifiedMediaType) => StoredFileDelivery.InlineWithRanges;
        public Task<StoredFileReadRow?> FindActiveAsync(string use, Guid fileId, CancellationToken ct) =>
            Task.FromResult<StoredFileReadRow?>(new("private", null, FileMediaTypes.VideoMp4, "clip.mp4"));

        public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken)
        {
            Opens++;
            return Task.FromResult<Stream?>(source);
        }

        public Task<StoredObject> PutAsync(FileObject file, Stream content, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task DeleteAsync(string storageKey, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class NativeSource : MemoryStream, INativeFileRangeSource
    {
        public override bool CanSeek => false;
        public long ContentLength { get; init; } = 6;
        public int Bytes { get; private set; }
        public long FirstOffset { get; private set; } = -1;
        public long LargestEnd { get; private set; }

        public ValueTask<int> ReadAtAsync(long offset, Memory<byte> destination, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ObjectDisposedException.ThrowIf(!CanRead, this);
            if (FirstOffset < 0) FirstOffset = offset;
            LargestEnd = Math.Max(LargestEnd, offset + destination.Length);
            // El origen puede devolver menos bytes de los pedidos.
            var available = "abcdef"u8[checked((int)offset)..];
            int count = Math.Min(2, Math.Min(destination.Length, available.Length));
            available[..count].CopyTo(destination.Span);
            Bytes += count;
            return ValueTask.FromResult(count);
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
