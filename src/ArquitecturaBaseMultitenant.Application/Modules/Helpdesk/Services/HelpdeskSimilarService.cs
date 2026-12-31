using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Solo ofrece coincidencias si la misma membresía sigue pudiendo crear pedidos al terminar la búsqueda.</summary>
internal sealed class HelpdeskSimilarService(HelpdeskAccessGuard access, IHelpdeskSimilarReader reader,
    IRequestValidator validator, TimeProvider clock, ILogger<HelpdeskSimilarService> logger) : IHelpdeskSimilarService
{
    public Task<Result<HelpdeskSimilarResponse>> SearchAsync(HelpdeskSimilarRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<HelpdeskSimilarResponse>(logger, clock, "HelpdeskSimilarSearch", async () =>
        {
            var actor = await access.CheckRequesterAsync(ct);
            if (actor.IsFailure) return actor.Error;
            if (await validator.ValidateAsync(request, ct) is { } error) return error;
            var items = await reader.ListAsync(request.Title!, ct);
            var current = await access.CheckRequesterAsync(ct);
            if (current.IsFailure) return current.Error;
            if (!current.Value.SamePeriod(actor.Value)) return HelpdeskRequestErrors.NotFound;
            return new HelpdeskSimilarResponse(items.Select(row =>
                new HelpdeskSimilarItem(row.Id, row.Number, row.Title, row.Status)).ToArray());
        });
}
