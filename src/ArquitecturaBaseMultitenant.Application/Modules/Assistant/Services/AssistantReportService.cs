using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Los reportes de los mensajes (ADR 0074, pilar 2), solo de quien pide: la tarjeta y la descarga vuelven a correr la consulta
/// guardada con los permisos de ahora, en un alcance de solo lectura nuevo. El de otra persona u organización es
/// <see cref="AssistantErrors.ReportNotFound"/>.
/// </summary>
internal sealed class AssistantReportService(IAssistantReportRepository reports, AssistantReportAvailabilityPolicy availability, AssistantReportSheetBuilder sheets,
    AssistantConversationPolicy policy, ICurrentUser user, ICapabilityReadOnlyScope readOnly, TimeProvider clock,
    ILogger<AssistantReportService> logger) : IAssistantReportService
{
    private static readonly JsonSerializerOptions RowJson = AssistantTurnJson.Options;

    public Task<Result<AssistantReportResponse>> GetAsync(Guid reportId, CancellationToken ct) =>
        OperationLog.RunAsync<AssistantReportResponse>(logger, clock, "AssistantReportGet", async () =>
        {
            var found = await FindAsync(reportId, ct);
            if (found.IsFailure) return found.Error;
            var report = found.Value;
            var (definition, reason) = await availability.CheckAsync(report, ct);
            if (definition is null || reason is not null) return Unavailable(report, definition, reason ?? AssistantReportUnavailableReason.Dataset);
            var result = await RunAsync(definition, report, new ReportRun(AssistantTechnicalLimits.QuickRows, Named: true), ct);
            if (result.IsFailure)
                return result.Error.Code == CapabilityErrors.NotAvailableCode
                    ? Unavailable(report, definition, AssistantReportUnavailableReason.Permission)
                    : result.Error;
            if (await availability.LostSubjectAsync(report, result.Value, ct)) return Unavailable(report, definition, AssistantReportUnavailableReason.Subject);
            var rows = result.Value.RowsForJson(definition)
                .Select(row => (IReadOnlyList<JsonElement>)[.. row.Select(value => JsonSerializer.SerializeToElement(value, RowJson))]);
            var canExport = await availability.CanExportAsync(definition, ct);
            return new AssistantReportResponse(report.Id, report.Dataset, report.DatasetVersion, Title(definition, report),
                AssistantReportBuilder.Columns(definition, result.Value, CultureInfo.CurrentUICulture), [.. rows], result.Value.TotalRows, null, canExport);
        });

    public Task<Result<AssistantFileResponse>> ExportAsync(Guid reportId, AssistantReportExportFormat? format, CancellationToken ct) =>
        OperationLog.RunAsync<AssistantFileResponse>(logger, clock, "AssistantReportExport", async () =>
        {
            var found = await FindAsync(reportId, ct);
            if (found.IsFailure) return found.Error;
            var report = found.Value;
            var (definition, reason) = await availability.CheckAsync(report, ct);
            if (definition is null || reason is not null) return AssistantErrors.ReportUnavailable(Wire(reason ?? AssistantReportUnavailableReason.Dataset));
            var result = await RunAsync(definition, report, new ReportRun(AssistantTechnicalLimits.ReportExportRows, WholeOnly: true, Named: true), ct);
            if (result.IsFailure)
                return result.Error.Code == CapabilityErrors.NotAvailableCode
                    ? AssistantErrors.ReportUnavailable(Wire(AssistantReportUnavailableReason.Permission))
                    : result.Error;
            // Las personas de todas las filas de la descarga, no solo las que vio el turno.
            if (await availability.LostSubjectAsync(report, result.Value, ct))
                return AssistantErrors.ReportUnavailable(Wire(AssistantReportUnavailableReason.Subject));
            // D4: se genera al momento con todas las filas; si pasa el tope, se pide filtrar más.
            if (result.Value.Truncated) return AssistantErrors.ReportTooManyRows(AssistantTechnicalLimits.ReportExportRows);
            return await sheets.BuildAsync(definition, result.Value, format ?? AssistantReportExportFormat.Xlsx, ct);
        });

    private async Task<Result<AssistantReportBase>> FindAsync(Guid reportId, CancellationToken ct)
    {
        var allowed = await policy.AuthorizeAsync(ct);
        if (allowed.IsFailure) return allowed.Error;
        var report = await reports.FindAsync(user.UserId ?? throw new InvalidOperationException("A session is required."),
            user.Access ?? throw new InvalidOperationException("An access is required."), reportId, ct);
        return report is null ? AssistantErrors.ReportNotFound : Result.Success(report);
    }

    private Task<Result<ReportResult>> RunAsync(ReportDatasetDefinition definition, AssistantReportBase report, ReportRun run, CancellationToken ct) =>
        readOnly.RunAsync<AssistantReportBuilder, Result<ReportResult>>(
            (inner, c) => inner.RunAsync(definition, AssistantReportBuilder.Restore(report), run, c), ct);

    private static AssistantReportResponse Unavailable(AssistantReportBase report, ReportDatasetDefinition? definition,
        AssistantReportUnavailableReason reason) => new(report.Id, report.Dataset, report.DatasetVersion,
        definition is null ? null : Title(definition, report), [], [], 0, reason);

    private static string Title(ReportDatasetDefinition definition, AssistantReportBase report) =>
        AssistantReportTitleBuilder.Title(definition, report, CultureInfo.CurrentUICulture);

    private static string Wire(AssistantReportUnavailableReason reason) => reason switch
    {
        AssistantReportUnavailableReason.Dataset => "dataset",
        AssistantReportUnavailableReason.Module => "module",
        AssistantReportUnavailableReason.Permission => "permission",
        _ => "subject",
    };
}
