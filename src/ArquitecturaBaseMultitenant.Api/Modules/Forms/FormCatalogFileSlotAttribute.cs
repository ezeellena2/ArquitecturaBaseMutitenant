using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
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
        catch (OperationCanceledException) when (http.RequestAborted.IsCancellationRequested)
        {
            // Quien subía cortó o venció el RequestTimeout: la barrera ya se soltó.
            context.Result = new EmptyResult();
        }
    }

    private static async Task<BodyReadStatus> ReadBodyAsync(HttpContext http, IServiceProvider services)
    {
        if (http.Request.ContentLength > SpreadsheetLimits.MaxRequestBytes) return BodyReadStatus.TooLarge;

        var timeout = services.GetRequiredService<IOptions<FormsOptions>>().Value.CatalogFiles.BodyTimeout;
        using var deadline = new CancellationTokenSource(timeout, services.GetRequiredService<TimeProvider>());
        using var body = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token, http.RequestAborted);
        try
        {
            await http.Request.ReadFormAsync(body.Token);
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
}
