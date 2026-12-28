using System.Runtime.CompilerServices;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// El Excel de las respuestas (E15, B8, KAN-839), sin trabajos de fondo: valida, arma el esquema y decide los filtros y el orden
/// como la planilla (<see cref="FormRecordQueryResolver"/>); después toma la barrera de la persona en el carril <c>Records</c>,
/// sin esperar (una vista previa de catálogo no la frena, ni ella a la vista previa, pero las dos cuentan en los lugares de la
/// organización y de la instalación). Lee hasta 10.001 ids ordenados, comprueba cuántas filas se escribirán e hidrata por tandas
/// acotadas mientras el escritor vuelca la hoja por partes a un archivo temporal, dentro de <c>Forms:RecordExports:Budget</c>.
/// Solo lee, cierra el temporal si vence el plazo o se revoca el permiso y suelta la barrera al terminar o al fallar. Los logs
/// no llevan filtros, valores ni personas.
/// </summary>
internal sealed class FormRecordExportService(
    FormRecordQueryResolver resolver,
    IFormRecordReader reader,
    FormRecordRowBuilder rowBuilder,
    FormRecordSheetBuilder sheets,
    IFormRecordSpreadsheet spreadsheet,
    FormExportAccessGuard exportAccess,
    IOptions<FormsOptions> options,
    IRequestValidator validator,
    TimeProvider clock,
    ILogger<FormRecordExportService> logger) : IFormRecordExportService
{
    internal const int BatchSize = 1_000;
    internal const int MaxBatchRows = 2_000;
    internal const int MaxBatchValues = 5_000;
    internal const int MinBatchSize = 100;

    public Task<Result<FormRecordFileResponse>> ExportAsync(Guid formId, ExportFormRecordsRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<FormRecordFileResponse>(logger, clock, "ExportFormRecords", async () =>
        {
            var sheet = request.Sheet;
            if (await validator.ValidateAsync(sheet, cancellationToken) is { } invalidSheet) return invalidSheet;
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            if (await resolver.LoadSchemaAsync(formId, cancellationToken) is not { } schema) return FormDefinitionErrors.NotFound;
            var decided = await resolver.DecideAsync(schema, request.Filters, sheet, zoneWanted: true, cancellationToken);
            if (decided.IsFailure) return decided.Error;

            var lease = await exportAccess.TryTakeAsync(FormWorkLeaseKind.RecordExport, cancellationToken);
            if (lease.IsFailure) return lease.Error;
            await using (lease.Value)
            {
                var query = decided.Value.Query with { IncludeVoided = request.IncludeVoided };
                return await WriteAsync(schema, decided.Value with { Query = query }, request, cancellationToken);
            }
        });
    }

    // Lee y escribe dentro del presupuesto: pasado el plazo (antes de cada lote o al terminar de guardar), corta y responde TimedOut.
    private async Task<Result<FormRecordFileResponse>> WriteAsync(FormRecordSchema schema, FormRecordDecidedQuery decided,
        ExportFormRecordsRequest request, CancellationToken ct)
    {
        var limit = options.Value.RecordExports.Budget;
        using var budget = new CancellationTokenSource(limit, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, budget.Token);
        var started = clock.GetTimestamp();
        try
        {
            var itemBlocks = FormRecordSheetBuilder.ItemBlocks(schema, request);
            var ids = await reader.ListExportIdsAsync(decided.Query, FormLimits.MaxExportRecords + 1, itemBlocks, linked.Token);
            if (ids.Count > FormLimits.MaxExportRecords) return FormRecordExportErrors.TooMany;
            if (!FitsRowLimit(ids)) return FormRecordExportErrors.TooManyRows;

            var sheet = await sheets.CreateAsync(schema, request.Columns ?? FormRecordExportColumns.All, request.VisibleKeys,
                ids.Any(id => id.RespondentKind == FormRespondentKind.Contact), decided.TimeZoneId ?? TimeZoneInfo.Utc.Id,
                itemBlocks, linked.Token);
            var budgetLeft = () => clock.GetElapsedTime(started) < limit;
            var content = await spreadsheet.WriteAsync(sheet.Layout,
                RowsAsync(schema, decided.Query, ids, sheet, itemBlocks.Length > 0, budgetLeft, budget, linked.Token), linked.Token);
            try
            {
                // Cerrar el paquete no se corta: si el plazo venció ahí, el archivo llegó tarde, se descarta y también es TimedOut.
                if (!budgetLeft()) await budget.CancelAsync();
                linked.Token.ThrowIfCancellationRequested();
                var access = await exportAccess.CheckAsync(Permissions.Forms.RecordsExport, linked.Token);
                if (access.IsFailure)
                {
                    await content.DisposeAsync();
                    return access.Error;
                }

                return new FormRecordFileResponse(content, FormCatalogExportBuilder.MediaType, sheet.FileName);
            }
            catch
            {
                await content.DisposeAsync();
                throw;
            }
        }
        catch (OperationCanceledException) when (budget.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            return FormRecordExportErrors.TimedOut;
        }
    }

    internal static bool FitsRowLimit(IReadOnlyList<FormRecordExportIdRow> ids) =>
        ids.Sum(id => Math.Max(1, id.ItemCount)) <= FormLimits.MaxExportRows;

    // Parte los ids respetando el orden estable: hasta 1.000 respuestas, acotadas también por preguntas y filas estimadas (ítems).
    internal static IEnumerable<Guid[]> ChunkIds(IReadOnlyList<FormRecordExportIdRow> ids, int questionCount = 1)
    {
        var maxRecords = Math.Clamp(MaxBatchValues / Math.Max(1, questionCount), MinBatchSize, BatchSize);
        var batch = new List<Guid>(Math.Min(ids.Count, maxRecords));
        var rows = 0;
        foreach (var id in ids)
        {
            var estimated = Math.Max(1, id.ItemCount);
            if (batch.Count > 0 && (batch.Count >= maxRecords || rows + estimated > MaxBatchRows))
            {
                yield return [.. batch];
                batch.Clear();
                rows = 0;
            }

            batch.Add(id.Id);
            rows += estimated;
        }

        if (batch.Count > 0) yield return [.. batch];
    }

    // Las tandas salen en el orden estable de los ids, con lecturas en bloque de respuestas, valores, archivos y nombres.
    private async IAsyncEnumerable<IReadOnlyList<FormRecordCell>> RowsAsync(FormRecordSchema schema, FormRecordQuery query,
        IReadOnlyList<FormRecordExportIdRow> ids, FormRecordSheet sheet, bool withItems, Func<bool> budgetLeft, CancellationTokenSource budget,
        [EnumeratorCancellation] CancellationToken ct)
    {
        foreach (var recordIds in ChunkIds(ids, schema.Questions.Count))
        {
            if (!budgetLeft()) await budget.CancelAsync();
            ct.ThrowIfCancellationRequested();
            var responses = await LoadBatchAsync(schema, query, recordIds, withItems, ct);
            foreach (var row in responses.SelectMany(sheet.Rows)) yield return row;
        }
    }

    private async Task<IEnumerable<FormRecordRowResponse>> LoadBatchAsync(FormRecordSchema schema, FormRecordQuery query,
        Guid[] recordIds, bool withItems, CancellationToken ct)
    {
        var batch = await reader.ListExportBatchAsync(query, recordIds, withItems, ct);
        var byId = batch.Rows.ToDictionary(row => row.Id);
        FormRecordPageRow[] rows = [.. recordIds.Where(byId.ContainsKey).Select(id => byId[id])];
        return await rowBuilder.StreamManyAsync(schema, rows, batch.Values, batch.Files,
            withItems ? batch.ItemValues : null, ct);
    }
}
