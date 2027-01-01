using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Procesa una captura ya aislada en su ámbito. El lector de la cola debe suprimir la captura recursiva.</summary>
internal sealed class HelpdeskFailureService(HelpdeskFailureWriter writer, HelpdeskSyncGuard guard,
    HelpdeskAvailability availability, IUnitOfWork unitOfWork, TimeProvider clock, ILogger<HelpdeskFailureService> logger,
    IHelpdeskIncidentProjectionService projection, IHelpdeskIncidentAutomation? automation = null)
    : IHelpdeskFailureService
{
    public Task<Result<HelpdeskFailureAction>> ConsumeAsync(HelpdeskFailure failure, CancellationToken ct) =>
        OperationLog.RunAsync<HelpdeskFailureAction>(logger, clock, "HelpdeskFailureConsume", async () =>
        {
            ct.ThrowIfCancellationRequested();
            var organization = failure.Key.OrganizationId;
            if (!await AvailableAsync(organization, ct)) return HelpdeskRequestErrors.NotFound;

            var saved = await unitOfWork.ExecuteInTransactionAsync<Result<HelpdeskFailureAction>>(async token =>
            {
                var action = await writer.ApplyAsync(failure, token);
                if (action == HelpdeskFailureAction.Reject || !await AvailableAsync(organization, token))
                    return HelpdeskRequestErrors.NotFound;
                token.ThrowIfCancellationRequested();
                return action;
            }, CommitPolicy.OnSuccess, ct);
            if (saved.IsSuccess && organization.HasValue && saved.Value is HelpdeskFailureAction.Create or HelpdeskFailureAction.Reopen)
            {
                var result = await projection.ProjectAsync(failure.Key, false, false, ct);
                if (result.IsFailure) return result.Error;
                if (result.Value is { } work)
                {
                    var published = await projection.ConfirmAsync(work, ct);
                    if (published.IsFailure) return published.Error;
                }
            }
            // Solo tras confirmar la captura y su proyección. Una interrupción la recupera la tarea diaria.
            if (automation is not null && saved.IsSuccess
                && saved.Value is HelpdeskFailureAction.Create or HelpdeskFailureAction.Count or HelpdeskFailureAction.Reopen
                && await AvailableAsync(organization, ct))
                await automation.AfterCommitAsync(failure.Key, ct);
            return saved;
        });

    private async Task<bool> AvailableAsync(Guid? organization, CancellationToken ct) =>
        availability.IsEnabled && organization != Guid.Empty && guard.TenantId == organization
        && (organization is null || await guard.IsEnabledAsync(ct) && guard.TenantId == organization);
}
