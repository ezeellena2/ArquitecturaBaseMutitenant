using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Files;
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
