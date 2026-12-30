using ArquitecturaBaseMultitenant.Api.Files;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Files;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Files;

/// <summary>El flujo privado local y el ejecutor real de la Api atienden rangos, sin construir una descarga en memoria.</summary>
public sealed class StoredFileRangeTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("s3-rangos-").FullName;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(null, 200, "", "abcdef")]
    [InlineData("bytes=1-3", 206, "bytes 1-3/6", "bcd")]
    [InlineData("bytes=4-", 206, "bytes 4-5/6", "ef")]
    [InlineData("bytes=-2", 206, "bytes 4-5/6", "ef")]
    [InlineData("bytes=6-", 416, "bytes */6", "")]
    public async Task Local_file_delivers_only_the_requested_bytes(string? range, int status, string contentRange, string expected)
    {
        var store = new LocalFileStore(Options.Create(new LocalFileStoreOptions { RootPath = root }));
        await using var fixture = new MemoryStream("abcdef"u8.ToArray());
        var stored = await store.PutAsync(new FileObject(Guid.CreateVersion7(), FileMediaTypes.VideoMp4, fixture.Length), fixture, Ct);
        var content = await store.OpenReadAsync(stored.StorageKey, Ct);
        Assert.NotNull(content);
        Assert.True(content.CanSeek);
        var http = new DefaultHttpContext { RequestAborted = Ct };
        http.Request.Method = HttpMethods.Get;
        if (range is not null) http.Request.Headers.Range = range;
        await using var output = new MemoryStream();
        http.Response.Body = output;
        var controller = new TestController { ControllerContext = new ControllerContext { HttpContext = http } };
        Result<StoredFileResponse> response = new StoredFileResponse(content, FileMediaTypes.VideoMp4, "prueba.mp4",
            StoredFileDelivery.InlineWithRanges);
        var result = Assert.IsType<FileStreamResult>(response.ToFileResult(controller));
        Assert.True(result.EnableRangeProcessing);
        var executor = new FileStreamResultExecutor(NullLoggerFactory.Instance);
        await executor.ExecuteAsync(new ActionContext(http, new RouteData(), new ActionDescriptor()), result);

        Assert.Equal(status, http.Response.StatusCode);
        Assert.Equal(contentRange, http.Response.Headers.ContentRange.ToString());
        Assert.Equal("no-store", http.Response.Headers.CacheControl.ToString());
        Assert.Equal("nosniff", http.Response.Headers.XContentTypeOptions.ToString());
        Assert.Equal(expected, System.Text.Encoding.ASCII.GetString(output.ToArray()));
        Assert.False(content.CanRead);
    }

    public void Dispose() => Directory.Delete(root, true);

    private sealed class TestController : ControllerBase { }
}
