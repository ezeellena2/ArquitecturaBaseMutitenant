using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using ArquitecturaBaseMultitenant.Api.Hosting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core.Features;
using MinDataRate = Microsoft.AspNetCore.Server.Kestrel.Core.MinDataRate;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// TestServer no trae dos features de Kestrel que usan las rutas de archivo y de guardado: el tope del cuerpo
/// (<see cref="IHttpMaxRequestBodySizeFeature"/>, que fija <c>[RequestSizeLimit]</c>) y la velocidad mínima de subida
/// (<see cref="IHttpMinRequestBodyDataRateFeature"/>). Este filtro de arranque las pone como Kestrel: leer más que el tope, o un
/// <c>Content-Length</c> que lo pasa, corta con <see cref="BadHttpRequestException"/> 413, y en HTTP/2 o HTTP/3 una velocidad por
/// pedido tira <see cref="NotSupportedException"/>. El protocolo del pedido sale de <see cref="ProtocolHeader"/>, y cada velocidad
/// aceptada queda en <see cref="Rates"/>. Se registra en un host propio con <c>ConfigureTestServices</c>.
/// </summary>
internal sealed class KestrelRequestFeatures : IStartupFilter
{
    internal const string ProtocolHeader = "X-Test-Protocol";
    // El tope de la Api cuando la ruta no fija otro.
    private const long DefaultMaxRequestBodySize = RequestBodyLimits.Default;

    public ConcurrentQueue<MinDataRate> Rates { get; } = new();

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use(async (context, nextMiddleware) =>
        {
            if (context.Request.Headers.TryGetValue(ProtocolHeader, out var protocol)) context.Request.Protocol = protocol.ToString();
            var body = new LimitedBody(context.Request.Body, context.Request.ContentLength);
            context.Request.Body = body;
            context.Features.Set<IHttpMaxRequestBodySizeFeature>(body);
            context.Features.Set<IHttpMinRequestBodyDataRateFeature>(new MinRate(context.Request.Protocol, Rates));
            await nextMiddleware(context);
        });
        next(app);
    };

    /// <summary>Un cuerpo sin <c>Content-Length</c> (chunked), para probar el corte al leer de más y no el del encabezado.</summary>
    internal sealed class ChunkedContent : HttpContent
    {
        private readonly Stream _stream;

        public ChunkedContent(Stream stream, MediaTypeHeaderValue contentType)
        {
            _stream = stream;
            Headers.ContentType = contentType;
        }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => _stream.CopyToAsync(stream);

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _stream.Dispose();
            base.Dispose(disposing);
        }
    }

    private sealed class MinRate(string protocol, ConcurrentQueue<MinDataRate> rates) : IHttpMinRequestBodyDataRateFeature
    {
        private MinDataRate? _rate;

        public MinDataRate? MinDataRate
        {
            get => _rate;
            set
            {
                if (value is not null && (HttpProtocol.IsHttp2(protocol) || HttpProtocol.IsHttp3(protocol)))
                    throw new NotSupportedException(
                        "This feature is not supported for HTTP/2 and HTTP/3 requests except to disable it entirely by setting the rate to null.");
                _rate = value;
                if (value is not null) rates.Enqueue(value);
            }
        }
    }

    private sealed class LimitedBody(Stream inner, long? contentLength) : Stream, IHttpMaxRequestBodySizeFeature
    {
        private long _read;
        private long? _max = DefaultMaxRequestBodySize;
        private bool _started;

        public bool IsReadOnly => _started;

        public long? MaxRequestBodySize
        {
            get => _max;
            set
            {
                if (_started) throw new InvalidOperationException("The maximum request body size cannot be modified after the app has already started reading from the request body.");
                _max = value;
            }
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count) => Track(Start() ? inner.Read(buffer, offset, count) : 0);

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            Track(Start() ? await inner.ReadAsync(buffer, cancellationToken) : 0);

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        // Como Kestrel: un Content-Length que pasa el tope corta en la primera lectura, sin leer nada.
        private bool Start()
        {
            _started = true;
            if (contentLength > _max) throw TooLarge();
            return true;
        }

        private int Track(int read)
        {
            _read += read;
            if (_read > _max) throw TooLarge();
            return read;
        }

        private BadHttpRequestException TooLarge() =>
            new($"Request body too large. The max request body size is {_max} bytes.", StatusCodes.Status413PayloadTooLarge);
    }
}
