using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Server.Kestrel.Core.Features;
using Microsoft.Extensions.Options;
using MinDataRate = Microsoft.AspNetCore.Server.Kestrel.Core.MinDataRate;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms;

/// <summary>
/// La barrera de las dos rutas multipart de los catálogos, la vista previa y aplicar (C11, KAN-146 y KAN-147). Corre después de la
/// sesión, de la funcionalidad y del permiso, y antes de lo que lee el cuerpo: la idempotencia, que arma su huella con el formulario,
/// y el enlace de <c>[FromForm]</c>. Sin lugar no se lee el archivo: la persona con otra operación de archivo en curso recibe
/// 409 Busy, y la organización o la instalación sin lugar, 429 TooManyAtOnce con <c>Retry-After</c>. Con lugar tomado, fija una
/// velocidad mínima de subida, lee el formulario con su plazo (<c>Forms:CatalogFiles:BodyTimeout</c>) y convierte los rechazos por
/// tamaño del cuerpo o del multipart en 413 <c>Forms.CatalogImport.FileInvalid</c> en el campo <c>file</c>. La barrera se suelta al
/// terminar el pedido, como sea que termine. Exportar no lee un cuerpo y la toma en su servicio.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
internal sealed class FormCatalogFileSlotAttribute(FormWorkLeaseKind kind) : Attribute, IAsyncResourceFilter, IOrderedFilter
{
    internal const string TimeoutPolicy = "FormCatalogFiles";

    public FormWorkLeaseKind Kind { get; } = kind;

    // Antes de la idempotencia (orden 0), que lee el formulario para su huella.
    public int Order => -2000;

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
            var personId = services.GetRequiredService<ICurrentUser>().UserId
                ?? throw new InvalidOperationException("A catalog file slot needs the person of the request.");
            var taken = await services.GetRequiredService<IFormWorkLease>().TryTakeAsync(personId, Kind, http.RequestAborted);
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
                rate.MinDataRate = new MinDataRate(FormCatalogLimits.MinUploadBytesPerSecond, FormCatalogLimits.MinUploadGracePeriod);

            switch (await ReadBodyAsync(http, services))
            {
                case BodyReadStatus.TooLarge:
                    context.Result = FilterProblemResult.From(http, FormCatalogImportErrors.FileTooLarge);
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
    private static async Task<BodyReadStatus> ReadBodyAsync(HttpContext http, IServiceProvider services)
    {
        if (http.Request.ContentLength > SpreadsheetLimits.MaxRequestBytes) return BodyReadStatus.TooLarge;

        var timeout = services.GetRequiredService<IOptions<FormsOptions>>().Value.CatalogFiles.BodyTimeout;
        using var deadline = new CancellationTokenSource(timeout, services.GetRequiredService<TimeProvider>());
        // Con el cuerpo guardado desde el primer byte, la idempotencia vuelve al principio y su huella cubre el pedido entero,
        // también el de un multipart mal formado que esta lectura ya recorrió.
        http.Request.EnableBuffering();
        var body = new DeadlineBody(http.Request.Body, deadline.Token, http.RequestAborted);
        http.Request.Body = body;
        try
        {
            await http.Request.ReadFormAsync(CancellationToken.None);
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
        catch (Exception exception) when (exception is InvalidDataException or IOException)
        {
            // Un multipart mal formado queda para la idempotencia y el enlace, que responden como siempre.
        }
        finally
        {
            // El formulario ya quedó leído: lo que lea después la acción no depende del plazo.
            body.Disarm();
        }
        return BodyReadStatus.Read;
    }

    private static bool IsBodySizeLimit(InvalidDataException exception) =>
        exception.Message.Contains("length limit", StringComparison.OrdinalIgnoreCase);

    private static ObjectResult TimedOut(HttpContext http)
    {
        var problem = ProblemDetailsMapper.Create(ErrorType.Validation, ApiErrorCodes.InvalidRequest,
            ErrorTexts.Get(ApiErrorCodes.InvalidRequest), StatusCodes.Status408RequestTimeout);
        ProblemDetailsMapper.AddTraceId(problem, http);
        var result = new ObjectResult(problem) { StatusCode = StatusCodes.Status408RequestTimeout };
        result.ContentTypes.Add("application/problem+json");
        return result;
    }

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
