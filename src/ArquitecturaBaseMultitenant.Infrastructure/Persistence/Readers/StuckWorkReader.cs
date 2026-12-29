using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>Entrega a la base las reglas de resolución instaladas en esta copia. No trae cuerpos ni datos de las organizaciones.</summary>
internal sealed class StuckWorkReader(ApplicationDbContext context, QueuedMessageCatalog messages,
    WorkFunctionCatalog functions, ScheduledJobCatalog jobs, RabbitMqHealthCheck health, IFeatureCatalog features) : IStuckWorkReader
{
    public async Task<StuckWorkRow> ReadAsync(StuckWorkWindow window, CancellationToken ct)
    {
        var catalog = JsonSerializer.Serialize(messages.All.ToDictionary(message => message.Identity,
            message =>
            {
                var key = functions.ForMessage(message.Identity).RequiredFeature;
                return new
                {
                    function = message.Function,
                    feature = key,
                    // Una copia sin configuración conserva el contrato de cola, pero no ofrece el módulo por defecto.
                    defaultEnabled = key is not null && features.All.Any(module => module.Key == key && module.DefaultEnabled),
                    resolution = message.ResolvedBy.ToString(),
                    timeout = checked((int)message.EffectiveExecutionTimeout.TotalSeconds)
                };
            }, StringComparer.Ordinal));
        var rows = await context.Database.SqlQuery<ProblemRow>($"""
            SELECT contract AS "Contract", queue AS "Queue", kind AS "Kind", items AS "Items",
                   organizations AS "Organizations", since_utc AS "SinceUtc", older AS "Older"
            FROM messaging.read_stuck_work({window.NowUtc}, {window.WindowStartUtc},
                {window.PublishBeforeUtc}, {window.ClaimBeforeUtc}, {window.ExpiredBeforeUtc}, {catalog}::jsonb, {window.Limit})
            """).ToArrayAsync(ct);
        var pending = rows.Select(row => new PendingMessageRow(row.Contract, row.Queue, functions.ForMessage(row.Contract),
            row.Kind, row.Items, row.Organizations, row.SinceUtc, row.Older)).ToArray();
        var installed = messages.All.Select(message => functions.ForMessage(message.Identity))
            .Concat(pending.Where(row => !row.Older).Select(row => row.Function)).DistinctBy(function => function.Key);
        var linked = jobs.All.ToLookup(job => job.Function, StringComparer.Ordinal);
        return new([.. installed.Select(function => new WorkFunctionRow(function,
            [.. linked[function.Key].Select(job => new WorkJobResponse(job.Id, job.Texts.GetString($"Job.{job.Id}.Name", CultureInfo.CurrentUICulture)!))
                .OrderBy(job => job.Name, StringComparer.CurrentCultureIgnoreCase)]))], pending);
    }

    public DispatchHostRow Snapshot() => health.Snapshot(messages.Listeners.Select(listener => listener.QueueName)
        .Append(QueuesRegistration.WorkQueueName).Append("files"));

    private sealed record ProblemRow(string Contract, string Queue, string Kind, int Items,
        int? Organizations, DateTime SinceUtc, bool Older);
}
