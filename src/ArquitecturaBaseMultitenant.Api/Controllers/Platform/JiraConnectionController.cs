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

/// <summary>Configuración de Jira independiente de la instalación de sus consumidores.</summary>
[ApiController]
[NoStore]
[Route("api/platform/settings/integrations/jira")]
[Tags("Configuración de Plataforma")]
[Access(Access.Platform)]
[HasPlatformPermission(PlatformPermissions.Settings.Manage)]
public sealed class JiraConnectionController(IJiraConnectionService service) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<JiraConnectionResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Get(CancellationToken ct) =>
        (await service.GetAsync(ct)).ToActionResult(this);

    [HttpPost("test")]
    [Idempotent]
    [ResponseVersion(nameof(JiraConnectionTestResponse.Version))]
    [ProducesResponseType<JiraConnectionTestResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(409)]
    [ProducesProblem(422)]
    [ProducesProblem(429)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Test([FromBody] TestJiraConnectionHttpRequest request, CancellationToken ct) =>
        (await service.TestAsync(request.ToModel(), ct)).ToActionResult(this);

    [HttpPut]
    [ResponseVersion(nameof(JiraConnectionResponse.Version))]
    [ProducesResponseType<JiraConnectionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Save([FromBody] SaveJiraConnectionHttpRequest request, CancellationToken ct) =>
        (await service.SaveAsync(request.ToModel(), ct)).ToActionResult(this);
}
