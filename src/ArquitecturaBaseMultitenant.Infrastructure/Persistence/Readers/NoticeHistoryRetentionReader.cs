using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>Lee el plazo de las nuevas entradas desde la única fila de Plataforma, sin caché ni datos de contacto.</summary>
internal sealed class NoticeHistoryRetentionReader(ApplicationDbContext context) : INoticeHistoryRetentionReader
{
    public Task<int> FindRetentionDaysAsync(CancellationToken ct) => RetentionDays().SingleAsync(ct);

    internal IQueryable<int> RetentionDays() => context.PlatformSettings.AsNoTracking()
        .Where(settings => settings.Id == PlatformSettings.SingletonId)
        .Select(settings => settings.NoticeHistoryRetentionDays);
}
