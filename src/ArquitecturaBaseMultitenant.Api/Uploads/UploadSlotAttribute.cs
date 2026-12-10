using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Server.Kestrel.Core.Features;
using MinDataRate = Microsoft.AspNetCore.Server.Kestrel.Core.MinDataRate;

namespace ArquitecturaBaseMultitenant.Api.Uploads;

/// <summary>Barrera multipart después de la autorización y antes de la idempotencia y el enlace del formulario.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
internal abstract class UploadSlotAttribute : Attribute, IAsyncResourceFilter, IOrderedFilter
{
    internal const double MinUploadBytesPerSecond = 10 * 1024;
    internal static readonly TimeSpan MinUploadGracePeriod = TimeSpan.FromSeconds(10);

    public int Order => -2000;

    protected virtual long? MaxRequestBytes => null;
    protected abstract Error TooLarge { get; }
    protected abstract IActionResult TimedOut(HttpContext http);
    protected abstract TimeSpan BodyTimeout(IServiceProvider services);
    protected abstract Task<Result<IAsyncDisposable>> TakeAsync(IServiceProvider services, CancellationToken ct);

    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        var http = context.HttpContext;
        if (!http.Request.HasFormContentType)
        {
            // Sin formulario no hay archivo que leer: el enlace responde como siempre.
            await next();
            return;
        }
        var services = http.RequestServices;
        try
        {
            var taken = await TakeAsync(services, http.RequestAborted);
            if (taken.IsFailure)
            {
                context.Result = FilterProblemResult.From(http, taken.Error);
                return;
            }
            await using var lease = taken.Value;
            // Kestrel no acepta una velocidad por pedido en HTTP/2 ni en HTTP/3 (NotSupportedException): ahí acotan el plazo del
            // cuerpo y el tope de la barrera.
            if (!HttpProtocol.IsHttp2(http.Request.Protocol) && !HttpProtocol.IsHttp3(http.Request.Protocol)
                && http.Features.Get<IHttpMinRequestBodyDataRateFeature>() is { } rate)
                rate.MinDataRate = new MinDataRate(MinUploadBytesPerSecond, MinUploadGracePeriod);

            switch (await ReadBodyAsync(http, services, BodyTimeout(services), MaxRequestBytes))
            {
                case BodyReadStatus.TooLarge:
                    context.Result = FilterProblemResult.From(http, TooLarge);
                    return;
                case BodyReadStatus.TimedOut:
                    context.Result = TimedOut(http);
                    return;
            }
            await next();
        }
        catch (OperationCanceledException) when (http.RequestAborted.IsCancellationRequested && !RequestTimedOut(http))
        {
            // Quien subía cortó: no hay a quién responder, y la barrera ya se soltó. Si venció el plazo del pedido, la cancelación
            // sigue hasta el middleware de plazos, que responde 408.
            context.Result = new EmptyResult();
        }
    }

    private static bool RequestTimedOut(HttpContext http) =>
        http.Features.Get<IHttpRequestTimeoutFeature>()?.RequestTimeoutToken.IsCancellationRequested == true;

    /// <summary>
    /// Lee el formulario con su plazo. El plazo corta cada lectura del cuerpo y no va en el token de <c>ReadFormAsync</c>: ese token,
    /// al cancelarse, aborta la conexión (<c>FormFeature</c>), y la persona recibiría un corte en vez del 408.
    /// </summary>
    private static async Task<BodyReadStatus> ReadBodyAsync(HttpContext http, IServiceProvider services, TimeSpan timeout, long? maxRequestBytes)
    {
        if (http.Request.ContentLength > maxRequestBytes) return BodyReadStatus.TooLarge;

        using var deadline = new CancellationTokenSource(timeout, services.GetRequiredService<TimeProvider>());
        // Con el cuerpo guardado desde el primer byte, la idempotencia vuelve al principio y su huella cubre el pedido entero,
        // también el de un multipart mal formado que esta lectura ya recorrió.
        if (maxRequestBytes is { } maximum)
            http.Request.EnableBuffering(bufferThreshold: 30 * 1024, bufferLimit: maximum);
        else
            http.Request.EnableBuffering();
        var body = new DeadlineBody(http.Request.Body, deadline.Token, http.RequestAborted);
        http.Request.Body = body;
        try
        {
            await ReadFormOrBufferMalformedAsync(http.Request);
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !http.RequestAborted.IsCancellationRequested)
        {
            return BodyReadStatus.TimedOut;
        }
        catch (BadHttpRequestException exception) when (exception.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return BodyReadStatus.TooLarge;
        }
        catch (InvalidDataException exception) when (IsBodySizeLimit(exception))
        {
            return BodyReadStatus.TooLarge;
        }
        catch (IOException exception) when (IsBufferSizeLimit(exception))
        {
            return BodyReadStatus.TooLarge;
        }
        finally
        {
            // El formulario ya quedó leído: lo que lea después la acción no depende del plazo.
            body.Disarm();
        }
        return BodyReadStatus.Read;
    }

    private static async Task ReadFormOrBufferMalformedAsync(HttpRequest request)
    {
        try
        {
            await request.ReadFormAsync(CancellationToken.None);
        }
        catch (Exception exception) when (exception is InvalidDataException invalid && !IsBodySizeLimit(invalid)
            || exception is IOException io && io is not BadHttpRequestException && !IsBufferSizeLimit(io))
        {
            // El resto del multipart inválido sigue sujeto al plazo y al tope antes de generar la huella sobre todos los bytes.
            await request.Body.CopyToAsync(Stream.Null);
        }
    }

    private static bool IsBufferSizeLimit(IOException exception) =>
        exception.Message.Equals("Buffer limit exceeded.", StringComparison.Ordinal);

    private static bool IsBodySizeLimit(InvalidDataException exception) =>
        exception.Message.Contains("length limit", StringComparison.OrdinalIgnoreCase);

    private enum BodyReadStatus
    {
        Read,
        TooLarge,
        TimedOut,
    }

    /// <summary>El cuerpo mientras se lee el formulario: cada lectura se corta al vencer el plazo o si quien subía cortó.</summary>
    private sealed class DeadlineBody(Stream inner, CancellationToken deadline, CancellationToken aborted) : Stream
    {
        private bool _armed = true;

        public void Disarm() => _armed = false;

        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => false;
        public override long Length => inner.Length;
        public override long Position
        {
            get => inner.Position;
            set => inner.Position = value;
        }

        public override void Flush() => inner.Flush();
        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (!_armed) return await inner.ReadAsync(buffer, cancellationToken);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline, aborted);
            return await inner.ReadAsync(buffer, linked.Token);
        }
    }
}
