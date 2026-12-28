using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Retention;

/// <summary>
/// Una vez por día purga las conversaciones vencidas, los adjuntos y audios que quedaron sin mensaje y los archivos sin confirmar del
/// Asistente (KAN-413, ADR 0076 §5). Un archivo que se soltó se borra por RabbitMQ apenas se confirma el borrado: acá solo se vuelve a
/// pedir lo que quedó.
/// </summary>
internal sealed class AssistantRetentionJob(
    IServiceScopeFactory scopes,
    TenantJobRunner jobs,
    TimeProvider clock,
    IOptions<AssistantOptions> options,
    ILogger<AssistantRetentionJob> logger) : IScheduledJob
{
    public static string Id => "assistant.retention";

    public static string Function => "assistant.conversations";
    public static ResourceManager Texts => AssistantTexts.ResourceManager;
    public static string Cron => "20 4 * * *";

    /// <summary>
    /// Cuántos alcances se limpian a la vez. Casi todos son espacios personales con una o dos conversaciones, y el tiempo se va en esperar a
    /// la base: de a uno, lo que vence en un día intenso no entra en los cinco minutos.
    /// </summary>
    private const int ParallelScopes = 4;

    public async Task<ScheduledJobResult> RunAsync(CancellationToken ct)
    {
        var result = await CleanAsync(ct);
        // Lo que se cortó antes de anotarse no tiene contenido, y el diario que revisa la pasada no lo devuelve.
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IFileStoreMaintenance>().DiscardInterruptedAsync(
            "assistant", clock.GetUtcNow().UtcDateTime.Subtract(options.Value.UnconfirmedFileGrace), ct);
        return result;
    }

    internal async Task<int> RunOnceAsync(CancellationToken ct) =>
        checked((int)(await CleanAsync(ct)).Affected.GetValueOrDefault());

    private async Task<ScheduledJobResult> CleanAsync(CancellationToken ct)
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
        // The lanes of one scope stay together and in order.
        var workers = Enumerable.Range(0, ParallelScopes).Select(_ => new List<CleanupLane>()).ToArray();
        workers[0].AddRange(ScopeLanes(null, cutoffUtc, unboundBeforeUtc, progress));
        workers[0].Add(JournalLane(progress));
        for (var index = 0; index < tenantIds.Count; index++)
            workers[index % ParallelScopes].AddRange(ScopeLanes(tenantIds[index], cutoffUtc, unboundBeforeUtc, progress));
        var finished = await Task.WhenAll(workers.Select(lanes => CleanupDrain.RunAsync(clock, lanes, ct, progress.Fail)));
        progress.Completed = finished.All(done => done);

        return progress.Finish();
    }

    /// <summary>
    /// Lo que se subió y no quedó en ninguna conversación porque algo se cortó en el medio. El margen de 24 horas deja afuera cualquier
    /// subida en curso. Si no se puede saber de quién es, no se borra nada.
    /// </summary>
    private CleanupLane JournalLane(AssistantRetentionProgress progress) => async ct =>
    {
        await using var scope = scopes.CreateAsyncScope();
        var maintenance = scope.ServiceProvider.GetRequiredService<IFileStoreMaintenance>();
        var candidates = await maintenance.ListUnconfirmedAsync(
            "assistant", clock.GetUtcNow().UtcDateTime.Subtract(options.Value.UnconfirmedFileGrace), ct);
        if (candidates.Count == 0) return false;
        var referenced = (await scope.ServiceProvider.GetRequiredService<IAssistantRetentionRepository>()
            .ListReferencedStorageKeysAsync(candidates, ct)).ToHashSet(StringComparer.Ordinal);
        var files = scope.ServiceProvider.GetRequiredService<IFileStore>();
        var resolved = 0;
        foreach (var key in candidates)
        {
            try
            {
                if (referenced.Contains(key)) await maintenance.ConfirmAsync(key, "assistant", ct);
                else await files.DeleteAsync(key, ct);
                resolved++;
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                progress.Fail(exception);
            }
        }

        // Lo resuelto deja de estar en el diario. Si no se pudo con ninguno, la página siguiente sería la misma.
        return resolved > 0;
    };

    private CleanupLane[] ScopeLanes(Guid? tenantId, DateTime cutoffUtc, DateTime unboundBeforeUtc, AssistantRetentionProgress progress)
    {
        Guid? afterConversation = null;
        Guid? afterAttachment = null;
        Guid? afterAudio = null;
        CleanupLane conversations = Scoped(tenantId, async (services, token) =>
        {
            var rows = await services.GetRequiredService<IAssistantRetentionRepository>()
                .ListExpiredAsync(cutoffUtc, afterConversation, token);
            foreach (var row in rows)
            {
                // Un fallo de guardado no debe dejar un contexto dañado para la próxima conversación.
                var purged = await progress.TryAsync(() => jobs.RunInScopeAsync(tenantId, (item, ct) =>
                    item.GetRequiredService<IAssistantRetentionService>().PurgeAsync(row, cutoffUtc, ct), token), token);
                if (purged is not null) progress.AddCleared(purged.Value);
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
        CleanupLane[] purges = tenantId is null ? [conversations, attachments] : [conversations, attachments, audios];
        var running = purges.Length;
        // Va último en cada vuelta de su alcance, así un aviso alcanza para todo lo que soltaron los demás. También pide lo que dejó la
        // versión anterior, lo que se perdió con la cola y lo que agotó sus intentos. Si la pasada se corta por tiempo, lo toma la siguiente.
        var files = Scoped(tenantId, async (services, token) =>
        {
            await progress.TryAsync(() => services.GetRequiredService<IAssistantRetentionService>().RequestReleasedFilesAsync(token), token);
            return running > 0;
        });
        return [.. purges.Select(Counted), files];

        // Un carril que falla también se cierra.
        CleanupLane Counted(CleanupLane purge) => async ct =>
        {
            var more = false;
            try
            {
                more = await purge(ct);
                return more;
            }
            finally
            {
                if (!more) running--;
            }
        };
    }

    private CleanupLane Scoped(Guid? tenantId, Func<IServiceProvider, CancellationToken, Task<bool>> batch) =>
        ct => jobs.RunInScopeAsync(tenantId, batch, ct);

    private static async Task<Guid?> PurgeUnboundAudioAsync(IAssistantAudioRepository audio, IAssistantRetentionService service,
        DateTime beforeUtc, Guid? after, AssistantRetentionProgress progress, CancellationToken ct)
    {
        var rows = await audio.ListUnboundAsync(beforeUtc, after, ct);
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
