using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Readers;

/// <summary>Proyecta los topes y su versión en una consulta sin caché local.</summary>
internal sealed class HelpdeskSettingsReader(ApplicationDbContext context, IVideoSanitizer videos) : IHelpdeskSettingsReader
{
    public VideoToolStatus VideoTools => videos.Status;

    public Task<HelpdeskSettingsResponse?> FindAsync(CancellationToken ct) =>
        context.Set<HelpdeskSettings>().AsNoTracking()
            .Where(row => row.Id == HelpdeskSettings.SingletonId)
            .Select(row => new HelpdeskSettingsResponse(row.RequestsPerHour, row.MaxCaptures,
                row.MaxCaptureMegabytes, row.ClosedRetentionDays, row.InactiveRetentionDays, row.Version, row.ConfirmationDays,
                row.DailyIncidentLimit, row.VideoMaxBytes, row.VideoMaxDurationSeconds, row.VideoGrantsPerHour))
            .SingleOrDefaultAsync(ct);
}
