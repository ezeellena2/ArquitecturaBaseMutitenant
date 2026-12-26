using ArquitecturaBaseMultitenant.Api.Contracts.Account;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.Profile;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Controllers.Account;

/// <summary>Entrega perfiles incluso si el acceso empresa está suspendido y delega la edición de preferencias globales.</summary>
[ApiController]
[Route("api/me")]
[Tags("Account")]
public sealed class MeController(IProfileService service) : ControllerBase
{
    [HttpGet]
    [Access(Access.Consumer, Access.Business, Access.Platform)]
    [IgnoresTenantAvailability("De acá sale el menú de perfiles: sin él no se puede pasar a otra organización ni a Personal.")]
    [ProducesResponseType<MeResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        (await service.GetAsync(cancellationToken)).ToActionResult(this);

    [HttpPut]
    [Access(Access.Consumer, Access.Business, Access.Platform)]
    [ProducesResponseType<VersionResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update([FromBody] UpdateMeHttpRequest request,
        CancellationToken cancellationToken) =>
        (await service.UpdateAsync(new UpdateMeRequest(TextNormalizer.CleanName(request.FirstName),
            TextNormalizer.CleanName(request.LastName), request.Culture,
            request.TimeZoneId, request.Version), cancellationToken)).ToActionResult(this);
}
