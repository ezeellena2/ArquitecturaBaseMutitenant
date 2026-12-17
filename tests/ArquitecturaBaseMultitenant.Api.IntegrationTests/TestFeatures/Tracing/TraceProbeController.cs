using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Tracing;

/// <summary>Encola un <see cref="NotifyAccountRecovery"/> dentro de un pedido, como lo hace un servicio (KAN-690).</summary>
[ApiController]
[AllowAnonymous]
[Route("test/trace")]
public sealed class TraceProbeController(IUnitOfWork unitOfWork, IMessageQueue queue) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Enqueue(CancellationToken ct)
    {
        var result = await unitOfWork.ExecuteInTransactionAsync(async inner =>
        {
            await queue.SendAsync(new NotifyAccountRecovery(), inner);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);
        return result.IsSuccess ? NoContent() : Problem();
    }
}
