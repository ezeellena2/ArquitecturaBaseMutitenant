using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Logging;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Retention;

/// <summary>
/// Una vez por día vence los documentos que nadie cargó y borra los que cumplieron su plazo, solo en las organizaciones que tienen alguno.
/// </summary>
internal sealed partial class FormDocumentRetentionJob(IServiceScopeFactory scopes, TenantJobRunner tenants, TimeProvider clock,
    ILogger<FormDocumentRetentionJob> logger)
    : IScheduledJob
{
    public static string Id => "forms.document-retention";
    public static string Function => "forms.documents";
    public static ResourceManager Texts => FormsTexts.ResourceManager;
    public static string Cron => "0 4 * * *";

    public Task<ScheduledJobResult> RunAsync(CancellationToken ct) => CleanAsync(TimeSpan.FromMinutes(10), ct);

    internal async Task<bool> DrainAsync(TimeSpan budget, CancellationToken ct) =>
        (await CleanAsync(budget, ct)).Outcome == JobRunOutcome.Completed;

    internal async Task<ScheduledJobResult> CleanAsync(TimeSpan budget, CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        IReadOnlyList<Guid> due;
        await using (var listing = scopes.CreateAsyncScope())
            due = await listing.ServiceProvider.GetRequiredService<IFormDocumentRetentionRepository>().ListDueTenantIdsAsync(nowUtc, ct);
        var progress = new CleanupProgress();
        var pending = due.ToHashSet();
        var advanced = new HashSet<Guid>();
        CleanupLane Lane(Guid id) => async token =>
        {
            advanced.Remove(id);
            var more = false;
            var result = await tenants.RunInResolvedScopeAsync(id, async (services, cancellation) =>
            {
                if (services.GetRequiredService<ITenantContext>().TenantKind != TenantKind.Business) return Result.Success();
                var processed = await services.GetRequiredService<IFormDocumentRetentionService>().ProcessBatchAsync(nowUtc, cancellation);
                if (processed.IsFailure) return Result.Failure(processed.Error);
                progress.Affected += processed.Value;
                more = processed.Value > 0;
                return Result.Success();
            }, token);
            if (result.IsFailure) progress.Failures++;
            if (result.IsSuccess && !more) pending.Remove(id);
            if (more) advanced.Add(id);
            return more;
        };
        var drained = await CleanupDrain.RunAsync(clock, [.. due.Select(Lane)], ct,
            exception =>
            {
                progress.Failures++;
                LogFailed(logger, exception.GetType().Name);
            }, budget);
        // Al cortar entre lotes, el último pudo agotar el trabajo. Las fallas siguen pendientes.
        if (!drained)
            progress.Failures += await tenants.RunResolvedBusinessesAsync(advanced, async (services, token) =>
            {
                var policy = services.GetRequiredService<IFormDocumentRetentionPolicy>();
                var window = new FormDocumentWindow(await policy.EffectiveDocumentLimitsAsync(token), nowUtc);
                var documents = services.GetRequiredService<IFormDocumentRetentionRepository>();
                if (!await documents.HasDueAsync(window.ProposalCutoff, window.DeleteCutoff, token))
                    pending.Remove(services.GetRequiredService<ITenantContext>().RequiredTenantId);
            }, ct);
        foreach (var id in pending) LogBacklog(logger, id);
        return progress.Finish(drained || pending.Count == 0);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Form document retention partial for organization {OrganizationId}")]
    private static partial void LogBacklog(ILogger logger, Guid organizationId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Form document retention batch failed ({Failure})")]
    private static partial void LogFailed(ILogger logger, string failure);
}
