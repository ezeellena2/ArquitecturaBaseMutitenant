using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.Contracts.Platform;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Hosting;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Controllers.Platform;

/// <summary>Conexión común de OpenRouter a cargo de Plataforma, independiente de los módulos que la usan. Nunca devuelve la clave.</summary>
[ApiController]
[NoStore]
[Route("api/platform/settings/integrations/openrouter")]
[Tags("Configuración de Plataforma")]
[Access(Access.Platform)]
[HasPlatformPermission(PlatformPermissions.Settings.Manage)]
public sealed class OpenRouterConnectionController(IOpenRouterConnectionService service) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<OpenRouterConnectionResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Get(CancellationToken ct) =>
        (await service.GetAsync(ct)).ToActionResult(this);

    [HttpPost("test")]
    [Idempotent]
    [ResponseVersion(nameof(OpenRouterConnectionTestResponse.Version))]
    [ProducesResponseType<OpenRouterConnectionTestResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(409)]
    [ProducesProblem(422)]
    [ProducesProblem(429)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Test([FromBody] TestOpenRouterConnectionHttpRequest request, CancellationToken ct) =>
        (await service.TestAsync(request.ToModel(), ct)).ToActionResult(this);

    [HttpPut]
    [ResponseVersion(nameof(OpenRouterConnectionResponse.Version))]
    [ProducesResponseType<OpenRouterConnectionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Save([FromBody] SaveOpenRouterConnectionHttpRequest request, CancellationToken ct) =>
        (await service.SaveAsync(request.ToModel(), ct)).ToActionResult(this);
}
