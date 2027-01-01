using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Services.Platform;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Guarda los topes y el evento del operador en la misma transacción de Plataforma.</summary>
internal sealed class HelpdeskSettingsService(IHelpdeskSettingsReader reader, IHelpdeskSettingsRepository repository,
    IUnitOfWork unitOfWork, IRequestValidator validator, PlatformSettingsAuditWriter audit, TimeProvider clock,
    ILogger<HelpdeskSettingsService> logger) : IHelpdeskSettingsService
{
    public Task<Result<HelpdeskSettingsResponse>> GetAsync(CancellationToken ct) =>
        OperationLog.RunAsync<HelpdeskSettingsResponse>(logger, clock, "HelpdeskSettingsGet", async () =>
            await reader.FindAsync(ct) ?? Response(HelpdeskSettings.Create()));

    public Task<Result<HelpdeskSettingsResponse>> UpdateAsync(UpdateHelpdeskSettingsRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<HelpdeskSettingsResponse>(logger, clock, "HelpdeskSettingsUpdate", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            var saved = await unitOfWork.ExecuteInTransactionAsync<Result<HelpdeskSettings>>(async token =>
            {
                var existing = await repository.GetForUpdateAsync(request.Version!.Value, token);
                var row = existing ?? HelpdeskSettings.Create();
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
                audit.Record(request.Reason!, changes);
                return row;
            }, CommitPolicy.OnSuccess, ct);
            // La versión la trae el guardado. Una segunda lectura podría devolver la edición de otro operador.
            return saved.IsSuccess ? Response(saved.Value) : saved.Error;
        });

    private static HelpdeskSettingsResponse Response(HelpdeskSettings row) => new(row.RequestsPerHour, row.MaxCaptures,
        row.MaxCaptureMegabytes, row.ClosedRetentionDays, row.InactiveRetentionDays, row.Version, row.ConfirmationDays,
        row.DailyIncidentLimit, row.VideoMaxBytes, row.VideoMaxDurationSeconds, row.VideoGrantsPerHour);
}
