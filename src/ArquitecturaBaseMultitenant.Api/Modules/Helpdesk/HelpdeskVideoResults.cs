using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Files;
using ArquitecturaBaseMultitenant.Api.Uploads;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Helpdesk;

/// <summary>El navegador conserva la prueba opaca solo en la ruta de la captura. Cada rango vuelve a pasar por D1.</summary>
internal static class HelpdeskVideoResults
{
    private const string CookieName = "__Secure-HelpdeskPlayback";
    private const string Suffix = "/playback";
    internal static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    internal static bool HasVideoProof(this ControllerBase controller, StoredFileVariant? variant) =>
        variant is null or StoredFileVariant.Content && controller.Request.Cookies.ContainsKey(CookieName);

    internal static async Task<IActionResult> UploadBlockAsync(this ControllerBase controller, IHelpdeskVideoUploadService service,
        Guid grantId, int index, CancellationToken ct)
    {
        var request = controller.Request;
        if (request.ContentLength > FileUploadGrant.BlockSize)
            return Result.Failure(HelpdeskRequestErrors.FileTooLarge).ToActionResult(controller);

        // La barrera multipart no consume el cuerpo binario. Tomamos el mismo lugar antes de leer el primer byte.
        var taken = await HelpdeskUploadSlotAttribute.TakeSlotAsync(controller.HttpContext.RequestServices, ct);
        if (taken.IsFailure) return Result.Failure(taken.Error).ToActionResult(controller);
        await using var lease = taken.Value;
        using var read = CancellationTokenSource.CreateLinkedTokenSource(ct, ((UploadLease)lease).LeaseLost);
        read.CancelAfter(TimeSpan.FromMinutes(2));
        try
        {
            return (await service.UploadAsync(grantId, index, request.Body, read.Token)).ToActionResult(controller);
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return Result.Failure(HelpdeskRequestErrors.FileTooLarge).ToActionResult(controller);
        }
        catch (OperationCanceledException) when (read.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            return Result.Failure(HelpdeskRequestErrors.UploadBusy).ToActionResult(controller);
        }
    }

    internal static async Task<IActionResult> IssueVideoAsync(this ControllerBase controller, IHelpdeskVideoPlaybackService service,
        Guid requestId, Guid fileId, TimeSpan lifetime, CancellationToken ct)
    {
        var request = controller.Request;
        controller.Response.Headers.CacheControl = "no-store";
        var path = request.PathBase.Add(request.Path).ToUriComponent().TrimEnd('/');
        if (path.Length <= Suffix.Length || !path.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase))
            return Result.Failure(HelpdeskRequestErrors.NotFound).ToActionResult(controller);

        var result = await service.IssueAsync(requestId, fileId, lifetime, ct);
        if (result.IsFailure) return Result.Failure(result.Error).ToActionResult(controller);
        ct.ThrowIfCancellationRequested();
        controller.Response.Cookies.Append(CookieName, result.Value.Proof, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            IsEssential = true,
            Path = path[..^Suffix.Length],
            Expires = new DateTimeOffset(result.Value.ExpiresAtUtc),
        });
        return controller.NoContent();
    }

    internal static async Task<IActionResult> OpenVideoAsync(this ControllerBase controller, IHelpdeskVideoPlaybackService service,
        Guid requestId, Guid fileId, CancellationToken ct)
    {
        controller.Response.Headers.CacheControl = "no-store";
        var proof = controller.Request.Cookies[CookieName];
        if (string.IsNullOrWhiteSpace(proof))
            return Result.Failure(HelpdeskRequestErrors.NotFound).ToActionResult(controller);
        return (await service.OpenAsync(requestId, fileId, proof, ct)).ToFileResult(controller);
    }
}
