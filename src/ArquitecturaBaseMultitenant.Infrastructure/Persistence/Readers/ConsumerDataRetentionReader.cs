using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Domain.Legal;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>Proyecta un lote ordenado de retenciones vencidas; no lee datos de la cuenta ni filas compartidas.</summary>
internal sealed class ConsumerDataRetentionReader(ApplicationDbContext database) : IConsumerDataRetentionReader
{
    public async Task<IReadOnlyList<ConsumerDataRetentionRow>> ListExpiredAsync(Guid consumerTenantId, DateTime nowUtc, RetentionCursor? after,
        int maximumCount, CancellationToken cancellationToken)
    {
        if (maximumCount is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(maximumCount));
        return await Pending(after).Where(retention => retention.RetainUntilUtc <= nowUtc && retention.ConsumerTenantId == consumerTenantId
                && (retention.RetryAtUtc == null || retention.RetryAtUtc <= nowUtc))
            .Take(maximumCount)
            .Select(retention => new ConsumerDataRetentionRow(retention.Id, retention.ConsumerTenantId, retention.RetainUntilUtc))
            .ToArrayAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PendingConsumerRetentionRow>> ListPendingAsync(RetentionCursor? after, int limit,
        CancellationToken cancellationToken) => await Pending(after).Take(limit)
            .Select(retention => new PendingConsumerRetentionRow(retention.Id, retention.ConsumerTenantId, retention.RetainUntilUtc, retention.RetryAtUtc))
            .ToArrayAsync(cancellationToken);

    private IQueryable<ConsumerDataRetention> Pending(RetentionCursor? after)
    {
        var pending = database.ConsumerDataRetentions.AsNoTracking().Where(retention => retention.CopyReplacedAtUtc == null);
        if (after is not null)
            pending = pending.Where(retention => retention.RetainUntilUtc > after.AtUtc
                || retention.RetainUntilUtc == after.AtUtc && retention.Id.CompareTo(after.Id) > 0);
        return pending.OrderBy(retention => retention.RetainUntilUtc).ThenBy(retention => retention.Id);
    }
}
