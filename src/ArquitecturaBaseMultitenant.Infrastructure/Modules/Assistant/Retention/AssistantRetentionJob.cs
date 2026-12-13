using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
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

    public async Task RunAsync(CancellationToken ct) => await RunOnceAsync(ct);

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

        var total = 0;
        await using (var global = scopes.CreateAsyncScope()) await PurgeScopeAsync(global.ServiceProvider, ct);
        await jobs.RunAsync(tenantIds, PurgeScopeAsync, ct);

        async Task PurgeScopeAsync(IServiceProvider services, CancellationToken token)
        {
            var repository = services.GetRequiredService<IAssistantRetentionRepository>();
            var service = services.GetRequiredService<IAssistantRetentionService>();
            Guid? after = null;
            while (true)
            {
                var rows = await repository.ListExpiredAsync(cutoffUtc, after, token);
                foreach (var row in rows)
                {
                    var purged = await service.PurgeAsync(row, cutoffUtc, token);
                    if (purged.IsSuccess) total += purged.Value;
                }

                if (rows.Count < 100) break;
                after = rows[^1].Id;
            }

            await PurgeUnboundAttachmentsAsync(repository, service, unboundBeforeUtc, token);
            if (services.GetRequiredService<ITenantContext>().TenantId is not null)
                await PurgeUnboundAudioAsync(services.GetRequiredService<IAssistantAudioRepository>(), service, unboundBeforeUtc, token);

            // Physical deletion is idempotent and outside UoW. Failed keys remain durable for the next pass.
            foreach (var row in await repository.ListCleanupAsync(token))
            {
                try
                {
                    await services.GetRequiredService<IFileStore>().DeleteAsync(row.StorageKey, token);
                    await service.CompleteCleanupAsync(row.Id, token);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                catch (Exception exception) { ExceptionLog.Write(logger, "AssistantFileCleanup", exception); }
            }
        }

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
                catch (Exception exception) { ExceptionLog.Write(logger, "AssistantUnconfirmedFileCleanup", exception); }

                foreach (var key in candidates)
                {
                    try
                    {
                        if (referenced.Contains(key)) await maintenance.ConfirmAsync(key, "assistant", ct);
                        else if (allScopesChecked) await files.DeleteAsync(key, ct);
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                    catch (Exception exception) { ExceptionLog.Write(logger, "AssistantUnconfirmedFileCleanup", exception); }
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

        return total;
    }

    private async Task PurgeUnboundAudioAsync(IAssistantAudioRepository audio, IAssistantRetentionService service, DateTime beforeUtc, CancellationToken ct)
    {
        Guid? after = null;
        while (true)
        {
            var rows = await audio.ListForCleanupAsync(null, null, beforeUtc, after, ct);
            foreach (var row in rows)
            {
                try { await service.PurgeUnboundAudioAsync(row.RequestId, beforeUtc, ct); }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception exception) { ExceptionLog.Write(logger, "AssistantUnboundAudioRetention", exception); }
            }
            if (rows.Count < 100) return;
            after = rows[^1].Id;
        }
    }

    // ADR 0064 §5: un adjunto que quedó sin mensaje un día (un envío cortado) se borra; su archivo lo borra después la limpieza
    // de esta misma pasada. Cada uno se relee bajo el lock de su conversación, así dos copias no lo borran dos veces. Lo que falla
    // (uno o la lista entera) queda para la pasada siguiente y no frena a los demás ni la limpieza de archivos de su alcance.
    private async Task PurgeUnboundAttachmentsAsync(
        IAssistantRetentionRepository repository,
        IAssistantRetentionService service,
        DateTime createdBeforeUtc,
        CancellationToken ct)
    {
        Guid? after = null;
        IReadOnlyList<AssistantUnboundAttachmentRetentionRow> page;
        try
        {
            do
            {
                page = await repository.ListUnboundAttachmentsAsync(createdBeforeUtc, after, ct);
                foreach (var attachment in page)
                {
                    try { await service.PurgeUnboundAttachmentAsync(attachment, ct); }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                    catch (Exception exception) { ExceptionLog.Write(logger, "AssistantUnboundAttachmentRetention", exception); }
                }

                if (page.Count > 0) after = page[^1].Id;
            }
            while (page.Count == 100);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception exception) { ExceptionLog.Write(logger, "AssistantUnboundAttachmentRetention", exception); }
    }
}
