using System.Linq.Expressions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>Cuenta esperas prolongadas, vencimientos y cierres recientes por falla del servicio de entrega.</summary>
internal sealed class DeliveryBacklogReader(ApplicationDbContext context,
    IEnumerable<ChannelServiceFailures> channels) : IWorkBacklogReader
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
        // Los intentos pueden agotarse antes de que el envío llegue a figurar entre los demorados.
        var failed = outbox.Where(message => message.Status == OutboxStatus.Failed && message.NextAttemptAtUtc == null
                && message.ClosedAtUtc >= window.ExpiredSinceUtc && message.ClosedAtUtc <= window.NowUtc)
            .Where(ServiceFailure())
            .Select(message => new { message.TenantId, SinceUtc = message.ClosedAtUtc!.Value });
        var rows = pending.Concat(expired).Concat(failed);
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

    // Una sola condición en SQL para todos los canales, sin multiplicar las filas ni recorrer el historial por canal.
    private Expression<Func<OutboxMessage, bool>> ServiceFailure()
    {
        Expression<Func<OutboxMessage, bool>> common = message => message.LastErrorCode == OutboxMessage.ExhaustedCode
            || message.LastErrorCode == OutboxDeliveryProcessor.NotStartedCode;
        var predicate = common.Body;
        foreach (var channel in channels)
        {
            Expression<Func<OutboxMessage, bool>> matches = message => message.Channel == channel.Channel
                && channel.Codes.Contains(message.LastErrorCode!);
            var body = new ReplacingExpressionVisitor(matches.Parameters, common.Parameters).Visit(matches.Body);
            predicate = Expression.OrElse(predicate, body);
        }
        return Expression.Lambda<Func<OutboxMessage, bool>>(predicate, common.Parameters);
    }
}
