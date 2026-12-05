using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms;

/// <summary>
/// Los archivos de Formularios: la exportación y la plantilla de los catálogos (C10) y el Excel de las respuestas (E15, B8). El
/// archivo va adjunto con su nombre en UTF-8, sin guardarse en el navegador ni adivinar su tipo.
/// </summary>
internal static class FormFileResults
{
    internal static IActionResult ToFileResult(this Result<FormCatalogFileResponse> result, ControllerBase controller) =>
        result.IsFailure
            ? result.ToActionResult(controller)
            : File(controller, result.Value.Content, result.Value.MediaType, result.Value.FileName);

    internal static IActionResult ToFileResult(this Result<FormRecordFileResponse> result, ControllerBase controller) =>
        result.IsFailure
            ? result.ToActionResult(controller)
            : File(controller, result.Value.Content, result.Value.MediaType, result.Value.FileName);

    private static FileStreamResult File(ControllerBase controller, Stream content, string mediaType, string fileName)
    {
        controller.Response.Headers.CacheControl = "no-store";
        controller.Response.Headers.XContentTypeOptions = "nosniff";
        return controller.File(content, mediaType, fileName, enableRangeProcessing: false);
    }
}
