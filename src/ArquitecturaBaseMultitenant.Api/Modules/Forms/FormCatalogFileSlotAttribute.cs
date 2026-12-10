using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Uploads;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms;

/// <summary>Reserva el lugar de vista previa o aplicación de archivos de Catálogos antes de leer el formulario.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
internal sealed class FormCatalogFileSlotAttribute(FormWorkLeaseKind kind) : UploadSlotAttribute
{
    internal const string TimeoutPolicy = "FormCatalogFiles";

    public FormWorkLeaseKind Kind { get; } = kind;

    protected override long? MaxRequestBytes => SpreadsheetLimits.MaxRequestBytes;
    protected override Error TooLarge => FormCatalogImportErrors.FileTooLarge;
    protected override TimeSpan BodyTimeout(IServiceProvider services) =>
        services.GetRequiredService<IOptions<FormsOptions>>().Value.CatalogFiles.BodyTimeout;

    protected override Task<Result<IAsyncDisposable>> TakeAsync(IServiceProvider services, CancellationToken ct)
    {
        var personId = services.GetRequiredService<ICurrentUser>().UserId
            ?? throw new InvalidOperationException("A catalog file slot needs the person of the request.");
        return services.GetRequiredService<IFormWorkLease>().TryTakeAsync(personId, Kind, ct);
    }

    protected override IActionResult TimedOut(HttpContext http)
    {
        var problem = ProblemDetailsMapper.Create(ErrorType.Validation, ApiErrorCodes.InvalidRequest,
            ErrorTexts.Get(ApiErrorCodes.InvalidRequest), StatusCodes.Status408RequestTimeout);
        ProblemDetailsMapper.AddTraceId(problem, http);
        var result = new ObjectResult(problem) { StatusCode = StatusCodes.Status408RequestTimeout };
        result.ContentTypes.Add("application/problem+json");
        return result;
    }
}
