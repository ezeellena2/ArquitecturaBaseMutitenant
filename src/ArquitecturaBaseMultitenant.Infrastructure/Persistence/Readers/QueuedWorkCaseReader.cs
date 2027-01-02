using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>
/// Los pedidos con problemas de un solo ámbito, con las mismas reglas de resolución que el resumen general. La función de la base compara la
/// organización pedida con la activa y nunca devuelve el cuerpo de un mensaje.
/// </summary>
internal sealed class QueuedWorkCaseReader(ApplicationDbContext context, QueuedMessageCatalog messages, WorkFunctionCatalog functions)
    : IQueuedWorkCaseReader
{
    public IReadOnlyList<WorkFunctionRow> Functions(bool platform) =>
        [.. messages.All.Where(message => !platform || message.OwnedByPlatform).Select(message => functions.ForMessage(message.Identity))
            .DistinctBy(function => function.Key).Select(function => new WorkFunctionRow(function, []))];

    public async Task<IReadOnlyList<QueuedWorkCaseRow>> ListAsync(Guid? tenantId, IReadOnlyCollection<string> functionKeys, Guid? id,
        StuckWorkWindow window, CancellationToken ct)
    {
        var catalog = JsonSerializer.Serialize(messages.All
            .Where(message => functionKeys.Contains(message.Function) && (tenantId is not null || message.OwnedByPlatform))
            .ToDictionary(message => message.Identity, message => new
            {
                resolution = message.ResolvedBy.ToString(),
                timeout = checked((int)message.EffectiveExecutionTimeout.TotalSeconds),
            }, StringComparer.Ordinal));
        var rows = await context.Database.SqlQuery<QueueRow>($"""
            SELECT event_id AS "Id", contract AS "Contract", kind AS "Kind", since_utc AS "SinceUtc", inserted_at AS "InsertedAtUtc",
                   published_at AS "PublishedAtUtc", changed_at AS "ChangedAtUtc"
            FROM messaging.read_scope_work({tenantId}::uuid, {window.NowUtc}, {window.WindowStartUtc}, {window.PublishBeforeUtc},
                {window.ClaimBeforeUtc}, {window.ExpiredBeforeUtc}, {catalog}::jsonb, {id}::uuid, {window.Limit})
            """).ToListAsync(ct);
        return [.. rows.Select(row => new QueuedWorkCaseRow(row.Id, functions.ForMessage(row.Contract).Key, row.Kind, row.SinceUtc,
            row.InsertedAtUtc, row.PublishedAtUtc, row.ChangedAtUtc))];
    }

    private sealed record QueueRow(Guid Id, string Contract, string Kind, DateTime SinceUtc, DateTime InsertedAtUtc,
        DateTime? PublishedAtUtc, DateTime? ChangedAtUtc);
}
