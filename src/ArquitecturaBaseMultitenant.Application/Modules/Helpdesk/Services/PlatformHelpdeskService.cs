using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Solo el mismo operador autorizado al iniciar y al entregar puede leer filas y contadores.</summary>
internal sealed class PlatformHelpdeskService(PlatformHelpdeskAccessGuard access, IPlatformHelpdeskReader reader,
    IRequestValidator validator, TimeProvider clock, ILogger<PlatformHelpdeskService> logger) : IPlatformHelpdeskService
{
    public Task<Result<PlatformHelpdeskPageResponse>> ListAsync(PlatformHelpdeskQuery query, CancellationToken ct) =>
        OperationLog.RunAsync<PlatformHelpdeskPageResponse>(logger, clock, "PlatformHelpdeskList", async () =>
        {
            var actor = await access.CheckAsync(ct);
            if (actor.IsFailure) return actor.Error;
            if (await validator.ValidateAsync(query, ct) is { } invalid) return invalid;
            var page = await reader.ListAsync(query, ct);
            var current = await access.CheckAsync(ct);
            if (current.IsFailure) return current.Error;
            if (actor.Value != current.Value) return HelpdeskAccessGuard.Forbidden;
            return page;
        });
}
