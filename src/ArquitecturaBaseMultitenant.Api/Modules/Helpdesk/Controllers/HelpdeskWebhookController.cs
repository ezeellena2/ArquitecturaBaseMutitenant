using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Features;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.RateLimiting;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Controllers;

/// <summary>Pasa al servicio los bytes del pedido sin deserializarlos antes de validar la firma.</summary>
[ApiController]
[Route("webhooks/helpdesk/jira")]
[Tags("Soporte")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[AllowAnonymous]
[InstalledModuleRoute(HelpdeskApiModule.WebhookRoute)]
public sealed class HelpdeskWebhookController(IHelpdeskWebhookService service) : ControllerBase
{
    [HttpPost]
    [RequestSizeLimit(IHelpdeskWebhookReader.MaximumBytes)]
    [RateLimit(RateLimitProfile.Ip)]
    [ProducesResponseType(204)]
    [ProducesProblem(401)]
    [ProducesProblem(404)]
    [ProducesProblem(413)]
    [ProducesProblem(429)]
    [ProducesProblem(503)]
    public async Task<IActionResult> Receive([FromHeader(Name = "X-Hub-Signature")] string? signature, CancellationToken ct)
    {
        try
        {
            var result = await service.ReceiveAsync(Request.Body, Request.Headers["X-Hub-Signature"].Count == 1 ? signature : null, ct);
            return result.ToActionResult(this);
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return Result.Failure(HelpdeskRequestErrors.WebhookPayloadTooLarge).ToActionResult(this);
        }
    }
}
