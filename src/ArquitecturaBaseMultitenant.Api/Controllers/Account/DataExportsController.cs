using ArquitecturaBaseMultitenant.Api.Contracts.Account;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Files;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Controllers.Account;

/// <summary>La cuenta sale exclusivamente de la sesión, aun al abrir el enlace de un correo.</summary>
[ApiController]
[Route("api/me/data-export")]
[Access(Access.Consumer, Access.Business)]
[Tags("Account")]
public sealed class DataExportsController(IDataExportService service) : ControllerBase
{
    [HttpPost]
    [Idempotent]
    [ProducesResponseType<DataExportResponse>(StatusCodes.Status202Accepted)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RequestExport([FromBody] RequestDataExportHttpRequest request, CancellationToken ct) =>
        (await service.RequestAsync(new RequestDataExportRequest(request.ConfirmedEmail), ct)).ToAcceptedResult(this);

    [HttpGet("{id:guid}/download")]
    [ProducesResponseType<byte[]>(StatusCodes.Status200OK, "application/json")]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    [ProducesProblem(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Download(Guid id, CancellationToken ct) =>
        (await service.DownloadAsync(id, ct)).ToFileResult(this);
}
