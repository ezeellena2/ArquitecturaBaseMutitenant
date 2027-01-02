using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Services.Platform;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Guarda los topes y el evento del operador en la misma transacción de Plataforma.</summary>
internal sealed class HelpdeskSettingsService(IHelpdeskSettingsReader reader, IHelpdeskSettingsRepository repository,
    IUnitOfWork unitOfWork, IRequestValidator validator, PlatformSettingsAuditWriter audit, TimeProvider clock,
    ILogger<HelpdeskSettingsService> logger, HelpdeskClassificationSettingsWriter? classification = null,
    IHelpdeskClassificationIssueReader? issues = null) : IHelpdeskSettingsService
{
    public Task<Result<HelpdeskSettingsResponse>> GetAsync(CancellationToken ct) =>
        OperationLog.RunAsync<HelpdeskSettingsResponse>(logger, clock, "HelpdeskSettingsGet", async () =>
        {
            if (classification is null) return WithTools(await reader.FindAsync(ct) ?? Response(HelpdeskSettings.Create()));
            var access = await classification.AuthorizeAsync(ct);
            if (access.IsFailure) return access.Error;
            var settings = await reader.FindAsync(ct) ?? Response(HelpdeskSettings.Create());
            var current = await classification.PrepareAsync(access.Value, settings.Version, null, ct);
            if (current.IsFailure) return current.Error;
            return await DeliverAsync(access.Value, settings, current.Value.After, ct);
        });

    public Task<Result<HelpdeskSettingsResponse>> UpdateAsync(UpdateHelpdeskSettingsRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<HelpdeskSettingsResponse>(logger, clock, "HelpdeskSettingsUpdate", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            OpenRouterConnectionGuard.Actor? actor = null;
            if (classification is not null)
            {
                var access = await classification.AuthorizeAsync(ct);
                if (access.IsFailure) return access.Error;
                actor = access.Value;
            }
            else if (request.DailyClassificationBudget is not null || request.MonthlyClassificationBudget is not null)
                return RequestErrors.InvalidRequest;

            HelpdeskClassificationSettingsWriter.Change? budgets = null;
            var saved = await unitOfWork.ExecuteInTransactionAsync<Result<HelpdeskSettings>>(async token =>
            {
                var existing = await repository.GetForUpdateAsync(request.Version!.Value, token);
                var row = existing ?? HelpdeskSettings.Create();
                if (classification is not null)
                {
                    var prepared = await classification.PrepareAsync(actor!, row.Version, request, token);
                    if (prepared.IsFailure) return prepared.Error;
                    budgets = prepared.Value;
                }
                var before = Response(row);
                var updated = row.Update(request.RequestsPerHour!.Value, request.MaxCaptures!.Value,
                    request.MaxCaptureMegabytes!.Value, request.ClosedRetentionDays!.Value, request.InactiveRetentionDays!.Value,
                    request.ConfirmationDays, request.DailyIncidentLimit,
                    request.VideoMaxBytes, request.VideoMaxDurationSeconds, request.VideoGrantsPerHour);
                if (updated.IsFailure) return updated.Error;

                if (existing is null) repository.Add(row); else repository.MarkUpdated(row);
                var changes = new SecurityEventChanges();
                changes.AddCount("helpdeskRequestsPerHour", before.RequestsPerHour, row.RequestsPerHour);
                changes.AddCount("helpdeskMaxCaptures", before.MaxCaptures, row.MaxCaptures);
                changes.AddCount("helpdeskMaxCaptureMegabytes", before.MaxCaptureMegabytes, row.MaxCaptureMegabytes);
                changes.AddCount("helpdeskClosedRetentionDays", before.ClosedRetentionDays, row.ClosedRetentionDays);
                changes.AddCount("helpdeskConfirmationDays", before.ConfirmationDays, row.ConfirmationDays);
                changes.AddCount("helpdeskDailyIncidentLimit", before.DailyIncidentLimit, row.DailyIncidentLimit);
                changes.AddCount("helpdeskInactiveRetentionDays", before.InactiveRetentionDays, row.InactiveRetentionDays);
                changes.AddCount("helpdeskVideoMaxBytes", before.VideoMaxBytes, row.VideoMaxBytes);
                changes.AddCount("helpdeskVideoMaxDurationSeconds", before.VideoMaxDurationSeconds, row.VideoMaxDurationSeconds);
                changes.AddCount("helpdeskVideoGrantsPerHour", before.VideoGrantsPerHour, row.VideoGrantsPerHour);
                if (budgets is not null) classification!.Apply(row, budgets, changes);
                audit.Record(request.Reason!, changes);
                return row;
            }, CommitPolicy.OnSuccess, ct);
            // La versión la trae el guardado. Una segunda lectura podría devolver la edición de otro operador.
            if (saved.IsFailure) return saved.Error;
            if (classification is null) return WithTools(Response(saved.Value));
            return await DeliverAsync(actor!, Response(saved.Value), budgets?.After, ct);
        });

    private HelpdeskSettingsResponse WithTools(HelpdeskSettingsResponse settings) => settings with { VideoTools = reader.VideoTools };

    // La consulta a Jira puede demorar: el permiso se comprueba después, al entregar.
    private async Task<Result<HelpdeskSettingsResponse>> DeliverAsync(OpenRouterConnectionGuard.Actor actor,
        HelpdeskSettingsResponse settings, HelpdeskClassificationSettingsRow? budgets, CancellationToken ct)
    {
        var active = budgets is { Daily.Amount: > 0, Monthly.Amount: > 0 };
        var issue = active && issues is not null ? await issues.FindAsync(ct) : null;
        var delivery = await classification!.AuthorizeAsync(ct, actor);
        return delivery.IsSuccess ? WithBudgets(WithTools(settings), budgets) with { ClassificationIssue = issue } : delivery.Error;
    }

    private static HelpdeskSettingsResponse WithBudgets(HelpdeskSettingsResponse settings, HelpdeskClassificationSettingsRow? budgets) =>
        settings with
        {
            ClassificationCurrency = budgets?.Currency.Value,
            DailyClassificationBudget = budgets?.Daily,
            MonthlyClassificationBudget = budgets?.Monthly,
        };

    private static HelpdeskSettingsResponse Response(HelpdeskSettings row) => new(row.RequestsPerHour, row.MaxCaptures,
        row.MaxCaptureMegabytes, row.ClosedRetentionDays, row.InactiveRetentionDays, row.Version, row.ConfirmationDays,
        row.DailyIncidentLimit, row.VideoMaxBytes, row.VideoMaxDurationSeconds, row.VideoGrantsPerHour);
}
