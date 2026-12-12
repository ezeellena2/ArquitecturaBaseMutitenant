using System.Security.Cryptography;
using System.Text;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using Microsoft.AspNetCore.Http;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Api;

/// <summary>
/// La huella de un multipart en <see cref="IdempotencyFilter"/> (KAN-60): un formulario mal formado vuelve a los bytes del
/// cuerpo, pero un cuerpo de más (413) o un cliente que cortó no se atrapan ni se vuelve a leer el cuerpo.
/// </summary>
public sealed class IdempotencyRequestDigestTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Request_too_large_or_cut_by_the_client_propagates_without_reading_the_body_again(bool clientGone)
    {
        using var aborted = new CancellationTokenSource();
        Exception failure = clientGone
            ? new IOException("The client reset the request stream.")
            : new BadHttpRequestException("Request body too large.", StatusCodes.Status413PayloadTooLarge);
        var body = new FailingBody(failure, clientGone ? aborted : null);
        var request = Multipart(body);

        var thrown = await Assert.ThrowsAnyAsync<IOException>(() =>
            IdempotencyFilter.ComputeRequestDigestAsync(request, aborted.Token));

        Assert.Same(failure, thrown);
        Assert.Equal(1, body.Reads);
    }

    [Fact]
    public async Task Malformed_multipart_falls_back_to_the_digest_of_the_raw_body()
    {
        var bytes = Encoding.UTF8.GetBytes("--probe\r\nContent-Disposition: form-data");
        var request = Multipart(new MemoryStream(bytes));

        var digest = await IdempotencyFilter.ComputeRequestDigestAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(Convert.ToHexString(SHA256.HashData(bytes)), digest);
    }

    [Fact]
    public async Task The_order_of_the_files_of_one_question_counts_but_not_the_order_of_the_parts()
    {
        var ct = TestContext.Current.CancellationToken;
        static byte[] Body(params (string Name, string FileName, string Content)[] parts) => Encoding.UTF8.GetBytes(string.Concat(
            parts.Select(part => $"--probe\r\nContent-Disposition: form-data; name=\"{part.Name}\"; filename=\"{part.FileName}\"\r\n"
                + $"Content-Type: image/jpeg\r\n\r\n{part.Content}\r\n")) + "--probe--\r\n");

        var first = await IdempotencyFilter.ComputeRequestDigestAsync(Multipart(new MemoryStream(
            Body(("file.photo", "b.jpg", "X"), ("file.photo", "a.jpg", "Y"), ("file.other", "c.jpg", "Z")))), ct);
        var otherParts = await IdempotencyFilter.ComputeRequestDigestAsync(Multipart(new MemoryStream(
            Body(("file.other", "c.jpg", "Z"), ("file.photo", "b.jpg", "X"), ("file.photo", "a.jpg", "Y")))), ct);
        var swapped = await IdempotencyFilter.ComputeRequestDigestAsync(Multipart(new MemoryStream(
            Body(("file.photo", "a.jpg", "Y"), ("file.photo", "b.jpg", "X"), ("file.other", "c.jpg", "Z")))), ct);

        Assert.Equal(first, otherParts);
        Assert.NotEqual(first, swapped);
    }

    private static HttpRequest Multipart(Stream body)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Post;
        context.Request.ContentType = "multipart/form-data; boundary=probe";
        context.Request.Body = body;
        // Como el filtro: el cuerpo queda en buffer antes de calcular la huella.
        context.Request.EnableBuffering();
        context.Request.Body.Position = 0;
        return context.Request;
    }

    /// <summary>Un cuerpo que falla en cada lectura, como Kestrel después de un 413 o de un corte; cuenta las lecturas.</summary>
    private sealed class FailingBody(Exception failure, CancellationTokenSource? abort) : Stream
    {
        public int Reads { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => throw Fail();

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            Task.FromException<int>(Fail());

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.FromException<int>(Fail());

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        private Exception Fail()
        {
            Reads++;
            // Kestrel cancela RequestAborted cuando el cliente se va, y la lectura falla con un IOException.
            abort?.Cancel();
            return failure;
        }
    }
}
