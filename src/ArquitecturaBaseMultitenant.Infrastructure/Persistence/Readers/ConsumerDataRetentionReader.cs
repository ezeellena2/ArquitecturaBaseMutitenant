using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>Proyecta un lote ordenado de retenciones vencidas; no lee datos de la cuenta ni filas compartidas.</summary>
internal sealed class ConsumerDataRetentionReader(ApplicationDbContext database) : IConsumerDataRetentionReader
{
    public async Task<IReadOnlyList<ConsumerDataRetentionRow>> ListExpiredAsync(Guid consumerTenantId, DateTime nowUtc, RetentionCursor? after,
        int maximumCount, CancellationToken cancellationToken)
    {
        if (maximumCount is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(maximumCount));
        var expired = database.ConsumerDataRetentions.AsNoTracking()
            .Where(retention => retention.CopyReplacedAtUtc == null && retention.RetainUntilUtc <= nowUtc
                && retention.ConsumerTenantId == consumerTenantId);
        if (after is not null)
            expired = expired.Where(retention => retention.RetainUntilUtc > after.AtUtc
                || retention.RetainUntilUtc == after.AtUtc && retention.Id.CompareTo(after.Id) > 0);
        return await expired.OrderBy(retention => retention.RetainUntilUtc).ThenBy(retention => retention.Id).Take(maximumCount)
            .Select(retention => new ConsumerDataRetentionRow(retention.Id, retention.ConsumerTenantId, retention.RetainUntilUtc))
            .ToArrayAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PendingConsumerRetentionRow>> ListPendingAsync(CancellationToken cancellationToken) =>
        await database.ConsumerDataRetentions.AsNoTracking().Where(retention => retention.CopyReplacedAtUtc == null)
            .Select(retention => new { retention.ConsumerTenantId, retention.RetainUntilUtc }).Distinct()
            .OrderBy(row => row.RetainUntilUtc).ThenBy(row => row.ConsumerTenantId)
            .Select(row => new PendingConsumerRetentionRow(row.ConsumerTenantId, row.RetainUntilUtc)).ToArrayAsync(cancellationToken);
}
