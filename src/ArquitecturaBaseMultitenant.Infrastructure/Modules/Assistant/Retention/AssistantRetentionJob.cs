using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Retention;

/// <summary>
/// Purga periódica de conversaciones, adjuntos sin mensaje y archivos sin confirmar del Asistente (KAN-413, ADR 0076 §5).
/// </summary>
internal sealed class AssistantRetentionJob(
    IServiceScopeFactory scopes,
    TenantJobRunner jobs,
    TimeProvider clock,
    IOptions<AssistantOptions> options,
    ILogger<AssistantRetentionJob> logger) : IScheduledJob
{
    public static string Id => "assistant.retention";

    public static string Cron => "2,17,32,47 * * * *";

    public async Task RunAsync(CancellationToken ct)
    {
        await RunOnceAsync(ct);
        // Lo que se cortó antes de anotarse no tiene contenido, y el diario que revisa la pasada no lo devuelve.
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IFileStoreMaintenance>().DiscardInterruptedAsync(
            "assistant", clock.GetUtcNow().UtcDateTime.Subtract(options.Value.UnconfirmedFileGrace), ct);
    }

    internal async Task<int> RunOnceAsync(CancellationToken ct)
    {
        IReadOnlyList<Guid> tenantIds;
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        DateTime cutoffUtc;
        var unboundBeforeUtc = nowUtc - AssistantTechnicalLimits.UnboundAttachmentLifetime;
        await using (var scope = scopes.CreateAsyncScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IAssistantRetentionRepository>();
            var retentionDays = await repository.RetentionDaysAsync(ct);
            cutoffUtc = nowUtc.AddDays(-retentionDays);
            tenantIds = await repository.ListDueTenantIdsAsync(cutoffUtc, unboundBeforeUtc, ct);
        }

        var progress = new AssistantRetentionProgress(logger, Id);
        // KAN-711: each scope and each kind of data is a lane of one batch, so neither a long backlog nor one organization spends
        // the whole time budget. Whatever does not fit is picked up by the next pass.
        List<CleanupLane> lanes = [.. ScopeLanes(null, cutoffUtc, unboundBeforeUtc, progress)];
        foreach (var tenantId in tenantIds) lanes.AddRange(ScopeLanes(tenantId, cutoffUtc, unboundBeforeUtc, progress));
        progress.Completed = await CleanupDrain.RunAsync(clock, lanes, ct, progress.Fail);

        // A durable filesystem journal closes crashes between the atomic store write and database commit.
        // The 24-hour grace excludes any live upload. Recheck every real RLS scope before deleting a key.
        await using (var cleanupScope = scopes.CreateAsyncScope())
        {
            var maintenance = cleanupScope.ServiceProvider.GetRequiredService<IFileStoreMaintenance>();
            var files = cleanupScope.ServiceProvider.GetRequiredService<IFileStore>();
            var candidates = await maintenance.ListUnconfirmedAsync(
                "assistant", clock.GetUtcNow().UtcDateTime.Subtract(options.Value.UnconfirmedFileGrace), ct);
            if (candidates.Count > 0)
            {
                var remaining = new HashSet<string>(candidates, StringComparer.Ordinal);
                var referenced = new HashSet<string>(StringComparer.Ordinal);
                var allScopesChecked = false;
                try
                {
                    var currentTenantIds = await cleanupScope.ServiceProvider
                        .GetRequiredService<IAssistantRetentionRepository>().ListTenantIdsAsync(ct);
                    await using (var global = scopes.CreateAsyncScope())
                        await CollectReferencedAsync(global.ServiceProvider, ct);
                    foreach (var tenantId in currentTenantIds)
                    {
                        if (remaining.Count == 0) break;
                        await jobs.RunForTenantAsync(tenantId, CollectReferencedAsync, ct);
                    }

                    allScopesChecked = true;
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception exception) { progress.Fail(exception); }

                foreach (var key in candidates)
                {
                    try
                    {
                        if (referenced.Contains(key)) await maintenance.ConfirmAsync(key, "assistant", ct);
                        else if (allScopesChecked) await files.DeleteAsync(key, ct);
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                    catch (Exception exception) { progress.Fail(exception); }
                }

                async Task CollectReferencedAsync(IServiceProvider services, CancellationToken token)
                {
                    if (remaining.Count == 0) return;
                    string[] pending = [.. remaining];
                    foreach (var found in await services.GetRequiredService<IAssistantRetentionRepository>()
                        .ListReferencedStorageKeysAsync(pending, token))
                    {
                        if (remaining.Remove(found)) referenced.Add(found);
                    }
                }
            }
        }

        return progress.Finish();
    }

    private CleanupLane[] ScopeLanes(Guid? tenantId, DateTime cutoffUtc, DateTime unboundBeforeUtc, AssistantRetentionProgress progress)
    {
        Guid? afterConversation = null;
        Guid? afterAttachment = null;
        Guid? afterAudio = null;
        RetentionCursor? afterFile = null;
        CleanupLane conversations = Scoped(tenantId, async (services, token) =>
        {
            var rows = await services.GetRequiredService<IAssistantRetentionRepository>()
                .ListExpiredAsync(cutoffUtc, afterConversation, token);
            foreach (var row in rows)
            {
                // Un fallo de guardado no debe dejar un contexto dañado para la próxima conversación.
                var purged = await progress.TryAsync(() => jobs.RunInScopeAsync(tenantId, (item, ct) =>
                    item.GetRequiredService<IAssistantRetentionService>().PurgeAsync(row, cutoffUtc, ct), token), token);
                if (purged is not null) progress.Cleared += purged.Value;
            }

            if (rows.Count < 100) return false;
            afterConversation = rows[^1].Id;
            return true;
        });
        CleanupLane attachments = Scoped(tenantId, async (services, token) =>
        {
            afterAttachment = await PurgeUnboundAttachmentsAsync(
                services.GetRequiredService<IAssistantRetentionRepository>(),
                services.GetRequiredService<IAssistantRetentionService>(), unboundBeforeUtc, afterAttachment, progress, token);
            return afterAttachment is not null;
        });
        CleanupLane audios = Scoped(tenantId, async (services, token) =>
        {
            afterAudio = await PurgeUnboundAudioAsync(services.GetRequiredService<IAssistantAudioRepository>(),
                services.GetRequiredService<IAssistantRetentionService>(), unboundBeforeUtc, afterAudio, progress, token);
            return afterAudio is not null;
        });
        // After the lanes above, so the files they released in the first pass are deleted in this same run.
        CleanupLane files = Scoped(tenantId, async (services, token) =>
        {
            afterFile = await DeleteReleasedFilesAsync(services, afterFile, progress, token);
            return afterFile is not null;
        });
        return tenantId is null ? [conversations, attachments, files] : [conversations, attachments, audios, files];
    }

    private CleanupLane Scoped(Guid? tenantId, Func<IServiceProvider, CancellationToken, Task<bool>> batch) =>
        ct => jobs.RunInScopeAsync(tenantId, batch, ct);

    // Physical deletion is idempotent and outside UoW. Failed keys remain durable for the next pass.
    private static async Task<RetentionCursor?> DeleteReleasedFilesAsync(IServiceProvider services, RetentionCursor? after,
        AssistantRetentionProgress progress, CancellationToken ct)
    {
        var service = services.GetRequiredService<IAssistantRetentionService>();
        var rows = await services.GetRequiredService<IAssistantRetentionRepository>().ListCleanupAsync(after, ct);
        foreach (var row in rows)
        {
            await progress.TryAsync(async () =>
            {
                await services.GetRequiredService<IFileStore>().DeleteAsync(row.StorageKey, ct);
                return await service.CompleteCleanupAsync(row.Id, ct);
            }, ct);
        }
        // Avanzar por la última fila intentada aunque el almacenamiento haya rechazado toda la página.
        return rows.Count < 100 ? null : new RetentionCursor(rows[^1].CreatedAtUtc, rows[^1].Id);
    }

    private static async Task<Guid?> PurgeUnboundAudioAsync(IAssistantAudioRepository audio, IAssistantRetentionService service,
        DateTime beforeUtc, Guid? after, AssistantRetentionProgress progress, CancellationToken ct)
    {
        var rows = await audio.ListForCleanupAsync(null, null, beforeUtc, after, ct);
        foreach (var row in rows)
            await progress.TryAsync(() => service.PurgeUnboundAudioAsync(row.RequestId, beforeUtc, ct), ct);

        return rows.Count < 100 ? null : rows[^1].Id;
    }

    // ADR 0064 §5: cada adjunto se relee bajo el lock de su conversación antes de retirarlo.
    private static async Task<Guid?> PurgeUnboundAttachmentsAsync(IAssistantRetentionRepository repository,
        IAssistantRetentionService service, DateTime createdBeforeUtc, Guid? after, AssistantRetentionProgress progress, CancellationToken ct)
    {
        var page = await repository.ListUnboundAttachmentsAsync(createdBeforeUtc, after, ct);
        foreach (var attachment in page)
            await progress.TryAsync(() => service.PurgeUnboundAttachmentAsync(attachment, ct), ct);

        return page.Count < 100 ? null : page[^1].Id;
    }
}
