using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>La función aplica el filtro del módulo y devuelve solo cantidades de difusiones y destinatarios pendientes.</summary>
internal sealed class WhatsAppBroadcastBacklogReader(ApplicationDbContext context, IFeatureCatalog features) : IWorkBacklogReader
{
    public Task<WorkBacklogRow> ReadAsync(StuckWorkWindow window, CancellationToken ct)
    {
        var enabled = features.All.Single(module => module.Key == WhatsAppFeature.Key).DefaultEnabled;
        return context.Database.SqlQuery<WorkBacklogRow>($"""
            SELECT 'whatsapp.broadcasts' AS "Key", items AS "Items", organizations AS "Organizations",
                   people AS "People", since_utc AS "SinceUtc", older AS "Older"
            FROM tenant.read_stuck_broadcasts({window.NowUtc}, {window.WindowStartUtc}, {window.Limit}, {enabled})
            """).SingleAsync(ct);
    }
}
