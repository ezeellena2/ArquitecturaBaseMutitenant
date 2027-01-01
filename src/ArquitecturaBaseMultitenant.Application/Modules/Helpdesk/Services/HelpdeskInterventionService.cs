using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;
using Scope = ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services.HelpdeskInterventionGuard.AccessScope;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Reconstruye la oferta en cada petición. Jira se consulta fuera de la transacción y no recibe escrituras directas.</summary>
internal sealed class HelpdeskInterventionService(HelpdeskInterventionGuard guard, IHelpdeskInboxRepository inbox,
    IHelpdeskInterventionClient jira, HelpdeskInterventionWriter writer, IRequestValidator validator,
    IUnitOfWork unitOfWork, ILogger<HelpdeskInterventionService> logger, TimeProvider clock) : IHelpdeskInterventionService
{
    public Task<Result<HelpdeskInterventionResponse>> GetAsync(Guid id, CancellationToken ct) =>
        OperationLog.RunAsync<HelpdeskInterventionResponse>(logger, clock, "GetHelpdeskIntervention", () =>
            guard.RunAsync<HelpdeskInterventionResponse>(id, false, async scope =>
            {
                var offer = await FindAsync(scope, null, ct);
                if (offer.IsFailure) return offer.Error;
                var value = offer.Value;
                return new HelpdeskInterventionResponse(value.Action, value.Version,
                    value.Choices.Select(x => new HelpdeskInterventionCandidate(x.Key, x.CreatedAtUtc)).ToArray());
            }, ct));

    public Task<Result> ApplyAsync(Guid id, HelpdeskInterventionRequest request, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "ApplyHelpdeskIntervention", async () =>
            (Result)await guard.RunAsync<bool>(id, true, async scope =>
            {
                if (await validator.ValidateAsync(request, ct) is { } error) return error;
                if (request.Action is not ("Link" or "Resume") || request.Action == "Resume" && request.Key is not null)
                    return RequestErrors.InvalidRequest;
                var offer = await FindAsync(scope, request.Version, ct);
                if (offer.IsFailure) return offer.Error;
                if (request.Action != offer.Value.Action) return RequestErrors.ConcurrencyConflict;
                var match = offer.Value.Choices.SingleOrDefault(x => x.Key == request.Key);
                if (request.Action == "Link" && match is null) return RequestErrors.ConcurrencyConflict;
                return await unitOfWork.ExecuteInTransactionAsync(
                    token => writer.ApplyAsync(scope, request, match, token), CommitPolicy.OnSuccess, ct);
            }, ct));

    private async Task<Result<Offer>> FindAsync(Scope scope, uint? expected, CancellationToken ct)
    {
        var ticket = scope.Ticket;
        var row = await inbox.ReadRequestAsync(ticket.Id, ct);
        if (row is null || row.TenantId != ticket.OrganizationId || (row.Visibility == HelpdeskVisibility.Private) != ticket.IsPrivate)
            return HelpdeskRequestErrors.NotFound;
        var access = await guard.RecheckAsync(scope, ct);
        if (access.IsFailure) return access.Error;
        if (!row.CanIntervene() || expected.HasValue && row.Version != expected)
            return RequestErrors.ConcurrencyConflict;

        // Un vínculo conocido solo admite releer su propio ticket, nunca buscar otro para reemplazarlo.
        IReadOnlyList<HelpdeskInterventionMatch>? matches = row.JiraId is null
            ? await jira.FindMatchesAsync(new(ticket.OrganizationId, ticket.Id), ct) : [];
        var current = await inbox.ReadRequestAsync(ticket.Id, ct);
        var recheck = await guard.RecheckAsync(scope, ct);
        if (recheck.IsFailure) return recheck.Error;
        if (current is null || current.TenantId != ticket.OrganizationId) return HelpdeskRequestErrors.NotFound;
        if (current.Version != row.Version) return RequestErrors.ConcurrencyConflict;
        if (matches is null) return Error.ServiceUnavailable("Http.ServiceUnavailable", "Unable to confirm support delivery.");
        if (matches.Count > 1) return new Offer("Link", row.Version, matches);
        if (row.DeliveryState != HelpdeskDeliveryState.Stopped) return RequestErrors.ConcurrencyConflict;
        return new Offer("Resume", row.Version, []);
    }

    private sealed record Offer(string Action, uint Version, IReadOnlyList<HelpdeskInterventionMatch> Choices);
}
