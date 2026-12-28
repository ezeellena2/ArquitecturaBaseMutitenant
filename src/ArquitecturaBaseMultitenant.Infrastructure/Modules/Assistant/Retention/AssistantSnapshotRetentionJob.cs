using System.Resources;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Retention;

/// <summary>
/// Una vez por hora vacía las copias de operaciones del Asistente ya vencidas y borra los resultados temporales de documentos, sin borrar el
/// vínculo que evita repetir una operación o cobrarla dos veces. Sigue aunque el módulo esté apagado (KAN-414, ADR 0076 §5).
/// </summary>
internal sealed partial class AssistantSnapshotRetentionJob(
    TenantJobRunner jobs,
    TimeProvider clock,
    ILogger<AssistantSnapshotRetentionJob> logger) : IScheduledJob
{
    public static string Id => "assistant.snapshot-retention";

    public static string Function => "assistant.conversations";
    public static ResourceManager Texts => AssistantTexts.ResourceManager;
    public static string Cron => "7 * * * *";

    /// <summary>
    /// Cuántas copias se miran de una vez: lo que vence en una hora intensa. Vencen mezcladas entre organizaciones, así que cuantas
    /// más se miran, más se juntan en la transacción de cada una. Son ids y fechas, unos pocos megas.
    /// </summary>
    private const int PageSize = 50_000;

    /// <summary>Cuántas de una misma organización se vacían en una transacción.</summary>
    private const int BatchSize = 100;

    public Task<ScheduledJobResult> RunAsync(CancellationToken ct) => CleanAsync(PageSize, ct);

    internal async Task<int> RunOnceAsync(CancellationToken ct, int pageSize = PageSize) =>
        checked((int)(await CleanAsync(pageSize, ct)).Affected.GetValueOrDefault());

    private async Task<ScheduledJobResult> CleanAsync(int pageSize, CancellationToken ct)
    {
        // A fixed cutoff makes the pass finite. Cursor advancement also skips busy rows so the oldest locked
        // page cannot starve the rest; every later pass starts at the beginning and retries those rows.
        var cutoffUtc = clock.GetUtcNow().UtcDateTime;
        AssistantSnapshotRetentionCandidate? after = null;
        var lastPage = false;
        var batches = new Queue<AssistantSnapshotRetentionCandidate[]>();
        var progress = new AssistantRetentionProgress(logger, Id);
        CleanupLane next = async token =>
        {
            if (batches.Count == 0)
            {
                var page = await jobs.RunInScopeAsync(null, (services, c) => services.GetRequiredService<IAssistantSnapshotRetentionRepository>()
                    .ListExpiredAsync(cutoffUtc, pageSize, c, after), token);
                if (page.Count == 0) return false;
                lastPage = page.Count < pageSize;
                after = page[^1];
                foreach (var batch in page.GroupBy(candidate => candidate.ScopeTenantId).SelectMany(scope => scope.Chunk(BatchSize)))
                    batches.Enqueue(batch);
            }

            await PurgeAsync(batches.Dequeue(), progress, token);
            return batches.Count > 0 || !lastPage;
        };
        progress.Completed = await CleanupDrain.RunAsync(clock, [next], ct);

        var result = progress.Finish();
        if (result.Affected is > 0) LogCleared(logger, checked((int)result.Affected.Value));
        return result;
    }

    private async Task PurgeAsync(AssistantSnapshotRetentionCandidate[] batch, AssistantRetentionProgress progress, CancellationToken ct)
    {
        if (batch.Length > 1 && await TryTogetherAsync(batch, progress, ct)) return;

        // Una ocupada o dañada revirtió el lote. De a una, las demás salen igual y solo esa espera la pasada siguiente.
        foreach (var candidate in batch)
            if (await progress.TryAsync(() => PurgeInScopeAsync([candidate], ct), ct) is { } result) Count(progress, result.Value, 1);
    }

    private async Task<bool> TryTogetherAsync(AssistantSnapshotRetentionCandidate[] batch, AssistantRetentionProgress progress, CancellationToken ct)
    {
        try
        {
            var result = await PurgeInScopeAsync(batch, ct);
            if (result.IsFailure) return false;
            Count(progress, result.Value, batch.Length);
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            LogSplit(logger, batch.Length, exception.GetType().Name);
            return false;
        }
    }

    private Task<Result<int>> PurgeInScopeAsync(AssistantSnapshotRetentionCandidate[] batch, CancellationToken ct) =>
        jobs.RunInScopeAsync(batch[0].ScopeTenantId, (services, token) => services.GetRequiredService<IAssistantSnapshotRetentionService>()
            .PurgeExpiredAsync([.. batch.Select(candidate => candidate.OperationId)], token), ct);

    private static void Count(AssistantRetentionProgress progress, int cleared, int attempted)
    {
        progress.AddCleared(cleared);
        progress.AddSkipped(attempted - cleared);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Assistant retention cleared {Count} expired snapshots")]
    private static partial void LogCleared(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Assistant retention split a batch of {Count} snapshots after {ExceptionType}")]
    private static partial void LogSplit(ILogger logger, int count, string exceptionType);
}
