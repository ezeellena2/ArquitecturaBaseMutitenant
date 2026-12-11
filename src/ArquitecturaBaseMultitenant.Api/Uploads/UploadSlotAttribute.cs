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

            // Catálogos toma su reserva en la base. Solo los lugares de UploadLease tienen señal de pérdida.
            var upload = lease as UploadLease;
            var leaseLost = upload?.LeaseLost ?? default;
            BodyReadStatus status;
            try
            {
                status = await ReadBodyAsync(http, services, BodyTimeout(services), MaxRequestBytes, leaseLost);
            }
            catch (OperationCanceledException) when (leaseLost.IsCancellationRequested && !http.RequestAborted.IsCancellationRequested)
            {
                status = BodyReadStatus.LeaseLost;
            }
            http.RequestAborted.ThrowIfCancellationRequested();
            if (upload is not null && (status == BodyReadStatus.LeaseLost || upload.IsLost))
            {
                // También cubre la pérdida al terminar de leer, antes de entrar a idempotencia y al guardado.
                context.Result = FilterProblemResult.From(http, upload.Busy);
                return;
            }

            switch (status)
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
    /// Corta cada lectura del cuerpo por plazo, pérdida del lugar o cancelación HTTP. El token de <c>ReadFormAsync</c>
    /// queda sin cancelar para que <c>FormFeature</c> permita devolver ProblemDetails por plazo o pérdida del lugar.
    /// </summary>
    private static async Task<BodyReadStatus> ReadBodyAsync(HttpContext http, IServiceProvider services, TimeSpan timeout,
        long? maxRequestBytes, CancellationToken leaseLost)
    {
        if (http.Request.ContentLength > maxRequestBytes) return BodyReadStatus.TooLarge;

        using var deadline = new CancellationTokenSource(timeout, services.GetRequiredService<TimeProvider>());
        using var stopReading = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token, http.RequestAborted, leaseLost);
        // Con el cuerpo guardado desde el primer byte, la idempotencia vuelve al principio y su huella cubre el pedido entero,
        // también el de un multipart mal formado que esta lectura ya recorrió.
        if (maxRequestBytes is { } maximum)
            http.Request.EnableBuffering(bufferThreshold: 30 * 1024, bufferLimit: maximum);
        else
            http.Request.EnableBuffering();
        var body = new DeadlineBody(http.Request.Body, stopReading.Token);
        http.Request.Body = body;
        try
        {
            stopReading.Token.ThrowIfCancellationRequested();
            await ReadFormOrBufferMalformedAsync(http.Request);
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !http.RequestAborted.IsCancellationRequested
            && !leaseLost.IsCancellationRequested)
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
        LeaseLost,
    }

    /// <summary>Aplica la cancelación de la barrera mientras se lee el formulario.</summary>
    private sealed class DeadlineBody(Stream inner, CancellationToken stopReading) : Stream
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
            if (!cancellationToken.CanBeCanceled) return await inner.ReadAsync(buffer, stopReading);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, stopReading);
            return await inner.ReadAsync(buffer, linked.Token);
        }
    }
}
