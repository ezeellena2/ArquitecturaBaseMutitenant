using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>Lee cuándo abrió una cuenta los avisos que se le muestran, en una sola consulta.</summary>
internal sealed class NotificationReadReader(ApplicationDbContext context) : INotificationReadReader
{
    public async Task<IReadOnlyDictionary<string, DateTime>> ListReadsAsync(Guid userId, IReadOnlyCollection<string> notificationIds,
        CancellationToken cancellationToken)
    {
        if (notificationIds.Count == 0) return new Dictionary<string, DateTime>();
        string[] ids = [.. notificationIds];
        return await context.NotificationReads.AsNoTracking()
            .Where(read => read.UserId == userId && ids.Contains(read.NotificationId))
            .Select(read => new { read.NotificationId, read.ReadAtUtc })
            .ToDictionaryAsync(read => read.NotificationId, read => read.ReadAtUtc, StringComparer.Ordinal, cancellationToken);
    }
}
