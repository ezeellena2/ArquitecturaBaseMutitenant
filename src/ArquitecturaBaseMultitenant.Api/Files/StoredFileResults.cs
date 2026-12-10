using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace ArquitecturaBaseMultitenant.Api.Files;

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
