using ArquitecturaBaseMultitenant.Api.Contracts.Account;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Controllers.Account;

/// <summary>
/// El historial de Novedades (N1), solo en Empresa y sin permiso propio: es de la persona y de su período de ahora. Cada área revisa
/// qué puede ver todavía. Lo ajeno, lo vencido y lo de antes de volver contestan lo mismo que lo que no existe.
/// </summary>
[ApiController]
[Route("api/notifications/entries")]
[Tags("Account")]
[Access(Access.Business)]
public sealed class NoticeEntriesController(INoticeHistoryService service) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<NoticeEntryListResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> List([FromQuery] NoticeEntriesHttpQuery query, CancellationToken cancellationToken) =>
        (await service.ListAsync(query.ToModel(), cancellationToken)).ToActionResult(this);

    [HttpGet("{id}")]
    [ProducesResponseType<NoticeEntryResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(string id, CancellationToken cancellationToken) =>
        (await service.GetAsync(id, cancellationToken)).ToActionResult(this);

    /// <summary>La deja en Guardadas. Repetirlo responde igual, y guardar no extiende cuándo se borra.</summary>
    [HttpPut("{id}/saved")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Save(string id, CancellationToken cancellationToken) =>
        (await service.SetSavedAsync(id, saved: true, cancellationToken)).ToActionResult(this);

    [HttpDelete("{id}/saved")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Unsave(string id, CancellationToken cancellationToken) =>
        (await service.SetSavedAsync(id, saved: false, cancellationToken)).ToActionResult(this);
}
