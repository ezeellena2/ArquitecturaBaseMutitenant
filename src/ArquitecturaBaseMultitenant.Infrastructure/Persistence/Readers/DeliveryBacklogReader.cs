using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>Un rechazo de credenciales deja correos en espera. Un destinatario rechazado, en cambio, ya cerró el envío.</summary>
internal sealed class DeliveryBacklogReader(ApplicationDbContext context) : IWorkBacklogReader
{
    public async Task<WorkBacklogRow> ReadAsync(StuckWorkWindow window, CancellationToken ct)
    {
        var outbox = context.OutboxMessages.AsNoTracking()
            .Where(message => message.Status == OutboxStatus.Pending || message.Status == OutboxStatus.Failed);
        // Un envío programado no espera antes de su turno. Un reintento no reinicia la espera.
        var pending = outbox.Where(message => message.NextAttemptAtUtc != null)
            .Select(message => new
            {
                message.TenantId,
                SinceUtc = message.LastErrorCode != null || message.Attempts > 0
                    ? message.CreatedAtUtc : message.NextAttemptAtUtc!.Value
            })
            .Where(row => row.SinceUtc < window.WaitingBeforeUtc);
        var expired = outbox.Where(message => message.NextAttemptAtUtc == null && message.LastErrorCode == OutboxMessage.ExpiredCode
                && message.DiscardAfterUtc >= window.ExpiredSinceUtc && message.DiscardAfterUtc <= window.NowUtc)
            .Select(message => new { message.TenantId, SinceUtc = message.DiscardAfterUtc!.Value });
        var rows = pending.Concat(expired);
        var counts = await rows.GroupBy(row => 1).Select(group => new
        {
            Items = group.LongCount(row => row.SinceUtc >= window.WindowStartUtc),
            Older = group.LongCount(row => row.SinceUtc < window.WindowStartUtc),
            SinceUtc = group.Where(row => row.SinceUtc >= window.WindowStartUtc).Min(row => (DateTime?)row.SinceUtc),
            Missing = group.Any(row => row.SinceUtc >= window.WindowStartUtc && row.TenantId == null),
            Organizations = group.Where(row => row.SinceUtc >= window.WindowStartUtc).Select(row => row.TenantId).Distinct().LongCount()
        }).SingleOrDefaultAsync(ct);
        var max = window.Limit + 1;
        return counts is null ? new("deliveries", 0, 0, null, null, 0)
            : new("deliveries", (int)Math.Min(counts.Items, max),
                counts.Missing ? null : (int)Math.Min(counts.Organizations, max), null,
                counts.SinceUtc, (int)Math.Min(counts.Older, max));
    }
}
