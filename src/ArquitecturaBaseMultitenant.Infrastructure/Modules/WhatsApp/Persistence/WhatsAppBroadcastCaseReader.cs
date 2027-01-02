using System.Linq.Expressions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>
/// Las difusiones frenadas, o con envíos de los que no se sabe si Meta los aceptó. Cuenta por destinatario, una vez, y nunca lee su teléfono, la
/// plantilla ni el nombre que le puso la organización.
/// </summary>
internal sealed class WhatsAppBroadcastCaseReader(ApplicationDbContext context) : IStuckWorkCaseReader
{
    public string FunctionKey => "whatsapp.broadcasts";

    public async Task<IReadOnlyList<WorkCaseRow>> ListAsync(Guid tenantId, StuckWorkWindow window, IReadOnlyCollection<Guid> reconciled,
        CancellationToken ct) =>
        [.. (await Issues(tenantId, window, reconciled).OrderByDescending(row => row.PausedAtUtc ?? row.CreatedAtUtc)
            .ThenByDescending(row => row.Id).Take(window.Limit).ToListAsync(ct)).Select(Case)];

    public async Task<WorkCaseEvidenceRow?> FindAsync(Guid tenantId, Guid id, StuckWorkWindow window, IReadOnlyCollection<Guid> reconciled,
        int skipParts, int takeParts, CancellationToken ct)
    {
        if (await Issues(tenantId, window, reconciled).SingleOrDefaultAsync(row => row.Id == id, ct) is not { } row) return null;
        var recipients = Recipients(tenantId).Where(recipient => recipient.BroadcastId == id);
        var counts = await recipients.GroupBy(recipient => recipient.Status)
            .Select(group => new { Status = group.Key, Count = group.Count() }).ToDictionaryAsync(item => item.Status, item => item.Count, ct);
        int Count(params WhatsAppRecipientStatus[] statuses) => statuses.Sum(status => counts.GetValueOrDefault(status));
        var parts = await recipients.OrderBy(recipient => recipient.Id).Skip(skipParts).Take(takeParts + 1)
            .Select(recipient => recipient.Status).ToListAsync(ct);

        return new(Case(row), new WorkCaseSummaryResponse
        {
            Recipients = counts.Values.Sum(),
            Accepted = Count(WhatsAppRecipientStatus.Sent, WhatsAppRecipientStatus.Delivered, WhatsAppRecipientStatus.Read, WhatsAppRecipientStatus.Replied),
            Delivered = Count(WhatsAppRecipientStatus.Delivered, WhatsAppRecipientStatus.Read, WhatsAppRecipientStatus.Replied),
            Pending = Count(WhatsAppRecipientStatus.Pending, WhatsAppRecipientStatus.Queued),
        }, [.. History(row)])
        {
            Parts = [.. parts.Take(takeParts).Select(Part)],
            HasMoreParts = parts.Count > takeParts,
        };
    }

    private IQueryable<BroadcastRow> Issues(Guid tenantId, StuckWorkWindow window, IReadOnlyCollection<Guid> reconciled)
    {
        var resolved = reconciled.ToArray();
        // El filtro por organización va escrito aunque haya RLS: el caso de otra no puede salir por un identificador adivinado.
        return context.Set<WhatsAppBroadcast>().AsNoTracking()
            .Where(row => row.TenantId == tenantId && (row.PausedAtUtc ?? row.CreatedAtUtc) >= window.WindowStartUtc)
            .Select(row => new BroadcastRow
            {
                Id = row.Id,
                CreatedAtUtc = row.CreatedAtUtc,
                ScheduledAtUtc = row.ScheduledAtUtc,
                StartedAtUtc = row.StartedAtUtc,
                SentAtUtc = row.SentAtUtc,
                PausedAtUtc = row.PausedAtUtc,
                Paused = row.Status == WhatsAppBroadcastStatus.Paused,
                UncertainAtUtc = resolved.Contains(row.Id) ? null : Recipients(tenantId)
                    .Where(recipient => recipient.BroadcastId == row.Id && recipient.Status == WhatsAppRecipientStatus.Uncertain)
                    .Max(recipient => (DateTime?)recipient.ChangedAtUtc),
            })
            .Where(HasProblem);
    }

    private static Expression<Func<BroadcastRow, bool>> HasProblem => row => row.Paused || row.UncertainAtUtc != null;

    private IQueryable<WhatsAppBroadcastRecipient> Recipients(Guid tenantId) =>
        context.Set<WhatsAppBroadcastRecipient>().AsNoTracking().Where(recipient => recipient.TenantId == tenantId);

    private WorkCaseRow Case(BroadcastRow row) =>
        new(row.Id, FunctionKey, row.UncertainAtUtc is null ? WorkState.Late : WorkState.Review, row.PausedAtUtc ?? row.CreatedAtUtc);

    private static IEnumerable<WorkCaseStepRow> History(BroadcastRow row)
    {
        yield return new(row.CreatedAtUtc, "Created");
        if (row.ScheduledAtUtc is { } scheduled) yield return new(scheduled, "Scheduled");
        if (row.StartedAtUtc is { } started) yield return new(started, "Started");
        if (row.PausedAtUtc is { } paused) yield return new(paused, "Paused");
        if (row.UncertainAtUtc is { } uncertain) yield return new(uncertain, "Uncertain");
        if (row.SentAtUtc is { } sent) yield return new(sent, "Sent");
    }

    private static WorkCasePartStatus Part(WhatsAppRecipientStatus status) => status switch
    {
        WhatsAppRecipientStatus.Pending or WhatsAppRecipientStatus.Queued => WorkCasePartStatus.Pending,
        WhatsAppRecipientStatus.Uncertain => WorkCasePartStatus.Unconfirmed,
        WhatsAppRecipientStatus.Failed or WhatsAppRecipientStatus.Unsubscribed => WorkCasePartStatus.Failed,
        _ => WorkCasePartStatus.Accepted,
    };

    private sealed record BroadcastRow
    {
        public required Guid Id { get; init; }
        public required DateTime CreatedAtUtc { get; init; }
        public required DateTime? ScheduledAtUtc { get; init; }
        public required DateTime? StartedAtUtc { get; init; }
        public required DateTime? SentAtUtc { get; init; }
        public required DateTime? PausedAtUtc { get; init; }
        public required bool Paused { get; init; }
        public required DateTime? UncertainAtUtc { get; init; }
    }
}
