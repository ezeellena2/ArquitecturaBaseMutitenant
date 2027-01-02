using System.Globalization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace ArquitecturaBaseMultitenant.Api.Files;

/// <summary>Las cabeceras comunes de toda entrega de un archivo privado, adjunto, en línea o revalidado.</summary>
internal static class StoredFileResults
{
    internal static IActionResult ToFileResult(this Result<StoredFileResponse> result, ControllerBase controller) =>
        result.IsFailure
            ? result.ToActionResult(controller)
            : File(controller, result.Value.Content, result.Value.MediaType, result.Value.FileName, result.Value.Delivery);

    internal static IActionResult ToFileResult<T>(this Result<T> result, ControllerBase controller)
        where T : IGeneratedFileResponse =>
        result.IsFailure
            ? result.ToActionResult(controller)
            : File(controller, result.Value.Content, result.Value.MediaType, result.Value.FileName, StoredFileDelivery.Attachment);

    /// <summary>
    /// Una imagen que se ve en cada pantalla: el navegador la guarda y vuelve a preguntar. La clave cambia con la imagen, así
    /// que alcanza para responder 304.
    /// </summary>
    internal static IActionResult ToRevalidatedImageResult(this Result<StoredFileResponse> result, ControllerBase controller, Guid key)
    {
        if (result.IsFailure) return result.ToActionResult(controller);
        var file = File(controller, result.Value.Content, result.Value.MediaType, result.Value.FileName, StoredFileDelivery.Inline);
        controller.Response.Headers.CacheControl = "private, no-cache";
        file.EntityTag = new EntityTagHeaderValue("\"" + key.ToString("N", CultureInfo.InvariantCulture) + "\"");
        return file;
    }

    private static FileStreamResult File(ControllerBase controller, Stream content, string mediaType, string fileName,
        StoredFileDelivery delivery)
    {
        controller.Response.Headers.CacheControl = "no-store";
        controller.Response.Headers.XContentTypeOptions = "nosniff";
        if (delivery == StoredFileDelivery.Attachment)
            return controller.File(content, mediaType, fileName, enableRangeProcessing: false);

        controller.Response.GetTypedHeaders().ContentDisposition = new ContentDispositionHeaderValue("inline")
        {
            FileNameStar = fileName,
        };
        return new FileStreamResult(content, mediaType)
        {
            EnableRangeProcessing = delivery == StoredFileDelivery.InlineWithRanges && content.CanSeek,
        };
    }
}
